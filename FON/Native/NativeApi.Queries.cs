using FON.Types;

namespace FON.Native;


internal static unsafe partial class NativeApi {
    internal static IntPtr ParseSelect(string sql) {
        byte[] bytes = Encode(sql);
        FonError error = default;
        fixed (byte* pointer = bytes) {
            return CheckHandle(NativeBindings.fon_select_parse(pointer, bytes.Length, &error), &error);
        }
    }


    internal static bool SelectMatches(IntPtr query, IntPtr collection) {
        FonError error = default;
        int matched = 0;
        Check(NativeBindings.fon_select_matches(query, collection, &matched, &error), &error);
        return matched != 0;
    }


    internal static (ulong id, FonCollection record)[] DumpSelect(IntPtr dump, IntPtr query, int maxThreads) {
        FonError error = default;
        IntPtr rows = NativeBindings.fon_dump_select(dump, query, maxThreads, 0, &error);
        return TakeRows(CheckHandle(rows, &error));
    }


    internal static ulong[] DumpSelectIds(IntPtr dump, IntPtr query, int maxThreads) {
        FonError error = default;
        IntPtr rows = CheckHandle(NativeBindings.fon_dump_select(dump, query, maxThreads, 1, &error), &error);
        try {
            return ReadRowIds(rows);
        } finally {
            NativeBindings.fon_rows_free(rows);
        }
    }


    internal static long DumpExecute(IntPtr dump, string sql, int maxThreads) {
        byte[] bytes = Encode(sql);
        FonError error = default;
        long affected = 0;
        fixed (byte* pointer = bytes) {
            Check(NativeBindings.fon_dump_execute(dump, pointer, bytes.Length, maxThreads, &affected, &error), &error);
        }
        return affected;
    }


    internal static IntPtr IndexedOpen(ReadOnlySpan<byte> source, bool isPath, byte[] fields) {
        FonError error = default;
        fixed (byte* sourcePointer = source, fieldsPointer = fields) {
            IntPtr indexed = NativeBindings.fon_indexed_open(
                sourcePointer,
                source.Length,
                isPath ? 1 : 0,
                fieldsPointer,
                fields.Length,
                &error
            );
            return CheckHandle(indexed, &error);
        }
    }


    internal static FonCollection? IndexedGet(IntPtr indexed, ulong id) {
        FonError error = default;
        IntPtr collection = NativeBindings.fon_indexed_get(indexed, id, &error);
        if (collection == IntPtr.Zero && error.Code == FonResultCode.NotFound) {
            return null;
        }
        return FonCollection.FromOwnedHandle(CheckHandle(collection, &error));
    }


    internal static (ulong id, FonCollection record)[] IndexedSelect(IntPtr indexed, IntPtr query, int maxThreads) {
        FonError error = default;
        IntPtr rows = NativeBindings.fon_indexed_select(indexed, query, maxThreads, &error);
        return TakeRows(CheckHandle(rows, &error));
    }


    internal static void IndexedExecute(IntPtr indexed, string text, bool isField) {
        byte[] bytes = Encode(text);
        FonError error = default;
        fixed (byte* pointer = bytes) {
            int result = NativeBindings.fon_indexed_execute(indexed, pointer, bytes.Length, isField ? 1 : 0, &error);
            Check(result, &error);
        }
    }


    internal static (ulong start, ulong end)? IndexedRange(IntPtr indexed, ulong id) {
        FonError error = default;
        ulong start = 0;
        ulong end = 0;
        int result = NativeBindings.fon_indexed_range(indexed, id, &start, &end, &error);
        if (result == FonResultCode.NotFound) {
            return null;
        }
        Check(result, &error);
        return (start, end);
    }


    internal static ulong[]? IndexedLookup(IntPtr indexed, string field, IntPtr probe) {
        byte[] bytes = Encode(field);
        FonError error = default;
        long count = 0;
        fixed (byte* pointer = bytes) {
            int result = NativeBindings.fon_indexed_lookup(
                indexed,
                pointer,
                bytes.Length,
                probe,
                null,
                0,
                &count,
                &error
            );
            if (result == FonResultCode.NotFound) {
                return null;
            }
            Check(result, &error);
            if (count == 0) {
                return Array.Empty<ulong>();
            }

            ulong[] ids = new ulong[count];
            fixed (ulong* buffer = ids) {
                result = NativeBindings.fon_indexed_lookup(
                    indexed,
                    pointer,
                    bytes.Length,
                    probe,
                    buffer,
                    ids.Length,
                    &count,
                    &error
                );
            }
            Check(result, &error);
            return ids;
        }
    }


    internal static void IndexedDetach(IntPtr indexed) {
        FonError error = default;
        Check(NativeBindings.fon_indexed_detach(indexed, &error), &error);
    }


    internal static void IndexedRebind(IntPtr indexed, ReadOnlySpan<byte> source, bool isPath) {
        FonError error = default;
        fixed (byte* pointer = source) {
            int result = NativeBindings.fon_indexed_rebind(indexed, pointer, source.Length, isPath ? 1 : 0, &error);
            Check(result, &error);
        }
    }


    private static IntPtr CheckHandle(IntPtr handle, FonError* error) {
        if (handle == IntPtr.Zero) {
            throw CreateException(error->Code, error);
        }
        return handle;
    }


    private static ulong[] ReadRowIds(IntPtr rows) {
        int count = checked((int)NativeBindings.fon_rows_size(rows));
        if (count == 0) {
            return Array.Empty<ulong>();
        }

        ulong[] ids = new ulong[count];
        long actual = 0;
        FonError error = default;
        fixed (ulong* buffer = ids) {
            Check(NativeBindings.fon_rows_ids(rows, buffer, ids.Length, &actual, &error), &error);
        }
        return ids;
    }


    private static (ulong id, FonCollection record)[] TakeRows(IntPtr rows) {
        try {
            ulong[] ids = ReadRowIds(rows);
            if (ids.Length == 0) {
                return Array.Empty<(ulong, FonCollection)>();
            }

            (ulong id, FonCollection record)[] result = new (ulong, FonCollection)[ids.Length];
            int taken = 0;
            FonError error = default;
            try {
                for (; taken < ids.Length; taken++) {
                    IntPtr collection = CheckHandle(NativeBindings.fon_rows_take(rows, taken, &error), &error);
                    result[taken] = (ids[taken], FonCollection.FromOwnedHandle(collection));
                }
            } catch {
                for (int i = 0; i < taken; i++) {
                    result[i].record.Dispose();
                }
                throw;
            }
            return result;
        } finally {
            NativeBindings.fon_rows_free(rows);
        }
    }
}
