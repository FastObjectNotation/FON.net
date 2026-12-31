# Records in .NET

## A single record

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

## Typed records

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
| A type from the [type codes](reference.md#type-codes) table | That type |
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

## Many records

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

## Nested objects and arrays of objects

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

## Editing records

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

## Binary data and parse options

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
