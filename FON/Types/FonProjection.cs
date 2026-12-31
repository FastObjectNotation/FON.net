using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using FON.Records;

namespace FON.Types;


/// <summary>Replace scalar member paths with reads from the flat projection returned by Rust.</summary>
internal sealed class FonProjection {
    private static readonly Func<FonCollection, string, Type, object?> Read = FonRecordSupport.ReadProjectedValue;

    private readonly ParameterExpression source;
    private readonly ParameterExpression row = Expression.Parameter(typeof(FonCollection), "row");
    private readonly List<string> columns = [];


    internal static FonSelection<TResult> Create<T, TResult>(FonQueryPlan plan, Expression<Func<T, TResult>> selector) {
        FonProjection projection = new(selector.Parameters[0]);
        Expression body = projection.Translate(selector.Body);
        if (projection.columns.Count == 0) {
            throw FonExpression.Unsupported(selector.Body);
        }

        // Only construct the result in managed code. No user predicate is compiled or executed here.
        Expression<Func<FonCollection, TResult>> factory = Expression.Lambda<Func<FonCollection, TResult>>(
            body, projection.row
        );
        Func<FonCollection, TResult> materialize = factory.Compile(
            preferInterpretation: !RuntimeFeature.IsDynamicCodeSupported
        );
        return new FonSelection<TResult>(plan, string.Join(", ", projection.columns), materialize);
    }


    private FonProjection(ParameterExpression source) {
        this.source = source;
    }


    private Expression Translate(Expression expression) {
        if (expression is NewExpression constructor) {
            return constructor.Update(constructor.Arguments.Select(Translate));
        }
        if (expression is MemberInitExpression initializer) {
            List<MemberBinding> bindings = new();
            foreach (MemberBinding binding in initializer.Bindings) {
                if (binding is not MemberAssignment assignment) {
                    throw FonExpression.Unsupported(expression);
                }
                bindings.Add(assignment.Update(Translate(assignment.Expression)));
            }
            return initializer.Update((NewExpression)Translate(initializer.NewExpression), bindings);
        }
        string path = FonExpression.Path(expression, source) ?? throw FonExpression.Unsupported(expression);
        Type type = Nullable.GetUnderlyingType(expression.Type) ?? expression.Type;
        if (type != typeof(string) && type != typeof(RawData) && type != typeof(bool)
            && type != typeof(byte) && type != typeof(short) && type != typeof(int)
            && type != typeof(uint) && type != typeof(long) && type != typeof(ulong)
            && type != typeof(float) && type != typeof(double)) {
            throw FonExpression.Unsupported(expression);
        }
        if (!columns.Contains(path)) {
            columns.Add(path);
        }
        MethodCallExpression read = Expression.Call(
            Read.Method, row, Expression.Constant(path), Expression.Constant(expression.Type, typeof(Type))
        );
        return Expression.Convert(read, expression.Type);
    }
}
