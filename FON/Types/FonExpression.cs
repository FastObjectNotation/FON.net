using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace FON.Types;


/// <summary>Translate a bounded subset of expression trees. Never invoke a row predicate in managed code.</summary>
internal static class FonExpression {
    internal static string Predicate(LambdaExpression predicate) {
        return Condition(predicate.Body, predicate.Parameters[0]);
    }


    internal static string Field(LambdaExpression selector) {
        return Path(selector.Body, selector.Parameters[0]) ?? throw Unsupported(selector.Body);
    }


    internal static string Target(LambdaExpression selector) {
        ArgumentNullException.ThrowIfNull(selector);
        string name = Field(selector);
        if (name.Contains('.')) {
            throw new NotSupportedException("FON updates require a top-level property.");
        }
        return name;
    }


    internal static string Replacement(string name, LambdaExpression expression) {
        if (expression.Body is not BinaryExpression binary) {
            return Literal(Value(expression.Body));
        }

        string op = binary.NodeType switch {
            ExpressionType.Add => "+",
            ExpressionType.Subtract => "-",
            ExpressionType.Multiply => "*",
            ExpressionType.Divide => "/",
            _ => throw Unsupported(binary)
        };
        if (binary.Method != null || Path(binary.Left, expression.Parameters[0]) != name) {
            throw new NotSupportedException("Update arithmetic must read the same numeric field it writes.");
        }
        return $"{name} {op} {Literal(Value(binary.Right))}";
    }


    internal static string Literal(object? value) {
        return value switch {
            string text => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'",
            bool flag => flag ? "true" : "false",
            byte or short or int or uint or long or ulong => Convert.ToString(value, CultureInfo.InvariantCulture)!,
            float number when float.IsFinite(number) => FloatingPoint(number),
            double number when double.IsFinite(number) => FloatingPoint(number),
            Enum member => Literal(member.ToString()),
            _ => throw new NotSupportedException("Expected a FON string, boolean or finite number.")
        };
    }


    internal static string? Path(Expression expression, ParameterExpression parameter) {
        if (expression is not MemberExpression { Member: PropertyInfo property, Expression: Expression parent }) {
            return null;
        }
        if (property.GetMethod?.IsPublic != true || property.GetMethod.IsStatic) {
            return null;
        }
        if (parent == parameter) {
            return Name(property);
        }
        if (Nullable.GetUnderlyingType(parent.Type) != null && property.Name == "Value") {
            return Path(parent, parameter);
        }
        if (parent.Type == typeof(string) || parent.Type == typeof(RawData) || parent.Type.IsArray
            || typeof(IEnumerable).IsAssignableFrom(parent.Type) || Nullable.GetUnderlyingType(parent.Type) != null) {
            return null;
        }
        string? prefix = Path(parent, parameter);
        return prefix == null ? null : $"{prefix}.{Name(property)}";
    }


    internal static NotSupportedException Unsupported(Expression expression) {
        return new NotSupportedException(
            $"FON cannot translate '{expression}'. Use direct record properties and literals."
        );
    }


    private static string Name(PropertyInfo property) {
        string name = property.Name;
        if (name.Length == 0 || char.IsDigit(name[0]) || name.Any(c => c != '_' && !char.IsLetterOrDigit(c))) {
            throw new NotSupportedException($"'{name}' is not a FON query identifier.");
        }
        return name;
    }


    private static string FloatingPoint(double value) {
        // The native reader promotes stored float values to double before comparing.
        string text = value.ToString("R", CultureInfo.InvariantCulture);
        return text.Contains('.') || text.Contains('E') ? text : text + ".0";
    }


    private static string Condition(Expression expression, ParameterExpression parameter) {
        if (expression is BinaryExpression binary) {
            if (binary.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse) {
                string op = binary.NodeType == ExpressionType.AndAlso ? "AND" : "OR";
                string left = Condition(binary.Left, parameter);
                string right = Condition(binary.Right, parameter);
                return $"({left} {op} {right})";
            }
            return Compare(binary, parameter);
        }
        if (expression is MethodCallExpression call) {
            return Contains(call, parameter);
        }
        if (expression is MemberExpression { Member.Name: "HasValue", Expression: Expression parent }
            && Nullable.GetUnderlyingType(parent.Type) != null && Path(parent, parameter) is string optional) {
            return $"EXISTS({optional})";
        }
        if (expression is UnaryExpression { NodeType: ExpressionType.Not } negation
            && Path(negation.Operand, parameter) is string negative) {
            return $"{negative} = false";
        }
        if (expression.Type == typeof(bool) && Path(expression, parameter) is string positive) {
            return $"{positive} = true";
        }
        throw Unsupported(expression);
    }


