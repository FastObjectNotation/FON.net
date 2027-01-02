# Queries and indexed reads in .NET

## Querying and editing a dump

```csharp
using FON.Core;
using FON.Types;


using FonDump records = Fon.Deserialize("groupId=i:37,score=i:10\ngroupId=i:38,score=i:20\ngroupId=i:37,score=i:30\n");
using FonSelect matches = FonSelect.Parse(
    "SELECT score WHERE groupId IN (37, 38) AND score BETWEEN 10 AND 30 ORDER BY score DESC LIMIT 2"
);

IReadOnlyList<ulong> ids = records.SelectIds(matches); // [2, 1]
bool isMatch = matches.Matches(records[0]);           // true, evaluates just WHERE
foreach ((ulong id, FonCollection record) in records.Select(matches)) {
    using (record) {
        Console.WriteLine($"{id} {record.Get<int>("score")}");
    }
}

long updated = records.Execute("UPDATE SET score = score + 1 WHERE groupId = 37");
long deleted = records.Execute("DELETE WHERE groupId = 38");
```

`Select` and `SelectIds` also accept SQL text. Both use original `ulong` record IDs in query order. `Select` returns owned collections that remain usable after the dump is disposed. Dispose each collection when finished. `SelectIds` skips copying values. `Matches` evaluates the `WHERE` clause on an owned collection or a live view. Pass a positive `maxThreads` to bound worker threads for queries and edits.

`SELECT` supports `*` and explicit field lists, `WHERE`, `ORDER BY`, and `LIMIT`. Predicates support comparisons, `IN`, inclusive `BETWEEN`, `EXISTS`, `AND`, `OR`, and parentheses. Use a dotted path such as `meta.score` to read a nested scalar. The projection stores it under the literal key `meta.score`. Missing projected fields are omitted. Record IDs break ordering ties and give the default order. `LIMIT` applies after ordering.

`UPDATE` and `DELETE` require `WHERE` and return the matched count. `UPDATE` changes existing top-level scalar fields and preserves their types. An invalid assignment aborts the entire update. A successful update invalidates nested views of edited records. Call `Fon.SerializeToFileAuto` separately to save the dump.

## Typed LINQ queries

Use the same `[FonRecord]` models for queries and serialization. For example, an
application can declare this model in its own file.

```csharp
using FON.Records;


[FonRecord]
public sealed partial record Item(int groupId, int score, int count, bool active);
```

Open an indexed source and request only the fields the caller needs.

```csharp
using FON.Types;


using FonIndexedFile records = FonIndexedFile.Open("records.fon", ["groupId"]);
int id = 37;
var results = records.Query<Item>()
    .Where(s => s.groupId == id && s.active)
    .OrderByDescending(s => s.score)
    .Take(100)
    .Select(s => new { s.score, s.count });

Console.WriteLine(results.ToQueryString());
// SELECT score, count WHERE (groupId = 37 AND active = true) ORDER BY score DESC LIMIT 100

foreach (var result in results.ToList()) {
    Console.WriteLine($"{result.score}, {result.count}");
}
```

`ToList()`, `ToListWithIds()`, `First()` and `FirstOrDefault()` run the native query
and accept an optional `maxThreads` argument. `ToListWithIds()` returns pairs of
the original `ulong id` and the mapped `value`. Without a projection, the generated
reader constructs the full model. A projection requests only the listed fields.
A nested member such as `s.meta.rank` maps to the native field path `meta.rank`.
The builder reads captured variables each time it renders or runs the query.
Keep the source open until execution finishes.

Use an editable dump for bulk changes. Each call executes immediately in memory.

```csharp
using FON.Core;
using FON.Types;


using FonDump dump = Fon.Deserialize("groupId=i:37,score=i:10,count=i:20,active=b:1");
FonQuery<Item> group = dump.Query<Item>().Where(s => s.groupId == 37);
int offset = 8;
long updated = group.ExecuteUpdate(set => set
    .SetProperty(s => s.score, s => s.score + offset)
    .SetProperty(s => s.count, s => s.count - 2)
);
long removed = group.Where(s => !s.active).ExecuteDelete();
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

## Reading selected records from a file

```csharp
using FON.Types;


