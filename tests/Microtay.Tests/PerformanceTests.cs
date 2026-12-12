using System.Diagnostics;
using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.IO.Native;
using Microtay.Rendering;

namespace Microtay.Tests;

/// <summary>
/// Phase 7: a 100-page publication with linked Hebrew text, shapes and tables. The timings are written to
/// artifacts/perf/perf.txt. The limits are far above what this container measured (see perf.txt), to catch
/// big slowdowns without making the test flaky on slow CI machines.
/// </summary>
public class PerformanceTests
{
    const string Hebrew = "המוציא לאור של מיקרוטיי מעמד טקסט עברי מימין לשמאל, עם מספרים כמו 2026 ו-English words בתוך השורה. ";

    [Fact]
    public void HundredPagePublication()
    {
        var times = new List<(string What, TimeSpan Took, TimeSpan Limit)>();
        T Time<T>(string what, double limitSeconds, Func<T> f)
        {
            var sw = Stopwatch.StartNew();
            var r = f();
            times.Add((what, sw.Elapsed, TimeSpan.FromSeconds(limitSeconds)));
            return r;
        }

        var s = new EditorSession(new Publication { PageSetup = PageSetup.A4Portrait }, DocumentOrigin.New);
        var frames = Time("build 100 pages (200 linked boxes, 300 shapes, 100 tables)", 20, () =>
        {
            var list = new List<TextFrame>();
            for (int p = 0; p < 100; p++)
            {
                if (p > 0) EditorActions.InsertPage(s);
                s.ActivePageIndex = p;
                list.Add(EditorActions.InsertTextBox(s, Ed.Cm(11, 2, 8, 18)));
                list.Add(EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 8, 18)));
                EditorActions.InsertShape(s, Ed.Cm(2, 21, 3, 3), "rect");
                EditorActions.InsertShape(s, Ed.Cm(6, 21, 3, 3), "ellipse");
                EditorActions.InsertShape(s, Ed.Cm(10, 21, 3, 3), "star5");
                TableActions.Insert(s, 4, 3);
                s.Select([]);
            }
            for (int i = 1; i < list.Count; i++) s.Execute(new LinkTextFramesCommand(list[i - 1].Id, list[i].Id));
            var story = list[0].StoryId;
            var fmt = EditorActions.DefaultCharacterFormat(s.Document);
            s.Execute(new StoryEditCommand(story, "text", st =>
            {
                var pos = StoryText.Start;
                for (int k = 0; k < 1500; k++) pos = StoryText.Insert(st, pos, Hebrew + Hebrew + "\n", fmt);
            }));
            return list;
        });
        Assert.Equal(100, s.Document.Pages.Count);

        using var r = new PageRenderer(s.Document);
        Time("render 100 thumbnails (200 px), first time", 60, () => { foreach (var p in s.Document.Pages) using (r.RenderPage(p, 200)) { } return 0; });
        Time("render 100 thumbnails again (layout cached)", 30, () => { foreach (var p in s.Document.Pages) using (r.RenderPage(p, 200)) { } return 0; });
        Time("render page 50 at 1600 px", 10, () => { using (r.RenderPage(s.Document.Pages[49], 1600)) { } return 0; });
        var last = r.StoryLayout(frames[0].StoryId);
        Assert.True(last.Count(x => x.Text.Lines > 0) > 100, "the text should flow through most of the 200 linked boxes");

        // Typing one letter at the start reflows the whole chain; the last page is drawn again.
        var story = s.Document.Stories[frames[0].StoryId];
        Time("type a letter at the start, redraw page 100", 15, () =>
        {
            s.Execute(new StoryEditCommand(story.Id, "type", st => StoryText.Insert(st, StoryText.Start, "א", EditorActions.DefaultCharacterFormat(s.Document))));
            r.Sync(s.History.Version);
            using (r.RenderPage(s.Document.Pages[99], 800)) { }
            return 0;
        });
        Time("undo it", 10, () => { s.History.Undo(); return 0; });

        var dir = Directory.CreateTempSubdirectory("microtay-perf-");
        try
        {
            var path = Path.Combine(dir.FullName, "big.mtp");
            Time("save .mtp", 15, () => { MtpPackage.Save(s.Document, path); return 0; });
            var loaded = Time("open .mtp", 15, () => MtpPackage.Load(path));
            Assert.Equal(100, loaded.Pages.Count);
            Assert.Equal(story.PlainText, loaded.Stories[story.Id].PlainText);
            var pdf = Path.Combine(dir.FullName, "big.pdf");
            Time("export PDF (100 pages)", 90, () => { using var f = File.Create(pdf); r.ExportPdf(f, "big"); return 0; });
            Assert.True(new FileInfo(pdf).Length > 100_000);
            times.Add(($"file sizes: .mtp {new FileInfo(path).Length / 1024} KB, PDF {new FileInfo(pdf).Length / 1024} KB", TimeSpan.Zero, TimeSpan.MaxValue));
        }
        finally { dir.Delete(true); }

        var outDir = Path.Combine(TestPaths.RepoRoot, "artifacts", "perf");
        Directory.CreateDirectory(outDir);
        File.WriteAllLines(Path.Combine(outDir, "perf.txt"),
            times.Select(t => t.Limit == TimeSpan.MaxValue ? t.What : $"{t.Took.TotalSeconds,8:0.000} s  (limit {t.Limit.TotalSeconds:0} s)  {t.What}"));
        foreach (var t in times) Assert.True(t.Took <= t.Limit, $"{t.What}: {t.Took.TotalSeconds:0.0} s, limit {t.Limit.TotalSeconds} s");
    }

    [Fact]
    public void LayoutCachesNeverShowStaleText()
    {
        // The paragraph and shaping caches must notice a run's text or format changed in place, and a new font scheme.
        var s = new EditorSession(new Publication { PageSetup = PageSetup.A4Portrait }, DocumentOrigin.New);
        var box = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 10, 5));
        var fmt = EditorActions.DefaultCharacterFormat(s.Document);
        s.Execute(new StoryEditCommand(box.StoryId, "t", st => StoryText.Insert(st, StoryText.Start, "שלום", fmt)));
        var story = s.Document.Stories[box.StoryId];
        float Width()
        {
            using var r = new PageRenderer(s.Document);
            var lay = r.StoryLayout(box.StoryId).Single().Text;
            return lay.Runs.Sum(x => x.Width);
        }
        float w1 = Width();
        Assert.Equal(w1, Width());
        story.Paragraphs[0].Runs[0].Text = "שלום עולם";
        float w2 = Width();
        Assert.True(w2 > w1 * 1.5f);
        story.Paragraphs[0].Runs[0].Format = fmt with { ComplexScriptSizePoints = 24, SizePoints = 24 };
        Assert.True(Width() > w2 * 1.5f);
    }
}
