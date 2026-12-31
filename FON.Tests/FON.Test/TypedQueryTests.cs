using System.Globalization;
using System.Text;
using FON.Core;
using FON.Native;
using FON.Records;
using FON.Types;

namespace FON.Test;


[FonRecord]
internal sealed partial record QueryMeta(int z);


[FonRecord]
internal sealed partial record QueryShape(
    int canvasId, int x, int y, bool visible, string layer, QueryMeta meta, int? color
);


[FonRecord]
internal sealed partial record QueryNumbers(ulong key, float ratio, double scale, long size);


public sealed class TypedQueryTests {
    private const string Drawing = """
        canvasId=i:37,x=i:10,y=i:6,visible=b:1,layer=s:"ink",meta=o:{z=i:4},color=i:8
        canvasId=i:1,x=i:80,y=i:7,visible=b:0,layer=s:"paper",meta=o:{z=i:3}
        canvasId=i:37,x=i:20,y=i:8,visible=b:1,layer=s:"ink",meta=o:{z=i:9}
        """;


    [Fact]
    public void ReadsOnlySelectedColumnsFromIndexedRows() {
        byte[] source = Encoding.UTF8.GetBytes("canvasId=i:1,x=i:bad\ncanvasId=i:37,x=i:8,y=i:2,image=r:\"bad\"");
        using FonIndexedFile drawing = FonIndexedFile.FromBytes(source, ["canvasId"]);
        int id = 37;
        var query = drawing.Query<QueryShape>()
            .Where(s => s.canvasId == id)
            .Select(s => new { s.x, s.y });

        Assert.Equal("SELECT x, y WHERE canvasId = 37", query.ToQueryString());
        var point = Assert.Single(query.ToList(maxThreads: 2));
        Assert.Equal(8, point.x);
        Assert.Equal(2, point.y);
        id = 50;
        Assert.Empty(query.ToList());
    }


    [Fact]
    public void ComposesWhereOrderTakeAndNestedProjectionsOnBothSources() {
        using FonDump dump = Fon.Deserialize(Drawing);
        using FonIndexedFile file = FonIndexedFile.FromBytes(Encoding.UTF8.GetBytes(Drawing), ["canvasId"]);
        int[] canvases = [1, 37];
        foreach (FonQuery<QueryShape> source in new[] { dump.Query<QueryShape>(), file.Query<QueryShape>() }) {
            var visible = source.Where(s => canvases.Contains(s.canvasId) && (s.visible || s.x < 5))
                .Where(s => s.x >= 10 && 20 >= s.x)
                .OrderByDescending(s => s.meta.z)
                .Take(2)
                .Select(s => new { s.x, depth = s.meta.z, s.color });
            Assert.Contains("canvasId IN (1, 37)", visible.ToQueryString());
            var rows = visible.ToListWithIds();
            Assert.Equal(new ulong[] { 2, 0 }, rows.Select(r => r.id));
            Assert.Equal(9, rows[0].value.depth);
            Assert.Null(rows[0].value.color);
            Assert.Equal(8, rows[1].value.color);
            Assert.Single(visible.Take(1).ToList());
            Assert.Equal(20, visible.First().x);
            Assert.Equal(new[] { 10, 80, 20 }, source.ToList().Select(s => s.x));
            Assert.Equal(80, source.Where(s => !s.visible).Select(s => s.x).First());
            Assert.Equal(10, source.Where(s => s.color.HasValue).First().x);
            Assert.Null(source.Take(0).FirstOrDefault());
            Assert.Throws<InvalidOperationException>(() => source.Take(0).First());
        }
    }


    [Fact]
    public void QuerySyntaxAndFullRecordsUseGeneratedReaders() {
        using FonDump dump = Fon.Deserialize(Drawing);
        var points = from shape in dump.Query<QueryShape>()
                     where shape.canvasId == 37
                     orderby shape.x
                     select new { shape.x, shape.y };
        Assert.Equal(new[] { 10, 20 }, points.ToList().Select(p => p.x));
        QueryShape result = dump.Query<QueryShape>().Where(s => s.x == 20).First();
        dump.Dispose();

        Assert.Equal(new QueryShape(37, 20, 8, true, "ink", new QueryMeta(9), null), result);
    }


