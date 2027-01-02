# FON reference for .NET

## Format

A record is a line of comma-separated `key=type:value` pairs:

```
key=type:value,key2=type2:value2
```

A file holds one record per line. Records are identified by their line number (0-based) when the file is loaded, so an empty line is an empty record.

Parsing is strict: malformed text is an error, never a guess. An integer with trailing characters, a bool other than `0` or `1`, a missing, doubled or trailing comma, a repeated key and an unknown escape are all rejected, and an error in a file names the line (`line 12: ...`).

### Examples

```
# Simple values
name=s:"John",age=i:30,balance=d:1234.56

# Arrays
scores=i:[95,87,92,88]

# Binary data (Z85 encoded)
data=r:"0rJu61"
```

```
# Nested objects
user=o:{id=i:42,name=s:"Bob",addr=o:{city=s:"NY",zip=i:10001}}

# Arrays of objects
items=o:[{id=i:1,qty=i:5},{id=i:2,qty=i:3}]

# Empty object and empty array of objects
empty=o:{},none=o:[]
```

### Type codes

| Code | C# type | Example |
|------|---------|---------|
| `e` | `byte` | `count=e:255` |
| `t` | `short` | `year=t:2024` |
| `i` | `int` | `id=i:42` |
| `u` | `uint` | `flags=u:12345` |
| `l` | `long` | `timestamp=l:1234567890` |
| `g` | `ulong` | `bignum=g:18446744073709551615` |
| `f` | `float` | `ratio=f:3.14` |
| `d` | `double` | `precise=d:3.141592653589793` |
| `s` | `string` | `name=s:"Hello"` |
| `b` | `bool` | `active=b:1` |
| `r` | `RawData` | `data=r:"0rJu61"` |
| `o` | `FonCollection` | `user=o:{id=i:1,name=s:"Bob"}` |

Every type except `RawData` has an array form written as `[...]` after the colon: `values=i:[1,2,3,4,5]`, `tags=s:["sale","featured"]`, `flags=b:[1,0]`. Arrays of objects use the `o` code with `{...}` items: `items=o:[{id=i:1},{id=i:2}]`.

## Install

```bash
dotnet add package FastObjectNotation
```

One package. NuGet selects the binaries for your project's runtime identifier at restore time; see [Platform support](#platform-support).

## API

### `FonCollection` (namespace `FON.Types`)

| Member | Description |
|--------|-------------|
| `new FonCollection()` | Creates an empty owned collection. |
| `this[string key]` | Reads the value; `KeyNotFoundException` if the key is absent. Assigning is `Set`. |
| `Count` | Number of keys. |
| `Keys` | All keys in insertion order (`IReadOnlyList<string>`). |
| `Add(string key, object value)` | Adds a new key; `InvalidOperationException` if it exists. |
| `TryAdd(string key, object value)` | Adds a new key; returns `false` if it exists. |
| `Set(string key, object value)` | Stores the value, replacing any existing value and its type. |
| `Remove(string key)` | Removes the key; returns `false` if it was absent. |
| `ContainsKey(string key)` | Returns whether the key exists. |
| `KindOf(string key)` | Returns the `FonKind?` of the value, or `null` if the key is absent. |
| `Get(string key)` | Reads the value as `object`. |
| `Get<T>(string key)` | Reads the value as `T`; `KeyNotFoundException` if absent, `InvalidCastException` if the type differs. |
| `TryGet(string key)` | Reads the value as `object?`; `null` if absent. |
| `TryGet<T>(string key)` | Reads a reference-type value as `T?`; `null` if absent or of another type. |
| `TryGetNullable<T>(string key)` | Reads a value-type value as `T?`; `null` if absent or of another type. |
| `Clone()` | Returns a deep copy as a new owned collection. |
| `Serialize<T>(T obj)` | Static. Copies the public, non-null properties of `obj` into a new collection, using reflection. Prefer a `[FonRecord]` type. |
| `Deserialize<T>()` | Creates a `T` and sets its public properties from the matching keys, using reflection. Prefer a `[FonRecord]` type. |
| `Dispose()` | Frees the native memory of an owned collection. |

Enumeration yields `KeyValuePair<string, object>` in insertion order.

### `FonKind` and `FonType` (namespace `FON.Types`)

`FonKind` is `readonly record struct FonKind(FonType Type, bool IsArray)`. For an array, `Type` is the element type. `FonType` has the values `Byte`, `Short`, `Int`, `UInt`, `Long`, `ULong`, `Float`, `Double`, `Bool`, `String`, `Raw`, and `Object`.

### `FonDump` (namespace `FON.Types`)

