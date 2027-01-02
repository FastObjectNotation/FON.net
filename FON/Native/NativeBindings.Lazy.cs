using System.Runtime.InteropServices;

namespace FON.Native;


public static unsafe partial class NativeBindings {
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_lazy_open(
        byte* data,
        long length,
        int sourceKind,
        byte* rules,
        long rulesLength,
        long limit,
        FonError* error
    );

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void fon_lazy_free(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern long fon_lazy_size(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_lazy_get(
        IntPtr handle,
        ulong id,
        byte* key,
        long length,
        int mode,
        FonError* error
    );

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_lazy_update(IntPtr handle, ulong id, IntPtr changes, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_lazy_unload(IntPtr handle, ulong id, byte* key, long length, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_lazy_preload(
        IntPtr handle,
        byte* rules,
        long length,
        long limit,
        int maxThreads,
        long* count,
        FonError* error
    );

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_lazy_verify(IntPtr handle, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_lazy_save_new(IntPtr handle, byte* path, long length, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_lazy_serialize(IntPtr handle, byte** data, long* length, FonError* error);
}
