# FON for .NET

Fast Object Notation (FON) is a text format for typed records. Each line is one record, and each
field uses `key=type:value`. A file can contain different kinds of records.

```text
id=i:42,name=s:"Ada",active=b:1
id=i:43,name=s:"Lin",active=b:0
```

Here `i` means a 32-bit integer, `s` a string, and `b` a boolean. FON also
supports other numeric types, nested records, arrays and binary data encoded
as Z85. Separate lines let Git merge edits to different records.

## Install

```sh
dotnet add package FastObjectNotation
```

The package targets .NET 10 and includes native libraries for Windows, Linux
and macOS on x64 and ARM64.

## Read and write a record

```csharp
using FON.Core;
using FON.Types;


using FonCollection item = Fon.DeserializeCollection("id=i:42,name=s:\"Ada\",active=b:1");
Console.WriteLine(item.Get<string>("name"));
item["active"] = false;
Console.WriteLine(Fon.SerializeToString(item));
```

Use `Fon.DeserializeFromFileAutoAsync` to load and edit a whole file or
`FonIndexedFile.Open` for selective reads. Both support typed LINQ queries
over `[FonRecord]` models. The source generator maps those models to FON records.

Use `FonLazyFile.Open(path)` to leave RAW fields on disk after an initial scan.
[Deferred fields](https://github.com/FastObjectNotation/FON.net/blob/master/guide/queries.md#deferred-fields)
can also be selected by name or size. Load them on demand and save edits
without loading the remaining values into memory.

## Documentation

- [Reading, writing and editing records](https://github.com/FastObjectNotation/FON.net/blob/master/guide/records.md)
- [Queries, typed LINQ and indexed reads](https://github.com/FastObjectNotation/FON.net/blob/master/guide/queries.md)
- [Format, API and build instructions](https://github.com/FastObjectNotation/FON.net/blob/master/guide/reference.md)
