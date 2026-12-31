using System.Runtime.InteropServices;

namespace FON.Native;


public static unsafe partial class NativeBindings {
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_select_parse(byte* sql, long length, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void fon_select_free(IntPtr query);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_select_matches(IntPtr query, IntPtr collection, int* matched, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_dump_select(
        IntPtr dump,
        IntPtr query,
        int maxThreads,
        int idsOnly,
        FonError* error
    );

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_dump_execute(
        IntPtr dump,
        byte* sql,
        long length,
        int maxThreads,
        long* affected,
        FonError* error
    );

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void fon_rows_free(IntPtr rows);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern long fon_rows_size(IntPtr rows);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_rows_ids(IntPtr rows, ulong* buffer, long capacity, long* actual, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_rows_take(IntPtr rows, long position, FonError* error);


    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_indexed_open(
        byte* source,
        long length,
        int isPath,
        byte* fields,
        long fieldsLength,
        FonError* error
    );

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void fon_indexed_free(IntPtr indexed);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern long fon_indexed_size(IntPtr indexed);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_indexed_get(IntPtr indexed, ulong id, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr fon_indexed_select(IntPtr indexed, IntPtr query, int maxThreads, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_indexed_execute(IntPtr indexed, byte* text, long length, int isField, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_indexed_range(IntPtr indexed, ulong id, ulong* start, ulong* end, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_indexed_lookup(
        IntPtr indexed,
        byte* field,
        long length,
        IntPtr probe,
        ulong* buffer,
        long capacity,
        long* actual,
        FonError* error
    );

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_indexed_detach(IntPtr indexed, FonError* error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int fon_indexed_rebind(IntPtr indexed, byte* source, long length, int isPath, FonError* error);
}