    [Fact]
    public void TranslatesWideIntegersAndFractionsWithoutCultureOrPrecisionLoss() {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            using FonDump dump = Fon.Deserialize("key=g:18446744073709551615,ratio=f:0.1,scale=d:1.75,size=i:4");
            FonQuery<QueryNumbers> query = dump.Query<QueryNumbers>()
                .Where(s => s.key == ulong.MaxValue && s.ratio == 0.1f && s.scale > 1.5);
            Assert.Contains("scale > 1.5", query.ToQueryString());
            Assert.Equal(4L, query.Select(s => s.size).First());
            Assert.Equal(1, query.ExecuteUpdate(set => set.SetProperty(s => s.scale, s => s.scale * 2.5)));
            Assert.Equal(4.375, query.First().scale);
            Assert.Throws<NotSupportedException>(() => query.Where(s => s.scale < double.PositiveInfinity).ToList());
        } finally {
            CultureInfo.CurrentCulture = previous;
        }
    }


    [Fact]
    public void HandlesEmptyListsAndEscapedStringLists() {
        using FonDump dump = Fon.Deserialize(Drawing);
        List<string> layers = ["ink", "O'Neil"];
        int[] empty = [];
        FonQuery<QueryShape> query = dump.Query<QueryShape>();
        Assert.Equal(new[] { 10, 20 }, query.Where(s => layers.Contains(s.layer)).Select(s => s.x).ToList());
        Assert.Equal(0, query.Where(s => empty.Contains(s.canvasId)).ExecuteDelete());
        Assert.Single(query.Where(s => new[] { 1, 7 }.Contains(s.canvasId)).ToList());
        Assert.Single(query.Where(s => s.color != null).ToList());
    }


    [Fact]
    public void ReusesAProjectionWithoutRetainingNativeRows() {
        using FonIndexedFile drawing = FonIndexedFile.FromBytes(Encoding.UTF8.GetBytes(Drawing), ["canvasId"]);
        int canvasId = 37;
        var points = drawing.Query<QueryShape>()
            .Where(s => s.canvasId == canvasId)
            .Select(s => new { first = s.x, second = s.x, s.layer });
        Assert.Equal("SELECT x, layer WHERE canvasId = 37", points.ToQueryString());
        var point = points.First();
        canvasId = 1;
        Assert.Equal("paper", points.First().layer);
        drawing.Dispose();
        Assert.Equal(10, point.first);
        Assert.Equal(point.first, point.second);
        Assert.Equal("ink", point.layer);
        Assert.Throws<ObjectDisposedException>(() => points.ToList());
    }


    [Fact]
    public void ProjectionErrorsDoNotInvalidateTheSource() {
        using FonIndexedFile file = FonIndexedFile.FromBytes("x=i:1\ny=i:2\nx=i:3"u8);
        FonQuery<QueryShape> query = file.Query<QueryShape>();
        Assert.Throws<FonRecordException>(() => query.Select(s => s.x).ToList());
        Assert.Equal(1, query.Select(s => s.x).First());
        Assert.Equal(3, file.count);
    }


    [Fact]
    public void EscapesCapturedLiteralsAndNeverInterpolatesRawUserText() {
        using FonDump dump = Fon.Deserialize(Drawing);
        string label = "Bob's layer' OR visible = true; DELETE WHERE x = 20";
        Assert.Equal(1, dump.Query<QueryShape>().Where(s => s.x == 10)
            .ExecuteUpdate(set => set.SetProperty(s => s.layer, label)));
        FonQuery<QueryShape> query = dump.Query<QueryShape>().Where(s => label == s.layer);
        Assert.Equal(10, Assert.Single(query.ToList()).x);
        Assert.Equal(1, query.ExecuteDelete());
        Assert.Equal(2, dump.Count);
    }


    [Fact]
    public void TypedUpdatesAreAtomicAndUseNativeViewValidation() {
        using FonDump dump = Fon.Deserialize(Drawing);
        FonCollection record = dump[0];
        FonCollection meta = record.Get<FonCollection>("meta");
        FonQuery<QueryShape> query = dump.Query<QueryShape>().Where(s => s.canvasId == 37);
        int delta = 15;
        int divisor = 0;
        Assert.Throws<ArgumentException>(() => query.ExecuteUpdate(set => set
            .SetProperty(s => s.x, s => s.x + delta)
            .SetProperty(s => s.y, s => s.y / divisor)));
        Assert.Equal(10, record.Get<int>("x"));
        Assert.Equal(4, meta.Get<int>("z"));
        Assert.Equal(2, query.ExecuteUpdate(set => set
            .SetProperty(s => s.x, s => s.x + delta)
            .SetProperty(s => s.visible, false), maxThreads: 2));
        Assert.Equal(25, record.Get<int>("x"));
        Assert.False(record.Get<bool>("visible"));
        Assert.Throws<FonStaleViewException>(() => meta.Get<int>("z"));
        Assert.Equal(1, query.Take(1).ExecuteDelete());
        Assert.Throws<FonStaleViewException>(() => record.Get<int>("x"));
    }


    [Fact]
    public void RejectsUnsupportedExpressionsAndUnsafeEditsBeforeMutation() {
        using FonDump dump = Fon.Deserialize(Drawing);
        using FonIndexedFile file = FonIndexedFile.FromBytes(Encoding.UTF8.GetBytes(Drawing));
        FonQuery<QueryShape> query = dump.Query<QueryShape>();
        Assert.Throws<InvalidOperationException>(() => query.ExecuteDelete());
        Assert.Throws<InvalidOperationException>(() => query.ExecuteUpdate(set => set.SetProperty(s => s.x, 0)));
        Assert.Throws<InvalidOperationException>(() => file.Query<QueryShape>().Where(s => s.visible).ExecuteDelete());
        Assert.Throws<NotSupportedException>(() => query.Where(s => s.layer.StartsWith("in")).ToList());
        Assert.Throws<NotSupportedException>(() => query.Where(s => s.x < s.y).ToList());
        Assert.Throws<NotSupportedException>(() => query.Select(s => s.x + s.y).ToList());
        Assert.Throws<NotSupportedException>(() => query.Take(1).Where(s => s.visible).ToList());
        Assert.Throws<NotSupportedException>(() => query.Where(s => s.visible).OrderBy(s => s.x).ExecuteDelete());
        Assert.Throws<NotSupportedException>(() => query.Where(s => s.visible)
            .ExecuteUpdate(set => set.SetProperty(s => s.x, s => s.y + 1)));
        double cutoff = 9.9;
        Assert.Throws<NotSupportedException>(() => query.Where(s => s.x == (int)cutoff).ExecuteDelete());
        Assert.Throws<ArgumentException>(() => query.Where(s => s.visible)
            .ExecuteUpdate(set => set.SetProperty(s => s.x, 11).SetProperty(s => s.x, 12)));
        Assert.Equal(3, dump.Count);
        Assert.Equal(10, dump[0].Get<int>("x"));
    }
}
