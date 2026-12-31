using System.Globalization;
using System.Linq.Expressions;
using FON.Records;

namespace FON.Types;


/// <summary>A deferred query over a FON record type. All filters run in the native engine.</summary>
public sealed class FonQuery<T> : FonSelection<T> where T : IFonRecord<T> {
    internal FonQuery(FonQueryPlan plan) : base(plan, "*", T.FromFon) {
    }


    public FonQuery<T> Where(Expression<Func<T, bool>> predicate) {
        ArgumentNullException.ThrowIfNull(predicate);
        RequireBeforeTake();
        return new FonQuery<T>(plan with { filters = [.. plan.filters, predicate] });
    }


    public FonQuery<T> OrderBy<TKey>(Expression<Func<T, TKey>> key) {
        return Order(key, false);
    }


    public FonQuery<T> OrderByDescending<TKey>(Expression<Func<T, TKey>> key) {
        return Order(key, true);
    }


    public new FonQuery<T> Take(int count) {
        return new FonQuery<T>(plan.Take(count));
    }


    /// <summary>Request just the selected fields, then construct the result from each native projection.</summary>
    public FonSelection<TResult> Select<TResult>(Expression<Func<T, TResult>> selector) {
        ArgumentNullException.ThrowIfNull(selector);
        return FonProjection.Create(plan, selector);
    }


    /// <summary>Apply a single atomic UPDATE to a filtered, unordered dump query.</summary>
    public long ExecuteUpdate(Action<FonSetters<T>> configure, int maxThreads = 0) {
        ArgumentNullException.ThrowIfNull(configure);
        FonDump dump = EditableDump();
        FonSetters<T> changes = new();
        configure(changes);
        return dump.Execute($"UPDATE SET {changes.Assignments()}{plan.Suffix()}", maxThreads);
    }


    /// <summary>Delete matching dump records. A Where clause is mandatory.</summary>
    public long ExecuteDelete(int maxThreads = 0) {
        FonDump dump = EditableDump();
        return dump.Execute("DELETE" + plan.Suffix(), maxThreads);
    }


    private FonQuery<T> Order(LambdaExpression key, bool descending) {
        ArgumentNullException.ThrowIfNull(key);
        RequireBeforeTake();
        if (plan.order != null) {
            throw new NotSupportedException("FON supports one sort field.");
        }
        string path = FonExpression.Field(key);
        return new FonQuery<T>(plan with { order = descending ? path + " DESC" : path });
    }


    private void RequireBeforeTake() {
        if (plan.limit.HasValue) {
            throw new NotSupportedException("Apply filters and ordering before Take.");
        }
    }


    private FonDump EditableDump() {
        if (plan.dump == null) {
            throw new InvalidOperationException("Indexed sources are read-only.");
        }
        if (plan.filters.Length == 0) {
            throw new InvalidOperationException("A FON update or delete requires Where.");
        }
        if (plan.order != null) {
            throw new NotSupportedException("FON updates and deletes do not support sorting.");
        }
        return plan.dump;
    }
}


/// <summary>A native selection and a mapper from projected fields to the requested .NET result type.</summary>
public class FonSelection<TResult> {
    private protected readonly FonQueryPlan plan;
    private readonly string fields;
    private readonly Func<FonCollection, TResult> materialize;


    internal FonSelection(FonQueryPlan plan, string fields, Func<FonCollection, TResult> materialize) {
        this.plan = plan;
        this.fields = fields;
        this.materialize = materialize;
    }


    public FonSelection<TResult> Take(int count) {
        return new FonSelection<TResult>(plan.Take(count), fields, materialize);
    }


    /// <summary>Render the native SELECT using the current values of captured variables.</summary>
    public string ToQueryString() {
        return $"SELECT {fields}{plan.Suffix()}";
    }


    public List<TResult> ToList(int maxThreads = 0) {
        return Read(maxThreads, static (id, value) => value);
    }


    /// <summary>Keep the original FON record IDs alongside the mapped values.</summary>
    public List<(ulong id, TResult value)> ToListWithIds(int maxThreads = 0) {
        return Read(maxThreads, static (id, value) => (id, value));
    }


    public TResult First(int maxThreads = 0) {
        List<TResult> results = Take(1).ToList(maxThreads);
        if (results.Count == 0) {
            throw new InvalidOperationException("The query returned no records.");
        }
        return results[0];
    }


    public TResult? FirstOrDefault(int maxThreads = 0) {
        List<TResult> results = Take(1).ToList(maxThreads);
        return results.Count == 0 ? default : results[0];
    }


    private List<TOutput> Read<TOutput>(int maxThreads, Func<ulong, TResult, TOutput> combine) {
        string sql = ToQueryString();
        if (plan.dump is FonDump dump && !fields.Contains('.')) {
            // Top-level reads can borrow a record directly. Only nested projections need flattened keys.
            IReadOnlyList<ulong> ids = dump.SelectIds(sql, maxThreads);
            List<TOutput> full = new(ids.Count);
            foreach (ulong id in ids) {
                full.Add(combine(id, materialize(dump[id])));
            }
            return full;
        }

        IReadOnlyList<(ulong id, FonCollection record)> rows = plan.dump != null
            ? plan.dump.Select(sql, maxThreads)
            : plan.file!.Select(sql, maxThreads);
        try {
            List<TOutput> results = new(rows.Count);
            foreach ((ulong id, FonCollection record) in rows) {
                results.Add(combine(id, materialize(record)));
            }
            return results;
        } finally {
            foreach ((ulong id, FonCollection record) row in rows) {
                row.record.Dispose();
            }
        }
    }
}


/// <summary>Assignments for a single typed UPDATE. Arithmetic must use the target field and a number.</summary>
public sealed class FonSetters<T> {
    private readonly Dictionary<string, string> assignments = new(StringComparer.Ordinal);


    internal FonSetters() {
    }


    public FonSetters<T> SetProperty<TValue>(Expression<Func<T, TValue>> field, TValue value) {
        return Add(FonExpression.Target(field), FonExpression.Literal(value));
    }


    public FonSetters<T> SetProperty<TValue>(
        Expression<Func<T, TValue>> field,
        Expression<Func<T, TValue>> value
    ) {
        ArgumentNullException.ThrowIfNull(value);
        string name = FonExpression.Target(field);
        return Add(name, FonExpression.Replacement(name, value));
    }


    internal string Assignments() {
        if (assignments.Count == 0) {
            throw new InvalidOperationException("An update requires at least one SetProperty call.");
        }
        return string.Join(", ", assignments.Values);
    }


    private FonSetters<T> Add(string field, string value) {
        if (!assignments.TryAdd(field, $"{field} = {value}")) {
            throw new ArgumentException($"Field '{field}' is assigned more than once.");
        }
        return this;
    }
}


internal sealed record FonQueryPlan(FonDump? dump, FonIndexedFile? file) {
    internal LambdaExpression[] filters { get; init; } = [];
    internal string? order { get; init; }
    internal int? limit { get; init; }


    internal FonQueryPlan Take(int count) {
        return this with { limit = Math.Clamp(count, 0, limit ?? int.MaxValue) };
    }


    internal string Suffix() {
        string where = filters.Length switch {
            0 => string.Empty,
            1 => " WHERE " + FonExpression.Predicate(filters[0]),
            _ => " WHERE " + string.Join(" AND ", filters.Select(filter => $"({FonExpression.Predicate(filter)})"))
        };
        string sorting = order == null ? string.Empty : " ORDER BY " + order;
        string take = limit.HasValue ? " LIMIT " + limit.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;
        return where + sorting + take;
    }
}
