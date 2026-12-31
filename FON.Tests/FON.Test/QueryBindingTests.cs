using FON.Core;
using FON.Native;
using FON.Types;

namespace FON.Test;


public sealed class QueryBindingTests {
    [Fact]
    public void SelectPreservesOrderedIdsAndOwnsProjectedValues() {
        using FonDump dump = new();
        using FonCollection meta = new() {
            { "label", "low" }
        };
        dump.Add(7, new FonCollection {
            { "canvasId", 37 },
            { "x", 10 },
            { "meta", meta }
        });
        dump.Add(42, new FonCollection {
            { "canvasId", 9 },
            { "x", 50 }
        });
        dump.Add(80, new FonCollection {
            { "canvasId", 38 },
            { "x", 30 }
        });
        dump.Add(ulong.MaxValue, new FonCollection {
            { "canvasId", 37 },
            { "x", 20 }
        });
        const string Sql = "SELECT x, meta.label WHERE canvasId IN (37, 38) AND x BETWEEN 10 AND 20 "
            + "ORDER BY x DESC LIMIT 2";
        using FonSelect query = FonSelect.Parse(Sql);

        Assert.Equal(new ulong[] { ulong.MaxValue, 7 }, dump.SelectIds(Sql));
        Assert.Equal(new ulong[] { ulong.MaxValue, 7 }, dump.SelectIds(query, maxThreads: 1));
        IReadOnlyList<(ulong id, FonCollection record)> rows = dump.Select(query);
        using FonCollection first = rows[0].record;
        using FonCollection second = rows[1].record;
        dump.Dispose();

        Assert.Equal(new ulong[] { ulong.MaxValue, 7 }, rows.Select(row => row.id));
        Assert.Equal(new[] { "x" }, first.Keys);
        Assert.Equal(20, first.Get<int>("x"));
        Assert.Equal(new[] { "x", "meta.label" }, second.Keys);
        Assert.Equal("low", second.Get<string>("meta.label"));
        using FonCollection standalone = new() {
            { "canvasId", 37 },
            { "x", 10 }
        };
        Assert.True(query.Matches(standalone));
        Assert.False(query.Matches(second));
    }


    [Fact]
    public void QueriesResolveViewsAndSqlEditsAreAtomic() {
        using FonDump dump = Fon.Deserialize("x=i:10,y=e:20,meta=o:{ok=b:1}\nx=i:11,y=e:254\nx=i:50\n");
        using FonSelect query = FonSelect.Parse("SELECT * WHERE ok = true LIMIT 0");
        FonCollection record = dump[0];
        FonCollection nested = record.Get<FonCollection>("meta");
        FonCollection unaffected = dump[2];
        string before = Fon.SerializeToString(dump);

        Assert.True(query.Matches(nested));
        Assert.Throws<ArgumentException>(() => dump.Execute("UPDATE SET x=x+1, y=y+2 WHERE x BETWEEN 10 AND 11"));
        Assert.Equal(before, Fon.SerializeToString(dump));
        Assert.True(query.Matches(nested));
        Assert.Equal(2L, dump.Execute("UPDATE SET x=x+1, y=y-2 WHERE x BETWEEN 10 AND 11"));
        Assert.Equal(11, record.Get<int>("x"));
        Assert.Equal((byte)18, record.Get<byte>("y"));
        Assert.Throws<FonStaleViewException>(() => query.Matches(nested));
        Assert.Equal(2L, dump.Execute("DELETE WHERE x IN (11, 12)"));
        Assert.Throws<FonStaleViewException>(() => record.Get<int>("x"));
        Assert.Equal(50, unaffected.Get<int>("x"));
        Assert.Equal(0L, dump.Execute("DELETE WHERE x = 0"));
    }


    [Fact]
    public void EmptyMalformedAndDisposedQueriesReportTheirState() {
        using FonDump dump = new();
        using FonCollection record = new();
        using FonSelect query = FonSelect.Parse("SELECT *");

        Assert.Empty(dump.Select("SELECT *"));
        Assert.Empty(dump.SelectIds(query));
        Assert.True(query.Matches(record));
        Assert.Throws<ArgumentException>(() => FonSelect.Parse("SELECT * WHERE x IN ()"));
        Assert.Throws<ArgumentException>(() => dump.Execute("DELETE"));
        record.Dispose();
        Assert.Throws<ObjectDisposedException>(() => query.Matches(record));
        query.Dispose();
        Assert.Throws<ObjectDisposedException>(() => dump.Select(query));
        dump.Dispose();
        Assert.Throws<ObjectDisposedException>(() => dump.SelectIds("SELECT *"));
    }
}
