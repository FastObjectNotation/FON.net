# FON — Fast Object Notation

A fast, human-readable, line-oriented serialization format — a compact alternative to JSON for record-style data; each line is one record; values are typed and can nest.

## Features

- **Compact, readable wire format** — `key=type:value` pairs, one record per line.
- **Typed values** — integers of every width, floats, bool, string, binary blobs, nested objects, and arrays of them.
- **Typed records without reflection** — mark a type with `[FonRecord]` and a source generator writes the code that maps it, so it works with trimming and Native AOT.
- **Editable in memory** — add, set, replace and remove fields and records.
- **Queries and indexed reads** — filter, sort, project, and edit a dump with SQL-style statements, or read selected records from a file using in-memory indexes.
- **Z85 binary encoding** for raw blobs (5 ASCII characters per 4 bytes).
- **Nested objects with a depth limit** — nesting depth is configurable through `Fon.MaxDepth` (default 64).
- **Parallel by default** — serialization and parsing of files spread across CPU cores; `maxDegreeOfParallelism` caps the thread count.
- **Deterministic memory management** — `FonDump` and `FonCollection` implement `IDisposable`; a `using` frees their memory as soon as you are done.
- **Cross-platform** — Windows, Linux (glibc and musl), and macOS, on x64 and ARM64.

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

## Usage

### A single record

```csharp
using FON.Core;
using FON.Types;

using var collection = new FonCollection();
collection.Add("id", 42);
collection.Add("name", "Test Item");
collection.Add("price", 99.99);
collection.Add("active", true);
collection.Add("tags", new List<string> { "sale", "featured" });

string text = Fon.SerializeToString(collection);
// id=i:42,name=s:"Test Item",price=d:99.99,active=b:1,tags=s:["sale","featured"]

using var parsed = Fon.DeserializeCollection(text);
int id = parsed.Get<int>("id");
```

### Typed records

Mark a `partial` class, struct or record with `[FonRecord]`. The source generator in the package implements `IFonRecord<T>` on it, so the type maps to and from a record without reflection:

```csharp
using FON.Core;
using FON.Records;

[FonRecord]
public sealed partial record Snapshot(int version, string? activePanelId, IReadOnlyList<string> closedPanelIds, IReadOnlyList<Node> nodes);

[FonRecord]
public sealed partial record Node(string kind, double ratio, IReadOnlyList<string> tabIds);

var snapshot = new Snapshot(1, "explorer", ["output"], [new Node("panel", 0.5, ["explorer"])]);

string text = Fon.SerializeRecord(snapshot);
// version=i:1,activePanelId=s:"explorer",closedPanelIds=s:["output"],nodes=o:[{kind=s:"panel",ratio=d:0.5,tabIds=s:["explorer"]}]

Snapshot back = Fon.DeserializeRecord<Snapshot>(text);
```

Generic code reaches the mapping through the interface:

```csharp
static byte[] Encode<T>(T value) where T : IFonRecord<T> {
    using FonCollection collection = T.ToFon(value);
    return Encoding.UTF8.GetBytes(Fon.SerializeToString(collection));
}
```

How a type is mapped:

- **Written:** every public instance property with a getter, under its own name, in declaration order. A null value writes no key.
- **Read:** the public constructor with the most parameters whose names all match property names, as for a positional record. Without one, the public parameterless constructor runs and every settable property is set. A property the constructor does not take is written but not read back.
- **Missing key:** a nullable member reads as `null`, and a nullable list as an empty list. Any other missing key throws `FonRecordException`.
- **Numbers** widen on read: a stored `int` reads into a `long`, `float` or `double` member, never the other way.
- **Copies:** every value is copied out while reading, so the result stays valid after the collection or dump it came from is disposed.

Member types:

