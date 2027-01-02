using FON.Core;
using FON.Native;
using FON.Types;

namespace FON.Test;


public sealed class LazyFileTests {
    [Fact]
    public async Task PreloadingAndUpdatingKeepUnchangedBytesAndOwnedSnapshots() {
        using FonLazyFile file = FonLazyFile.FromBytes("id=i:1,p=r:\"00000\",n=i:03\r\n"u8, fields: ["n"]);
        Assert.Equal(1, file.count);
        using FonCollection row = file.Get(0);
        Assert.Equal("id=i:1", Fon.SerializeToString(row));
        Assert.Equal(1, await file.PreloadAsync(maxBytes: 2, maxThreads: 2));
        using FonCollection value = await file.LoadAsync(0, "p");
        file.Unload(0, "p");
        using FonCollection patch = new() {
            { "id", 2 }
        };
        file.Update(0, patch);
        file.Verify();
        Assert.Equal("id=i:2,p=r:\"00000\",n=i:03\r\n", file.Serialize());
        file.Dispose();
        Assert.Equal("id=i:1", Fon.SerializeToString(row));
        Assert.Equal("p=r:\"00000\"", Fon.SerializeToString(value));
        Assert.Throws<ObjectDisposedException>(() => file.Get(0));
    }


    [Fact]
    public async Task BackgroundCallsRetainIndependentSnapshotsAndRespectQueuedCancellation() {
        using FonLazyFile file = FonLazyFile.FromBytes("score=i:123"u8, fields: ["score"]);
        Task<FonCollection>[] reads = Enumerable.Range(0, 16).Select(i => file.LoadAsync(0, "score")).ToArray();
        FonCollection[] snapshots = await Task.WhenAll(reads);
        file.Unload(0, "score");
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => file.PreloadAsync(cancellationToken: cancelled.Token));
        using FonCollection row = file.Get(0);
        Assert.Empty(Fon.SerializeToString(row));
        foreach (FonCollection snapshot in snapshots) {
            using (snapshot) {
                Assert.Equal("score=i:123", Fon.SerializeToString(snapshot));
            }
        }
    }


    [Fact]
    public void SavingToNewFileRefusesOverwriteAndPreservesDeferredValues() {
        string folder = Directory.CreateTempSubdirectory().FullName;
        string input = Path.Combine(folder, "source.fon");
        string output = Path.Combine(folder, "out.fon");
        try {
            File.WriteAllText(input, "id=i:1,title=s:\"abc\"\n");
            using FonLazyFile file = FonLazyFile.Open(input, types: "", aboveBytes: 2);
            using FonCollection row = file.Get(0);
            Assert.Equal("id=i:1", Fon.SerializeToString(row));
            file.SaveNew(output);
            FonNativeException error = Assert.Throws<FonNativeException>(() => file.SaveNew(output));
            Assert.Equal(FonResultCode.WriteFailed, error.Code);
            Assert.Equal(File.ReadAllBytes(input), File.ReadAllBytes(output));
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }
}