    private static string Compare(BinaryExpression binary, ParameterExpression parameter) {
        if (binary.Method != null && binary.Method.DeclaringType != typeof(string)) {
            throw Unsupported(binary);
        }
        string? left = ComparisonField(binary.Left, parameter);
        string? right = ComparisonField(binary.Right, parameter);
        if ((left == null) == (right == null)) {
            throw Unsupported(binary);
        }
        string field = (left ?? right)!;
        bool reversed = left == null;
        object? value = Value(reversed ? binary.Left : binary.Right);
        if (value == null && binary.NodeType == ExpressionType.NotEqual) {
            return $"EXISTS({field})";
        }
        string op = binary.NodeType switch {
            ExpressionType.Equal => "=",
            ExpressionType.NotEqual => "!=",
            ExpressionType.LessThan => reversed ? ">" : "<",
            ExpressionType.LessThanOrEqual => reversed ? ">=" : "<=",
            ExpressionType.GreaterThan => reversed ? "<" : ">",
            ExpressionType.GreaterThanOrEqual => reversed ? "<=" : ">=",
            _ => throw Unsupported(binary)
        };
        return $"{field} {op} {Literal(value)}";
    }


    private static string? ComparisonField(Expression expression, ParameterExpression parameter) {
        if (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } cast) {
            Type from = Nullable.GetUnderlyingType(cast.Operand.Type) ?? cast.Operand.Type;
            Type to = Nullable.GetUnderlyingType(cast.Type) ?? cast.Type;
            if (from == to || PreservesNumber(from, to)) {
                return Path(cast.Operand, parameter);
            }
        }
        return Path(expression, parameter);
    }


    private static string Contains(MethodCallExpression call, ParameterExpression parameter) {
        Expression sequence;
        Expression item;
        if (call.Method.Name != nameof(Enumerable.Contains)) {
            throw Unsupported(call);
        }
        if (call.Method.DeclaringType == typeof(Enumerable) && call.Arguments.Count == 2) {
            sequence = call.Arguments[0];
            item = call.Arguments[1];
        } else if (call.Method.DeclaringType == typeof(MemoryExtensions) && call.Arguments.Count == 2
            && call.Arguments[0] is MethodCallExpression { Method.Name: "op_Implicit", Arguments.Count: 1 } span
            && span.Arguments[0].Type.IsArray) {
            // C# 14 can bind array.Contains to MemoryExtensions through a span conversion.
            sequence = span.Arguments[0];
            item = call.Arguments[1];
        } else if (call.Object != null
            && call.Object.Type.IsGenericType && call.Object.Type.GetGenericTypeDefinition() == typeof(List<>)
            && call.Arguments.Count == 1) {
            sequence = call.Object;
            item = call.Arguments[0];
        } else {
            throw Unsupported(call);
        }
        string field = Path(item, parameter) ?? throw Unsupported(item);
        List<string> literals = new();
        if (sequence is NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array) {
            foreach (Expression element in array.Expressions) {
                literals.Add(Literal(Value(element)));
            }
        } else if (Value(sequence) is IList values) {
            foreach (object? value in values) {
                literals.Add(Literal(value));
            }
        } else {
            throw Unsupported(sequence);
        }
        if (literals.Count == 0) {
            // The native grammar has no empty IN list or standalone false predicate.
            return $"({field} = 0 AND {field} != 0)";
        }
        return $"{field} IN ({string.Join(", ", literals)})";
    }


    private static object? Value(Expression expression) {
        if (expression is ConstantExpression constant) {
            return constant.Value;
        }
        if (expression is MemberExpression { Member: FieldInfo field } member) {
            return field.GetValue(member.Expression == null ? null : Value(member.Expression));
        }
        if (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion) {
            object? value = Value(conversion.Operand);
            Type target = Nullable.GetUnderlyingType(conversion.Type) ?? conversion.Type;
            if (value == null || target.IsInstanceOfType(value)) {
                return value;
            }
            if (PreservesNumber(value.GetType(), target)) {
                return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
            }
        }
        throw Unsupported(expression);
    }


    private static bool PreservesNumber(Type from, Type to) {
        if (from == typeof(byte) || from == typeof(short)) {
            return to == typeof(int) || to == typeof(long) || to == typeof(float) || to == typeof(double);
        }
        if (from == typeof(int) || from == typeof(uint)) {
            return to == typeof(long) || to == typeof(double) || (from == typeof(uint) && to == typeof(ulong));
        }
        return from == typeof(float) && to == typeof(double);
    }
}
