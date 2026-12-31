using FON.Native;
using FON.Types;

namespace FON.Test;


public sealed class IndexedFileBindingTests {
    [Fact]
    public void OpensBytesWithOffsetsAndOptionalFieldIndexes() {
        ReadOnlySpan<byte> source = "canvasId=i:1,x=i:10\r\ncanvasId=i:37,x=i:100\rcanvasId=i:37,x=i:200\n"u8;
        byte[] input = source.ToArray();
        using FonIndexedFile indexed = FonIndexedFile.FromBytes(input, ["canvasId"]);
        input.AsSpan().Clear();

        Assert.Equal(3L, indexed.count);
        Assert.Equal((21UL, 43UL), indexed.GetRange(1));
        Assert.Null(indexed.GetRange(3));
        Assert.Null(indexed.Get(ulong.MaxValue));
        Assert.Equal(new ulong[] { 1, 2 }, indexed.Lookup("canvasId", 37UL));
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<ulong>>(indexed.Lookup("canvasId", 999)));
        Assert.Null(indexed.Lookup("x", 100));
        using FonCollection record = Assert.IsType<FonCollection>(indexed.Get(1));
        Assert.Equal(100, record.Get<int>("x"));
        using FonSelect query = FonSelect.Parse(
            "SELECT x WHERE canvasId IN (37) AND x BETWEEN 100 AND 200 ORDER BY x DESC LIMIT 1"
        );
        (ulong id, FonCollection projected) = Assert.Single(indexed.Select(query));
        using FonCollection row = projected;
        Assert.Equal(2UL, id);
        Assert.Equal(new[] { "x" }, row.Keys);
        Assert.Equal(200, row.Get<int>("x"));
        Assert.True(query.Matches(record));

        indexed.CreateIndex("x");
        Assert.Equal(new ulong[] { 1 }, indexed.Lookup("x", 100));
        indexed.Detach();
        Assert.Equal(3L, indexed.count);
        Assert.Equal((21UL, 43UL), indexed.GetRange(1));
        Assert.Equal(new ulong[] { 1 }, indexed.Lookup("x", 100));
        Assert.Throws<ArgumentException>(() => indexed.Get(0));
        Assert.Throws<ArgumentException>(() => indexed.Rebind("x=i:1"u8));
        indexed.Rebind(source);

        (ulong reboundId, FonCollection rebound) = Assert.Single(indexed.Select("SELECT * WHERE x = 100"));
        using FonCollection reboundRecord = rebound;
        indexed.Dispose();
        Assert.Equal(1UL, reboundId);
        Assert.Equal(100, reboundRecord.Get<int>("x"));
        Assert.Equal(100, record.Get<int>("x"));
        Assert.Throws<ObjectDisposedException>(() => indexed.Get(0));
    }


    [Fact]
    public void DetachReleasesFileAndRebindReusesIndexesWithoutWriting() {
        DirectoryInfo directory = Directory.CreateTempSubdirectory();
        string path = Path.Combine(directory.FullName, "drawing.fon");
        string movedPath = Path.Combine(directory.FullName, "moved.fon");
        byte[] source = "layer=s:\"ink\",visible=b:1\nlayer=s:\"guide\",visible=b:0\n"u8.ToArray();
        try {
            File.WriteAllBytes(path, source);
            using FonIndexedFile indexed = FonIndexedFile.Open(path);
            indexed.Execute("CREATE INDEX ON layer");
            indexed.Detach();
            File.Move(path, movedPath);
            Assert.Equal(new ulong[] { 0 }, indexed.Lookup("layer", "ink"));
            indexed.Rebind(movedPath);
            indexed.CreateIndex("visible");
            Assert.Equal(new ulong[] { 1 }, indexed.Lookup("visible", false));
            (ulong id, FonCollection projected) = Assert.Single(indexed.Select("SELECT visible WHERE layer = 'ink'"));
            using FonCollection record = projected;
            Assert.Equal(0UL, id);
            Assert.True(record.Get<bool>("visible"));
            Assert.Equal(source, File.ReadAllBytes(movedPath));
            Assert.Equal(movedPath, Assert.Single(Directory.GetFileSystemEntries(directory.FullName)));
        } finally {
            directory.Delete(recursive: true);
        }
    }


    [Fact]
    public void RejectsMalformedArgumentsAndDefersInvalidRowsUntilRead() {
        Assert.Throws<ArgumentException>(() => FonIndexedFile.FromBytes(""u8, [""]));
        Assert.Throws<ArgumentException>(() => FonIndexedFile.FromBytes(""u8, ["x\ny"]));
        Assert.Throws<ArgumentException>(() => FonIndexedFile.FromBytes(""u8, ["x\ry"]));
        using FonIndexedFile indexed = FonIndexedFile.FromBytes("x=i:1\nbad\n"u8);
        Assert.Equal(2L, indexed.count);
        using FonCollection first = Assert.IsType<FonCollection>(indexed.Get(0));
        Assert.Equal(1, first.Get<int>("x"));
        Assert.Throws<FonNativeException>(() => indexed.Get(1));
        Assert.Throws<ArgumentException>(() => indexed.Select("SELECT * WHERE x IN ()"));
        Assert.Throws<ArgumentException>(() => indexed.Lookup("x", first));
        Assert.Throws<ArgumentException>(() => indexed.Rebind("x=i:1\nbad\n"u8));
        using FonIndexedFile empty = FonIndexedFile.FromBytes(""u8);
        Assert.Equal(0L, empty.count);
        Assert.Empty(empty.Select("SELECT *"));
    }
}