| Member type | Stored as |
|-------------|-----------|
| A type from the [type codes](#type-codes) table | That type |
| An enum | Its name as a string, `mood=s:"calm"`; flags as `"read, write"` |
| `int?`, `double?`, an enum or a record struct made nullable | The value, or no key when `null` |
| Another `[FonRecord]` type | A nested object |
| `T[]`, `List<T>`, `IReadOnlyList<T>` and other `IEnumerable<T>` of numbers, bools, strings, enums, `FonCollection` or `[FonRecord]` types | An array |

An array member reads back as `T[]`; any other list reads back as `List<T>`, so its declared type must accept one. Nested record types must be marked too. A type the generator cannot map is a compile-time error:

| Code | Error |
|------|-------|
| `FON001` | The type, or a type containing it, is not `partial`. |
| `FON002` | A member's type cannot be stored. The message names the member. |
| `FON003` | No constructor can be used for reading. |
| `FON004` | The type is generic, abstract, static or a `ref struct`. |
| `FON005` | A getter or setter of a member is not accessible from the type. |
| `FON006` | Two public properties have the same name. |

### Many records

```csharp
using var dump = new FonDump();
dump.TryAdd(0, new FonCollection { { "id", 0 }, { "text", "Hi" } });
dump.TryAdd(1, new FonCollection { { "id", 1 }, { "text", "Hello" } });
dump.TryAdd(2, new FonCollection { { "id", 2 }, { "text", "World" } });

// Write to a file (auto-selects the best method)
await Fon.SerializeToFileAutoAsync(dump, new FileInfo("data.fon"));

// Read it back
using var loaded = await Fon.DeserializeFromFileAutoAsync(new FileInfo("data.fon"));

foreach (var (id, record) in loaded) {
    Console.WriteLine($"Record {id}: id={record.Get<int>("id")}");
}

// In memory
using var fromText = Fon.Deserialize(Fon.SerializeToString(dump));
```

### Nested objects and arrays of objects

```csharp
var address = new FonCollection {
    { "city", "NY" },
    { "zip", 10001 }
};

// The address now belongs to user; do not use it directly afterwards.
using var user = new FonCollection {
    { "id", 42 },
    { "addr", address }
};

var items = new List<FonCollection> {
    new() { { "id", 1 }, { "qty", 5 } },
    new() { { "id", 2 }, { "qty", 3 } }
};
user.Add("items", items);

FonCollection addr = user.Get<FonCollection>("addr");
string city = addr.Get<string>("city");

foreach (FonCollection item in user.Get<List<FonCollection>>("items")) {
    Console.WriteLine(item.Get<int>("qty"));
}
```

### Editing records

Fields of a collection can be added, replaced, and removed:

```csharp
using var record = new FonCollection { { "id", 1 }, { "price", 10 } };

record.Set("price", 12.5);        // upsert: replaces the value and its type
record.Set("note", "new field");  // upsert: adds the key when it is absent
record.Remove("note");            // true; false if the key was absent
record.Add("tag", "sale");        // InvalidOperationException if the key exists
```

Records in a dump are added, replaced, and removed by id:

```csharp
using var dump = new FonDump();
dump.Add(10, new FonCollection { { "name", "a" } });   // InvalidOperationException if the id exists
dump.Set(10, new FonCollection { { "name", "b" } });   // upsert
dump.Replace(10, new FonCollection { { "name", "c" } }); // KeyNotFoundException if the id is absent
dump.Remove(10);                                       // true; false if the id was absent

dump.Set(1, new FonCollection { { "name", "x" } });
dump.Set(2, new FonCollection { { "name", "y" } });
int removed = dump.RemoveMany(new ulong[] { 1, 2, 3 }); // 2; id 3 is absent and is ignored

dump.Set(5, new FonCollection { { "name", "z" } });
dump[5].Set("name", "edited");   // a record can be edited in place through its view
```

Ids are stable while the dump is in memory. Serializing the dump renumbers the records 0, 1, 2, … in ascending id order, so the ids of a loaded dump are its line numbers.

### Querying and editing a dump

```csharp
using FonDump drawing = Fon.Deserialize("canvasId=i:37,x=i:10\ncanvasId=i:38,x=i:20\ncanvasId=i:37,x=i:30\n");
using FonSelect shapes = FonSelect.Parse(
    "SELECT x WHERE canvasId IN (37, 38) AND x BETWEEN 10 AND 30 ORDER BY x DESC LIMIT 2"
);

IReadOnlyList<ulong> ids = drawing.SelectIds(shapes); // [2, 1]
bool matches = shapes.Matches(drawing[0]);           // true, evaluates just WHERE
foreach ((ulong id, FonCollection record) in drawing.Select(shapes)) {
    using (record) {
        Console.WriteLine($"{id} {record.Get<int>("x")}");
    }
}

long updated = drawing.Execute("UPDATE SET x = x + 1 WHERE canvasId = 37");
long deleted = drawing.Execute("DELETE WHERE canvasId = 38");
```

`Select` and `SelectIds` also accept SQL text. Both use original `ulong` record IDs in query order. `Select` returns owned collections that remain usable after the dump is disposed. Dispose each collection when finished. `SelectIds` skips copying values. `Matches` evaluates the `WHERE` clause on an owned collection or a live view. Pass a positive `maxThreads` to bound worker threads for queries and edits.

`SELECT` supports `*` and explicit field lists, `WHERE`, `ORDER BY`, and `LIMIT`. Predicates support comparisons, `IN`, inclusive `BETWEEN`, `EXISTS`, `AND`, `OR`, and parentheses. Use a dotted path such as `meta.x` to read a nested scalar. The projection stores it under the literal key `meta.x`. Missing projected fields are omitted. Record IDs break ordering ties and give the default order. `LIMIT` applies after ordering.

`UPDATE` and `DELETE` require `WHERE` and return the matched count. `UPDATE` changes existing top-level scalar fields and preserves their types. An invalid assignment aborts the entire update. A successful update invalidates nested views of edited records. Call `Fon.SerializeToFileAuto` separately to save the dump.

### Typed LINQ queries

Use the same `[FonRecord]` models for queries and serialization. For example, an
application can declare this model in its own file.

```csharp
using FON.Records;


[FonRecord]
public sealed partial record Shape(int canvasId, int x, int y, bool visible);
```

Open an indexed source and read only the fields needed for a canvas preview.

```csharp
using FON.Types;


using FonIndexedFile drawing = FonIndexedFile.Open("drawing.fon", ["canvasId"]);
int id = 37;
var points = drawing.Query<Shape>()
    .Where(s => s.canvasId == id && s.visible)
    .OrderByDescending(s => s.x)
    .Take(100)
    .Select(s => new { s.x, s.y });

Console.WriteLine(points.ToQueryString());
// SELECT x, y WHERE (canvasId = 37 AND visible = true) ORDER BY x DESC LIMIT 100

foreach (var point in points.ToList()) {
    Console.WriteLine($"{point.x}, {point.y}");
}
```

`ToList()`, `ToListWithIds()`, `First()` and `FirstOrDefault()` run the native query
and accept an optional `maxThreads` argument. `ToListWithIds()` returns pairs of
the original `ulong id` and the mapped `value`. Without a projection, the generated
reader constructs the full model. A projection requests only the listed fields.
A nested member such as `s.meta.z` maps to the native field path `meta.z`.
The builder reads captured variables each time it renders or runs the query.
Keep the source open until execution finishes.

Use an editable dump for bulk changes. Each call executes immediately in memory.

```csharp
using FON.Core;
using FON.Types;


using FonDump dump = Fon.Deserialize("canvasId=i:37,x=i:10,y=i:20,visible=b:1");
FonQuery<Shape> canvas = dump.Query<Shape>().Where(s => s.canvasId == 37);
int offset = 8;
long moved = canvas.ExecuteUpdate(set => set
    .SetProperty(s => s.x, s => s.x + offset)
    .SetProperty(s => s.y, s => s.y - 2)
);
long removed = canvas.Where(s => !s.visible).ExecuteDelete();
```

- Filters support scalar comparisons, boolean properties, `&&`, `||`, array
  or list `Contains` for `IN`, and `HasValue` or `!= null` for `EXISTS`.
  FON comparisons skip missing values. Use two comparisons for a closed range.
- Order by one field before calling `Take`. Project a scalar property or use
  constructor arguments or object initializers made of scalar property paths.
  Missing nullable values become null. Missing required numeric or boolean fields throw.
- Both edit methods require `Where` and an unordered dump query. `Take` limits
  the affected count. Set an existing top-level field to a literal or apply
  `+`, `-`, `*` or `/` to that same field. All assignments succeed or fail together.
- The builder translates a subset of LINQ. Unsupported expressions, such as a
  method call on a row or a comparison between two fields, throw
  `NotSupportedException`. There is no implicit full-file fallback or change tracking.
  Use `ToQueryString()` to inspect the generated statement, including literal values.

### Reading selected records from a file

```csharp
using FonIndexedFile drawing = FonIndexedFile.Open("drawing.fon", ["canvasId"]);
using FonCollection? first = drawing.Get(0);
(ulong start, ulong end)? range = drawing.GetRange(0);
IReadOnlyList<ulong>? ids = drawing.Lookup("canvasId", 37);

using FonSelect shapes = FonSelect.Parse("SELECT x WHERE canvasId = 37 ORDER BY x LIMIT 100");
foreach ((ulong id, FonCollection record) in drawing.Select(shapes)) {
    using (record) {
        Console.WriteLine($"{id} {record.Get<int>("x")}");
    }
}

drawing.CreateIndex("layer"); // drawing.Execute("CREATE INDEX ON layer") also works
drawing.Detach();
drawing.Rebind("drawing.fon"); // the source must contain the same bytes
```

`FonIndexedFile.Open` scans a read-only file once to collect record offsets and any requested top-level field indexes. The indexes live in memory. `FonIndexedFile.FromBytes` makes a private copy of UTF-8 bytes and builds indexes for that source. Omit the field list to build just the offset index. Each `CreateIndex` or `CREATE INDEX` adds another scan.

Indexed `=` and `IN` filters can skip unrelated records. `Get` parses one full record and returns an owned collection. Projected `Select` parses the requested values from candidate lines, and `SELECT *` returns complete records. `Get` and `GetRange` return `null` for an absent ID. `Lookup` returns `null` when there is no usable index, or an empty list when an index finds no matches. Ranges use byte offsets with an exclusive end.

Keep the source unchanged while the indexed file is open. `Detach` releases the source and retains `count`, ranges, and scalar indexes. Use `Rebind` with a path or bytes to read again without rebuilding the index. It checks the byte length only. The caller must ensure identical contents, including line endings, or reopen a fresh index.

### Binary data and parse options

```csharp
using var blob = new FonCollection {
    { "data", new RawData(new byte[] { 1, 2, 3 }) }
};

string text = Fon.SerializeToString(blob);   // data=r:"0rJu61"

byte[] bytes = blob.Get<RawData>("data").data;
```

Parse options:

```csharp
Fon.DeserializeRawUnpack = true;  // decode RawData blobs while parsing
Fon.MaxDepth = 64;                // maximum bracket nesting; default 64

// Limit the threads used for file serialization and parsing
await Fon.SerializeToFileAutoAsync(dump, new FileInfo("data.fon"), maxDegreeOfParallelism: 4);
```

## Memory and lifetime

There are three kinds of collection objects:

- **Owned collection** — created with `new FonCollection()`, returned by `Clone()`, `Select` or `FonIndexedFile.Get`, or parsed from a single line with `Fon.DeserializeCollection`. It owns native memory. Call `Dispose()` (or use `using`) when you are done.
- **Dump** — created with `new FonDump()` or parsed with `Fon.Deserialize` and the file readers. It owns native memory and is disposed the same way.
- **View** — a `FonCollection` read from a dump (`dump.Get(id)`, `dump[id]`, `TryGet`, enumeration) or from a nested collection (`Get<FonCollection>`, `Get<List<FonCollection>>`). A view owns nothing. It keeps its dump or owned root collection alive, so the memory stays valid for as long as the view is used.

A view is valid until the data it refers to changes:

```csharp
using var dump = Fon.Deserialize("id=i:1\nid=i:2");
FonCollection record = dump.Get(0);

record.Set("id", 5);   // a view survives edits to its own fields
dump.Remove(0);
record.Get<int>("id"); // FonStaleViewException: the record was removed
```

- A record view goes stale when its record is replaced or removed. Views of other records are not affected.
- A nested view goes stale when any field in its record changes, or when the root collection it was read from is changed. The collection that was changed is still valid.
- `FonStaleViewException` is thrown on use. Read the value again from its owner to get a valid view.
- Using a view, or an owned collection, after `Dispose()` (of it or of its owner) throws `ObjectDisposedException`.

Putting a collection into another collection or dump moves it:

```csharp
var child = new FonCollection { { "x", 1 } };
using var parent = new FonCollection { { "child", child } };

child.Get<int>("x");   // ObjectDisposedException: child now belongs to parent
```

- `Add`, `TryAdd`, `Set`, a dump's `Add`, `TryAdd`, `Set`, and `Replace`, and each element of a list all take ownership of the collection passed in.
- A failed put leaves the collection with the caller, still usable. This includes adding to an existing key or id.
- A view cannot be put into a container (`ArgumentException`). Call `Clone()` first and put the copy.
- A collection cannot be put into itself, into its own nested view, or twice in the same list (`ArgumentException`).
- `Clone()` returns a deep copy as a new owned collection. It works on views too.

The types are not thread-safe. A dump, its records and their views must not be used from two threads at the same time, and must not be disposed while another thread is using them.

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

`FonDump.Query<T>()` and `FonIndexedFile.Query<T>()` start a [typed LINQ query](#typed-linq-queries)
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
