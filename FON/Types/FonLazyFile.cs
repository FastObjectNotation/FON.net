using FON.Native;

namespace FON.Types;


/// <summary>Retains an input source and reads deferred top-level values on demand.</summary>
/// <remarks>Calls on one instance are serialized. Dispose each returned collection independently.</remarks>
public sealed class FonLazyFile : IDisposable {
    public long count => Read(NativeBindings.fon_lazy_size);

    private readonly object gate = new();
    private readonly FileHandle handle;

    private sealed class FileHandle : FonNativeHandle {
        public FileHandle(IntPtr raw) : base(raw, ownsHandle: true, estimatedBytes: 0) {
        }


        protected override void FreeNative(IntPtr raw) => NativeBindings.fon_lazy_free(raw);
    }


    /// <summary>Defers matching types, named fields and values larger than the encoded byte limit.</summary>
    public static FonLazyFile Open(
        string path,
        string types = "r",
        IEnumerable<string>? fields = null,
        long aboveBytes = -1
    ) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return new FonLazyFile(NativeApi.LazyOpen(NativeApi.Encode(path), true, Rules(types, fields), aboveBytes));
    }


    /// <summary>Copies the entire source into private memory before indexing its fields.</summary>
    public static FonLazyFile FromBytes(
        ReadOnlySpan<byte> source,
        string types = "r",
        IEnumerable<string>? fields = null,
        long aboveBytes = -1
    ) {
        return new FonLazyFile(NativeApi.LazyOpen(source, false, Rules(types, fields), aboveBytes));
    }


    /// <summary>Returns a snapshot containing only the loaded fields of this record.</summary>
    public FonCollection Get(ulong id) => Read(raw => NativeApi.LazyRead(raw, id, string.Empty, 0));


    /// <summary>Returns original field ranges and types plus the current loaded and dirty flags.</summary>
    public FonCollection Fields(ulong id) => Read(raw => NativeApi.LazyRead(raw, id, string.Empty, 2));


    /// <summary>Loads a single field and returns a one-field snapshot.</summary>
    public FonCollection Load(ulong id, string field) {
        ArgumentException.ThrowIfNullOrEmpty(field);
        return Read(raw => NativeApi.LazyRead(raw, id, field, 1));
    }


    /// <summary>Queues a read on the thread pool. Cancellation can prevent a queued read from starting.</summary>
    public Task<FonCollection> LoadAsync(ulong id, string field, CancellationToken cancellationToken = default) {
        return Task.Run(() => Load(id, field), cancellationToken);
    }


    /// <summary>Releases a clean value without invalidating previously returned snapshots.</summary>
    public void Unload(ulong id, string field) {
        ArgumentException.ThrowIfNullOrEmpty(field);
        Use(raw => NativeApi.LazyUnload(raw, id, field));
    }


    /// <summary>Replaces existing fields in memory. Changes are retained until disposal.</summary>
    public void Update(ulong id, FonCollection changes) {
        ArgumentNullException.ThrowIfNull(changes);
        changes.Read(changeHandle => {
            Use(raw => NativeApi.LazyUpdate(raw, id, changeHandle));
            return true;
        });
    }


    /// <summary>Loads matching deferred values up to the encoded size limit. Returns the number loaded.</summary>
    public long Preload(string types = "", IEnumerable<string>? fields = null, long maxBytes = -1, int maxThreads = 0) {
        byte[] rules = Rules(types, fields);
        return Read(raw => NativeApi.LazyPreload(raw, rules, maxBytes, maxThreads));
    }


    /// <summary>Queues one batch on the thread pool. Cancellation applies until that batch starts.</summary>
    public Task<long> PreloadAsync(
        string types = "",
        IEnumerable<string>? fields = null,
        long maxBytes = -1,
        int maxThreads = 0,
        CancellationToken cancellationToken = default
    ) {
        byte[] rules = Rules(types, fields);
        return Task.Run(() => Read(raw => NativeApi.LazyPreload(raw, rules, maxBytes, maxThreads)), cancellationToken);
    }


    /// <summary>Checks the entire source against the bytes seen at open time.</summary>
    public void Verify() => Use(NativeApi.LazyVerify);


    /// <summary>Writes a complete new file, preserving unchanged source bytes. Existing paths are refused.</summary>
    public void SaveNew(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Use(raw => NativeApi.LazySaveNew(raw, path));
    }


    /// <summary>Materializes the complete edited document as a managed string.</summary>
    public string Serialize() => Read(NativeApi.LazySerialize);


    public void Dispose() {
        lock (gate) {
            handle.Dispose();
        }
    }


    private FonLazyFile(IntPtr raw) {
        handle = new FileHandle(raw);
    }


    private static byte[] Rules(string types, IEnumerable<string>? fields) {
        ArgumentNullException.ThrowIfNull(types);
        if (types.Contains('\n')) {
            throw new ArgumentException("Expected a sequence of FON type codes.", nameof(types));
        }
        List<string> rules = [types];
        if (fields != null) {
            foreach (string field in fields) {
                ArgumentException.ThrowIfNullOrEmpty(field);
                if (field.Contains('\n') || field.Contains('\r')) {
                    throw new ArgumentException("Field names must fit on one line.", nameof(fields));
                }
                rules.Add(field);
            }
        }
        return NativeApi.Encode(string.Join('\n', rules));
    }


    private T Read<T>(Func<IntPtr, T> action) {
        lock (gate) {
            ObjectDisposedException.ThrowIf(handle.IsClosed, this);
            try {
                return action(handle.DangerousGetHandle());
            } finally {
                GC.KeepAlive(handle);
            }
        }
    }


    private void Use(Action<IntPtr> action) {
        Read(raw => {
            action(raw);
            return true;
        });
    }
}
