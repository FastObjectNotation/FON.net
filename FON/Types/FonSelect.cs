using FON.Native;

namespace FON.Types;


/// <summary>A parsed SELECT reusable across dumps, indexed files and individual collections.</summary>
/// <remarks>Dispose the query after all operations using it finish.</remarks>
public sealed class FonSelect : IDisposable {
    private readonly FonSelectHandle handle;


    public static FonSelect Parse(string sql) {
        ArgumentNullException.ThrowIfNull(sql);
        return new FonSelect(NativeApi.ParseSelect(sql));
    }


    /// <summary>Evaluates the WHERE clause against a collection or a live view.</summary>
    public bool Matches(FonCollection collection) {
        ArgumentNullException.ThrowIfNull(collection);
        return Read(query => collection.Read(raw => NativeApi.SelectMatches(query, raw)));
    }


    public void Dispose() {
        handle.Dispose();
    }


    internal T Read<T>(Func<IntPtr, T> read) {
        ObjectDisposedException.ThrowIf(handle.IsClosed, this);
        try {
            return read(handle.DangerousGetHandle());
        } finally {
            GC.KeepAlive(this);
        }
    }


    private FonSelect(IntPtr raw) {
        handle = new FonSelectHandle(raw);
    }
}