| Member | Description |
|--------|-------------|
| `new FonDump()` | Creates an empty owned dump. |
| `new FonDump(int capacity)` | Same as `new FonDump()`; the capacity is not used. |
| `this[ulong id]` | Reads the record as a view; `KeyNotFoundException` if the id is absent. Assigning is `Set`. |
| `Count` | Number of records. |
| `Ids` | All ids in ascending order (`IReadOnlyList<ulong>`). |
| `Add(ulong id, FonCollection record)` | Adds a record; `InvalidOperationException` if the id exists. |
| `TryAdd(ulong id, FonCollection record)` | Adds a record; returns `false` if the id exists. |
| `Set(ulong id, FonCollection record)` | Stores a record under the id, replacing any existing one. |
| `Replace(ulong id, FonCollection record)` | Replaces an existing record; `KeyNotFoundException` if the id is absent. |
| `Remove(ulong id)` | Removes the record; returns `false` if the id was absent. |
| `RemoveMany(IEnumerable<ulong> ids)` | Removes the records; returns how many were removed. Absent and duplicate ids are ignored. |
| `ContainsId(ulong id)` | Returns whether a record with the id exists. |
| `Get(ulong id)` | Reads the record as a view; `KeyNotFoundException` if the id is absent. |
| `TryGet(ulong id)` | Reads the record as a view; `null` if the id is absent. |
| `Select(string sql or FonSelect query, int maxThreads = 0)` | Runs a SELECT and returns `(ulong id, FonCollection record)` pairs in query order. Each collection is owned. |
| `SelectIds(string sql or FonSelect query, int maxThreads = 0)` | Runs a SELECT and returns just the IDs in query order. |
| `Execute(string sql, int maxThreads = 0)` | Applies an UPDATE or DELETE in memory and returns the affected count. |
| `Dispose()` | Frees the native memory of the dump. |

Enumeration yields `KeyValuePair<ulong, FonCollection>` in ascending id order.

### `FonQuery<T>` and `FonSelection<TResult>` (namespace `FON.Types`)

