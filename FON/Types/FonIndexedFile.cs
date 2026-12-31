using FON.Native;
using FON.Records;

namespace FON.Types;


/// <summary>Read-only access to FON records by ID or query, with in-memory offset and field indexes.</summary>
/// <remarks>
/// Keep the source unchanged while open. Serialize calls on the same instance, including disposal.
/// </remarks>
public sealed class FonIndexedFile : IDisposable {
    /// <summary>The number of records, including empty lines.</summary>
    public long count => Read(NativeBindings.fon_indexed_size);

    private readonly FonIndexedFileHandle handle;


    /// <summary>Opens a file read-only and builds the requested indexes in memory.</summary>
    public static FonIndexedFile Open(string path, IEnumerable<string>? fields = null) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new FonIndexedFile(NativeApi.IndexedOpen(NativeApi.Encode(path), isPath: true, EncodeFields(fields)));
    }


    /// <summary>Copies UTF-8 bytes into a private source and builds the requested indexes in memory.</summary>
    public static FonIndexedFile FromBytes(ReadOnlySpan<byte> source, IEnumerable<string>? fields = null) {
        return new FonIndexedFile(NativeApi.IndexedOpen(source, isPath: false, EncodeFields(fields)));
    }


    /// <summary>Returns an owned record, or null if the ID is absent.</summary>
    public FonCollection? Get(ulong id) {
        return Read(raw => NativeApi.IndexedGet(raw, id));
    }


    /// <summary>Returns the byte range of an existing record, with an exclusive end, or null if absent.</summary>
    public (ulong start, ulong end)? GetRange(ulong id) {
        return Read(raw => NativeApi.IndexedRange(raw, id));
    }


    /// <summary>
    /// Returns matching IDs in source order. Null means there is no usable index.
    /// An empty list means the index found no matches.
    /// </summary>
    public IReadOnlyList<ulong>? Lookup(string field, object value) {
        ValidateField(field, nameof(field));
        if (value is not (byte or short or int or uint or long or ulong or float or double or bool or string)) {
            throw new ArgumentException("An index lookup requires a FON number, boolean or string.", nameof(value));
        }

        using FonCollection probe = new();
        probe.Add("value", value);
        return Read(raw => probe.Read(probeRaw => NativeApi.IndexedLookup(raw, field, probeRaw)));
    }


    /// <summary>Build a typed query that uses the source's in-memory indexes.</summary>
    public FonQuery<T> Query<T>() where T : IFonRecord<T> {
        return new FonQuery<T>(new FonQueryPlan(null, this));
    }


    /// <summary>Returns original IDs and owned projections in query order. Dispose each collection when done.</summary>
    public IReadOnlyList<(ulong id, FonCollection record)> Select(string sql, int maxThreads = 0) {
        using FonSelect query = FonSelect.Parse(sql);
        return Select(query, maxThreads);
    }


    /// <summary>Returns original IDs and owned projections in query order using a parsed SELECT.</summary>
    public IReadOnlyList<(ulong id, FonCollection record)> Select(FonSelect query, int maxThreads = 0) {
        ArgumentNullException.ThrowIfNull(query);
        return Read(raw => query.Read(parsed => NativeApi.IndexedSelect(raw, parsed, maxThreads)));
    }


    /// <summary>Scans the source to add an in-memory scalar index for a top-level field.</summary>
    public void CreateIndex(string field) {
        ValidateField(field, nameof(field));
        Use(raw => NativeApi.IndexedExecute(raw, field, isField: true));
    }


    /// <summary>Runs a CREATE INDEX ON field statement against the source.</summary>
    public void Execute(string sql) {
        ArgumentNullException.ThrowIfNull(sql);
        Use(raw => NativeApi.IndexedExecute(raw, sql, isField: false));
    }


    /// <summary>Closes the source while retaining the count, ranges and scalar indexes.</summary>
    public void Detach() {
        Use(NativeApi.IndexedDetach);
    }


    /// <summary>Reopens a detached source from a path to identical data. Only the byte length is checked.</summary>
    public void Rebind(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Rebind(NativeApi.Encode(path), isPath: true);
    }


    /// <summary>Reopens a detached source from a copy of identical bytes. Only the byte length is checked.</summary>
    public void Rebind(ReadOnlySpan<byte> source) {
        Rebind(source, isPath: false);
    }


    public void Dispose() {
        handle.Dispose();
    }


    private FonIndexedFile(IntPtr raw) {
        handle = new FonIndexedFileHandle(raw);
    }


    private static byte[] EncodeFields(IEnumerable<string>? fields) {
        if (fields is null) {
            return Array.Empty<byte>();
        }

        List<string> names = new();
        foreach (string field in fields) {
            ValidateField(field, nameof(fields));
            names.Add(field);
        }
        return NativeApi.Encode(string.Join('\n', names));
    }


    private static void ValidateField(string field, string paramName) {
        if (string.IsNullOrEmpty(field) || field.Contains('\r') || field.Contains('\n')) {
            throw new ArgumentException("An indexed field must be nonempty and contain no line breaks.", paramName);
        }
    }


    private IntPtr Access() {
        ObjectDisposedException.ThrowIf(handle.IsClosed, this);
        return handle.DangerousGetHandle();
    }


    private T Read<T>(Func<IntPtr, T> read) {
        IntPtr raw = Access();
        try {
            return read(raw);
        } finally {
            GC.KeepAlive(this);
        }
    }


    private void Use(Action<IntPtr> use) {
        IntPtr raw = Access();
        try {
            use(raw);
        } finally {
            GC.KeepAlive(this);
        }
    }


    private void Rebind(ReadOnlySpan<byte> source, bool isPath) {
        IntPtr raw = Access();
        try {
            NativeApi.IndexedRebind(raw, source, isPath);
        } finally {
            GC.KeepAlive(this);
        }
    }
}