using FonIndexedFile records = FonIndexedFile.Open("records.fon", ["groupId"]);
using FonCollection? first = records.Get(0);
(ulong start, ulong end)? range = records.GetRange(0);
IReadOnlyList<ulong>? ids = records.Lookup("groupId", 37);

using FonSelect matches = FonSelect.Parse("SELECT score WHERE groupId = 37 ORDER BY score LIMIT 100");
foreach ((ulong id, FonCollection record) in records.Select(matches)) {
    using (record) {
        Console.WriteLine($"{id} {record.Get<int>("score")}");
    }
}

records.CreateIndex("category"); // records.Execute("CREATE INDEX ON category") also works
records.Detach();
records.Rebind("records.fon"); // the source must contain the same bytes
```

`FonIndexedFile.Open` scans a read-only file once to collect record offsets and any requested top-level field indexes. The indexes live in memory. `FonIndexedFile.FromBytes` makes a private copy of UTF-8 bytes and builds indexes for that source. Omit the field list to build just the offset index. Each `CreateIndex` or `CREATE INDEX` adds another scan.

Indexed `=` and `IN` filters can skip unrelated records. `Get` parses one full record and returns an owned collection. Projected `Select` parses the requested values from candidate lines, and `SELECT *` returns complete records. `Get` and `GetRange` return `null` for an absent ID. `Lookup` returns `null` when there is no usable index, or an empty list when an index finds no matches. Ranges use byte offsets with an exclusive end.

Keep the source unchanged while the indexed file is open. `Detach` releases the source and retains `count`, ranges, and scalar indexes. `Rebind` checks the length and reads the source to verify its checksum before reusing the index. Rebuild the index if any bytes changed, including line endings.

## Deferred fields

Use `FonLazyFile` to open a document while leaving selected values on disk.
Opening scans all bytes once and keeps an in-memory directory of top-level
fields. A byte-array source is copied in full. Use a file path for bounded
input buffering. No index or cache files are created.

```csharp
using FonLazyFile file = FonLazyFile.Open("records.fon", fields: ["history"], aboveBytes: 1_048_576);
using FonCollection first = file.Get(0);
long loaded = await file.PreloadAsync(maxBytes: 65_536);
using FonCollection payload = await file.LoadAsync(0, "payload");
file.Unload(0, "payload");
using FonCollection changes = new() {
    { "score", 42 }
};
file.Update(0, changes);
file.SaveNew("updated.fon");
```

`PreloadAsync` and `LoadAsync` use the thread pool. Calls on the same file run
one at a time. Cancellation can prevent queued work from starting. An active
native call runs to completion. Dispose each returned collection.

The opening policy defers RAW by default. A matching type letter, a named
field or a size above the limit defers that field. Use an empty type string
to select by name or size alone. Arrays and nested objects load as a unit.
Sizes count encoded bytes, including quotes and brackets.

Preloading selects remaining fields by type or name, then applies the
inclusive size limit to each value. Omit both filters to select all types.
Call it again without a size limit to finish loading. Earlier successful
batches remain available if a later batch fails.

Use `Fields` to inspect original offsets, sizes, types and current load
and edit flags. `Get` returns a snapshot of loaded fields. Loading one field
returns a separate one-field snapshot. `Update` replaces existing top-level
fields. Edited fields cannot be unloaded.

Keep the source unchanged. Range reads check file metadata and the selected
bytes. `Verify` checks the full source checksum. A checksum detects changes
since opening. It cannot validate a payload that was already malformed.
Decoding errors may surface only on load. Reopen after a checkout or merge.

Use `SaveNew` to stream the complete document to a new path. Unchanged bytes
are copied directly, including deferred values. Existing paths are refused.
Serializing the full document into memory allocates the complete output.
