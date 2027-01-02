using FON.Types;

namespace FON.Native;


internal static unsafe partial class NativeApi {
    internal static IntPtr LazyOpen(ReadOnlySpan<byte> source, bool isPath, byte[] rules, long limit) {
        FonError error = default;
        fixed (byte* data = source)
        fixed (byte* policy = rules) {
            IntPtr handle = NativeBindings.fon_lazy_open(
                data, source.Length, isPath ? 1 : 0, policy, rules.Length, limit, &error
            );
            return CheckHandle(handle, &error);
        }
    }


    internal static FonCollection LazyRead(IntPtr handle, ulong id, string key, int mode) {
        byte[] bytes = Encode(key);
        FonError error = default;
        fixed (byte* field = bytes) {
            IntPtr record = NativeBindings.fon_lazy_get(handle, id, field, bytes.Length, mode, &error);
            return FonCollection.FromOwnedHandle(CheckHandle(record, &error));
        }
    }


    internal static void LazyUnload(IntPtr handle, ulong id, string key) {
        byte[] bytes = Encode(key);
        FonError error = default;
        fixed (byte* field = bytes) {
            Check(NativeBindings.fon_lazy_unload(handle, id, field, bytes.Length, &error), &error);
        }
    }


    internal static long LazyPreload(IntPtr handle, byte[] rules, long limit, int threads) {
        FonError error = default;
        long count = 0;
        fixed (byte* policy = rules) {
            int code = NativeBindings.fon_lazy_preload(handle, policy, rules.Length, limit, threads, &count, &error);
            Check(code, &error);
            return count;
        }
    }


    internal static void LazyUpdate(IntPtr handle, ulong id, IntPtr changes) {
        FonError error = default;
        Check(NativeBindings.fon_lazy_update(handle, id, changes, &error), &error);
    }


    internal static void LazyVerify(IntPtr handle) {
        FonError error = default;
        Check(NativeBindings.fon_lazy_verify(handle, &error), &error);
    }


    internal static void LazySaveNew(IntPtr handle, string path) {
        byte[] bytes = Encode(path);
        FonError error = default;
        fixed (byte* destination = bytes) {
            Check(NativeBindings.fon_lazy_save_new(handle, destination, bytes.Length, &error), &error);
        }
    }


    internal static string LazySerialize(IntPtr handle) {
        FonError error = default;
        byte* buffer = null;
        long length = 0;
        Check(NativeBindings.fon_lazy_serialize(handle, &buffer, &length, &error), &error);
        try {
            return DecodeUtf8(buffer, length);
        } finally {
            NativeBindings.fon_buffer_free(buffer, length);
        }
    }
}
