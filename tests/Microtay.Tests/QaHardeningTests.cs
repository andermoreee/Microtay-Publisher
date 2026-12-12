using System.Diagnostics;
using Microtay.Document;
using Microtay.IO.Pub;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

/// <summary>
/// Phase 7: the .pub reader in a separate process, and mutation fuzzing of the reader and the WMF player.
/// Iterations: MICROTAY_FUZZ_ITERATIONS (default small, so the suite stays fast). Inputs that make the
/// native reader fail are kept in artifacts/fuzz for reproduction.
/// </summary>
public class QaHardeningTests
{
    static int Iterations(int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable("MICROTAY_FUZZ_ITERATIONS"), out var n) && n > 0 ? n : fallback;

    static PubWorkerCommand Worker(TimeSpan? timeout = null, params string[] extra)
    {
        var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } h ? h : "dotnet";
        var dll = Path.Combine(AppContext.BaseDirectory, "Microtay.PubWorkerHost.dll");
        Assert.True(File.Exists(dll), "worker host not built");
        return new PubWorkerCommand(host, [dll, .. extra], timeout ?? TimeSpan.FromSeconds(30));
    }

    static byte[] Corpus(string name) => File.ReadAllBytes(Path.Combine(TestPaths.Corpus("public"), name));

    [Fact]
    public void WorkerProcessGivesTheSameEventsAsInProcess()
    {
        var bytes = Corpus("SampleNewsletter.pub");
        var inProc = PubBridge.ToJson(bytes, out var s1);
        var viaWorker = Worker().ToJson(bytes, out var s2);
        Assert.Equal(s1, s2);
        Assert.Equal(inProc, viaWorker);

        // Not a .pub at all: the status comes back without JSON.
        var none = Worker().ToJson("not a publication"u8.ToArray(), out var s3);
        Assert.Null(none);
        Assert.NotEqual(PubBridgeStatus.Ok, s3);
    }

    [Fact]
    public void ACrashingOrHangingReaderIsReportedAndTheCallerGoesOn()
    {
        var bytes = Corpus("Sample.pub");
        var crash = Assert.Throws<InvalidDataException>(() => Worker(null, "--crash").ToJson(bytes, out _));
        Assert.Contains("הקובץ לא שונה", crash.Message);

        var sw = Stopwatch.StartNew();
        var hang = Assert.Throws<InvalidDataException>(() => Worker(TimeSpan.FromSeconds(2), "--hang").ToJson(bytes, out _));
        Assert.Contains("נעצרה", hang.Message);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void ImporterUsesTheWorkerWhenSet()
    {
        var bytes = Corpus("SampleNewsletter.pub");
        var (direct, _) = PubImporter.Import(bytes);
        var old = PubImporter.Worker;
        try
        {
            PubImporter.Worker = Worker();
            var (isolated, report) = PubImporter.Import(bytes);
            Assert.Equal(direct.Pages.Count, isolated.Pages.Count);
            Assert.Equal(direct.Stories.Count, isolated.Stories.Count);
            Assert.Empty(report.NotImported);
            PubImporter.Worker = Worker(null, "--crash");
            Assert.Throws<InvalidDataException>(() => PubImporter.Import(bytes));
        }
        finally { PubImporter.Worker = old; }
    }

    [Fact]
    public void MalformedCorpusFilesAreRejectedOrImportedNeverFatal()
    {
        // Files from public exploit reports against Publisher (tests/corpus/malformed).
        foreach (var f in Directory.GetFiles(TestPaths.Corpus("malformed"), "*.pub").Order())
            Outcome(Worker(), File.ReadAllBytes(f), Path.GetFileName(f));
    }

    /// <summary>Imports through the worker and renders every page. Only <see cref="InvalidDataException"/> may come out.</summary>
    static string Outcome(PubWorkerCommand worker, byte[] bytes, string label)
    {
        string? json;
        PubBridgeStatus status;
        try { json = worker.ToJson(bytes, out status); }
        catch (InvalidDataException) { return "reader failed"; }
        if (json is null) return "rejected";
        Publication doc;
        try { (doc, _) = PubImporter.FromEvents(json, bytes); }
        catch (Exception e) { throw new Xunit.Sdk.XunitException($"{label}: importer threw {e.GetType().Name}: {e.Message}"); }
        try
        {
            using var r = new PageRenderer(doc);
            foreach (var page in doc.Pages.Take(4))
                using (r.RenderPage(page, 200)) { }
        }
        catch (Exception e) { throw new Xunit.Sdk.XunitException($"{label}: renderer threw {e.GetType().Name}: {e.Message}"); }
        return status == PubBridgeStatus.Ok ? "imported" : "partly imported";
    }

    [Fact]
    public void MutatedPublicationsNeverStopTheEditor()
    {
        var outDir = Path.Combine(TestPaths.RepoRoot, "artifacts", "fuzz");
        Directory.CreateDirectory(outDir);
        var worker = Worker(TimeSpan.FromSeconds(30));
        var seeds = new[] { "Sample.pub", "SampleNewsletter.pub", "Sample98.pub", "51318.pub", "LinkAt10.pub" };
        var counts = new Dictionary<string, int>();
        int n = Iterations(12);
        for (int i = 0; i < n; i++)
        {
            var seedName = seeds[i % seeds.Length];
            var rng = new Random(1000 + i);
            var bytes = Mutate(Corpus(seedName), rng);
            var label = $"{Path.GetFileNameWithoutExtension(seedName)}-mut{i}";
            var o = Outcome(worker, bytes, label);
            counts[o] = counts.GetValueOrDefault(o) + 1;
            if (o == "reader failed") File.WriteAllBytes(Path.Combine(outDir, label + ".pub"), bytes);
        }
        File.WriteAllLines(Path.Combine(outDir, "summary.txt"), counts.OrderBy(k => k.Key).Select(k => $"{k.Key}: {k.Value}").Prepend($"iterations: {n}"));
        Assert.Equal(n, counts.Values.Sum());
    }

    /// <summary>Byte flips, overwritten runs, inserted/removed bytes, truncation: the usual mutation-fuzzing moves.</summary>
    static byte[] Mutate(byte[] src, Random rng)
    {
        var b = new List<byte>(src);
        int moves = 1 + rng.Next(8);
        for (int m = 0; m < moves && b.Count > 16; m++)
        {
            int at = rng.Next(b.Count);
            switch (rng.Next(6))
            {
                case 0: b[at] ^= (byte)(1 << rng.Next(8)); break;
                case 1: for (int k = 0; k < 16 && at + k < b.Count; k++) b[at + k] = (byte)rng.Next(256); break;
                case 2: b[at] = rng.Next(2) == 0 ? (byte)0xFF : (byte)0; if (at + 3 < b.Count) { b[at + 1] = b[at + 2] = b[at + 3] = b[at]; } break;
                case 3: b.InsertRange(at, Enumerable.Range(0, 1 + rng.Next(32)).Select(_ => (byte)rng.Next(256))); break;
                case 4: b.RemoveRange(at, Math.Min(b.Count - at, 1 + rng.Next(32))); break;
                case 5: if (rng.Next(4) == 0) b.RemoveRange(at, b.Count - at); break;
            }
        }
        return b.ToArray();
    }

    [Fact]
    public void MutatedWmfPicturesNeverThrowOrHang()
    {
        var wmfs = new List<byte[]>();
        foreach (var name in new[] { "SampleNewsletter.pub", "SampleBrochure.pub" })
        {
            var (doc, _) = PubImporter.Import(Corpus(name));
            wmfs.AddRange(doc.Assets.Values.Where(v => Wmf.IsWmf(v)));
        }
        Assert.NotEmpty(wmfs);
        int n = Iterations(25) * 10, drawn = 0;
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < n; i++)
        {
            var rng = new Random(5000 + i);
            var bytes = Mutate(wmfs[i % wmfs.Count], rng);
            var one = Stopwatch.StartNew();
            using var img = Wmf.ToImage(bytes, 300); // must return null or a picture, never throw
            if (img is not null) drawn++;
            Assert.True(one.Elapsed < TimeSpan.FromSeconds(5), $"WMF mutation {i} took {one.Elapsed}");
        }
        Assert.True(drawn > 0);
    }

    [Fact]
    public void TruncatedPublicationsAreRejectedOrPartlyImported()
    {
        var worker = Worker();
        var bytes = Corpus("SampleNewsletter.pub");
        foreach (var frac in new[] { 0.0, 0.01, 0.1, 0.33, 0.5, 0.9, 0.999 })
            Outcome(worker, bytes[..(int)(bytes.Length * frac)], $"truncated {frac}");
    }

    [Fact]
    public void RegressionEmptyPictureFoundByFuzzing()
    {
        // Mutation 341 of SampleNewsletter.pub gave a picture with no bytes; the renderer threw. It must draw a marked frame.
        Outcome(Worker(), Mutate(Corpus("SampleNewsletter.pub"), new Random(1000 + 341)), "mut341"); // throws if the renderer fails
        var doc = new Publication();
        doc.AddPage();
        doc.Assets["empty"] = [];
        doc.Assets["junk"] = [1, 2, 3, 4, 5];
        doc.Pages[0].Shapes.Add(new PictureFrame(doc.Ids.Next(), new EmuRect(Emu.FromCentimeters(1), Emu.FromCentimeters(1), Emu.FromCentimeters(5), Emu.FromCentimeters(5)), "empty"));
        doc.Pages[0].Shapes.Add(new PictureFrame(doc.Ids.Next(), new EmuRect(Emu.FromCentimeters(7), Emu.FromCentimeters(1), Emu.FromCentimeters(5), Emu.FromCentimeters(5)), "junk"));
        using var r = new PageRenderer(doc);
        using var bmp = r.RenderPage(doc.Pages[0], 300);
        Assert.NotNull(bmp);
    }
}