`FonDump.Query<T>()` and `FonIndexedFile.Query<T>()` start a [typed LINQ query](queries.md#typed-linq-queries)
for an `IFonRecord<T>` model. A query can be reused or refined without changing the original.

| Method | Result |
|---|---|
| `Where`, `OrderBy`, `OrderByDescending`, `Take` | Filtered, ordered or limited query. |
| `Select` | A typed projection that also supports `Take`. |
| `ToQueryString` | Native query text with current captured values. |
| `ToList`, `ToListWithIds`, `First`, `FirstOrDefault` | Mapped values independent of the source. |
| `ExecuteUpdate`, `ExecuteDelete` | Affected record count on an editable dump. |

### `FonSelect` and `FonIndexedFile` (namespace `FON.Types`)

| Member | Description |
|--------|-------------|
| `FonSelect.Parse(string sql)` | Parses a reusable SELECT. |
| `FonSelect.Matches(FonCollection collection)` | Evaluates the predicate against one collection. |
| `FonIndexedFile.Open(string path, IEnumerable<string>? fields = null)` | Opens a read-only source file with optional scalar indexes. |
| `FonIndexedFile.FromBytes(ReadOnlySpan<byte> source, IEnumerable<string>? fields = null)` | Opens a private copy of the source bytes with optional scalar indexes. |
| `count` | Number of source records. |
| `Get(ulong id)` | Returns an owned record or `null` if absent. |
| `GetRange(ulong id)` | Returns `(ulong start, ulong end)` with an exclusive byte end, or `null` if absent. |
| `Lookup(string field, object value)` | Returns IDs for a FON number, boolean, or string. Returns `null` if no index can answer the lookup. |
| `Select(string sql or FonSelect query, int maxThreads = 0)` | Runs a SELECT and returns `(ulong id, FonCollection record)` pairs in query order. Each collection is owned. |
| `CreateIndex(string field)` / `Execute(string sql)` | Adds an index for a top-level scalar field. |
| `Detach()` | Releases the source while keeping the indexes. |
| `Rebind(string path)` / `Rebind(ReadOnlySpan<byte> source)` | Attaches identical data to a detached index. |
| `Dispose()` | Releases the query or indexed source and its native resources. |

### Records (namespace `FON.Records`)

| Member | Description |
|--------|-------------|
| `[FonRecord]` | Marks a `partial` class, struct or record for the source generator. |
| `IFonRecord<TSelf>` | Implemented by the generator: `static abstract FonCollection ToFon(TSelf value)` writes a new owned collection, `static abstract TSelf FromFon(FonCollection collection)` reads one. |
| `FonRecordException` | A required key is missing, or a key holds a value that does not fit its member. |

### Module functions (`Fon`, namespace `FON.Core`)

| Function | Description |
|----------|-------------|
| `Fon.SerializeToString(FonCollection)` | Serializes one record to a line, without a trailing newline. |
| `Fon.SerializeToString(FonDump)` | Serializes a dump, one line per record. |
| `Fon.Deserialize(string)` / `Fon.Deserialize(ReadOnlySpan<byte>)` | Parses multi-line UTF-8 text into a new `FonDump`. |
| `Fon.DeserializeCollection(string)` / `Fon.DeserializeCollection(ReadOnlySpan<byte>)` | Parses one line into a new owned `FonCollection`. |
| `Fon.SerializeRecord<T>(T)` | Writes a `[FonRecord]` value as one line, without a trailing newline. |
| `Fon.DeserializeRecord<T>(string)` / `Fon.DeserializeRecord<T>(ReadOnlySpan<byte>)` | Reads a `[FonRecord]` value from one line. |
| `Fon.ToCollection<T>(T)` | Writes a `[FonRecord]` value into a new owned collection. |
| `Fon.FromCollection<T>(FonCollection)` | Reads a `[FonRecord]` value from a collection or a view. |
| `Fon.SerializeToFileAutoAsync(dump, FileInfo, int? maxDegreeOfParallelism = null)` | Writes a dump to a file. Recommended. |
| `Fon.SerializeToFileAuto(dump, FileInfo, int? maxDegreeOfParallelism = null)` | Synchronous version of the above. |
| `Fon.SerializeToFileAsync`, `Fon.SerializeToFilePipelineAsync`, `Fon.SerializeToFileChunkedAsync(dump, FileInfo, int chunkSize = 1000, …)` | Same as `SerializeToFileAutoAsync`; kept for compatibility. |
| `Fon.DeserializeFromFileAutoAsync(FileInfo, int? maxDegreeOfParallelism = null)` | Reads a file into a new `FonDump`. Recommended. |
| `Fon.DeserializeFromFileAsync`, `Fon.DeserializeFromFileChunkedAsync(FileInfo, int chunkSize = 10000, …)` | Same as `DeserializeFromFileAutoAsync`; kept for compatibility. |
| `Fon.DeserializeRawUnpack` | `bool`. When `true`, `RawData` blobs are decoded while parsing. Default `false`. |
| `Fon.MaxDepth` | `int`. Maximum nesting of `{}` and `[]`. Must be at least 1; default `64`; values above `128` act as `128`. |

### Exceptions

| Exception | Raised when |
|-----------|-------------|
| `ArgumentException` | A key contains `=`, `"`, `{`, `}`, `[`, `]`, CR or LF, or starts with `,`; a string or key holds a lone surrogate; a view or a repeated collection is put into a container. |
| `KeyNotFoundException` | A key or id is absent on read, or on `Replace`. |
| `InvalidCastException` | `Get<T>` finds a value of another type. |
| `InvalidOperationException` | `Add` finds an existing key or id. |
| `FonStaleViewException` | A view outlived the data it refers to. Derives from `FonNativeException`. |
| `FonRecordException` | Reading a `[FonRecord]` type finds a required key missing, or a value that does not fit its member. |
| `ObjectDisposedException` | An owned collection or dump is used after `Dispose()`, after it was moved into a container, or through a view of a disposed owner. |
| `FonNativeException` | Parse, write, and file errors. The `Code` property holds the result code, for example `1` for a missing file. |

### FonLazyFile

[Examples and load policies](queries.md#deferred-fields) cover staged loading
and editing. Opening scans the entire source once. Only selected top-level
values are deferred. Each array or nested object is a single value.

| Operation | Behavior |
| --- | --- |
| `FonLazyFile.Open(path)` | Defers RAW by default. Select by type, name or encoded size. |
| `Get(id)` | Returns an independent snapshot of loaded fields. |
| `Fields(id)` | Reports original byte ranges and types, plus loaded and dirty flags. |
| `Load(id, key)` | Reads one field on demand and returns a one-field snapshot. |
| `Unload(id, key)` | Releases a clean value. Existing snapshots remain valid. |
| `Preload(maxBytes: n)` | Loads matching deferred fields up to a per-value size limit and returns the count. |
| `Update(id, changes)` | Replaces existing fields in memory. |
| `Verify()` | Checks all source bytes against the original checksum. |
| `SaveNew(path)` | Streams the complete document to a new path, preserving untouched bytes. |
| `Serialize()` | Materializes the complete output in memory. |

Set `types` to an empty string to select only by field name or size.
`aboveBytes` defers values strictly above the threshold, including quotes or
brackets in the byte count. The application chooses when to preload.
Keep the source unchanged. Rebinding a detached record index now checks the
length and checksum before reusing offsets.

`LoadAsync` and `PreloadAsync` queue work on the thread pool. Dispose each
returned collection. Inspect `FonNativeException.Code` using `FonResultCode`.

## Platform support

The `FastObjectNotation` package embeds binaries for `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `linux-musl-x64`, `linux-musl-arm64`, `osx-x64`, and `osx-arm64` under `runtimes/{rid}/native/`. NuGet copies the one matching your project's runtime identifier at restore and publish time, so nothing else needs configuring.

If the library cannot be found or loaded at runtime, calls into `FonDump`, `FonCollection`, and `Fon` throw `DllNotFoundException`. This almost always means the project was published for a runtime identifier the package does not cover, or, in Docker or Alpine images, that the app was published as `linux-x64` instead of `linux-musl-x64`.

## Build and test

```bash
git clone --recurse-submodules https://github.com/FastObjectNotation/FON.net.git
cd FON.net

# Build the native library
cargo build --release --manifest-path FON.Native/Cargo.toml

# Build and run the tests
dotnet test FON.slnx -c Release
```

The `FON` project copies `FON.Native/target/release/fon_native.dll` (or `libfon_native.so` / `libfon_native.dylib` on other platforms) next to the assembly, so build the library before the .NET projects.
