using System.Diagnostics;
using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.Rendering;

namespace Microtay.Tests;

/// <summary>
/// What the draft PDF export (Skia) produces, measured with poppler's pdftotext and pdffonts (ADR-0008).
/// Known limitations are asserted too, so that a change in them is noticed and the ADR updated.
/// </summary>
public class PdfExportTests
{
    static string? Run(string tool, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(tool, args) { RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi);
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return output;
        }
        catch (System.ComponentModel.Win32Exception) { return null; } // poppler-utils not installed
    }

    static string Export(EditorSession s, string name)
    {
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "pdf");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        using (var f = File.Create(path))
        using (var pr = new PageRenderer(s.Document)) pr.ExportPdf(f, name);
        return path;
    }

    static TextFrame Box(EditorSession s, EmuRect r, string text, string font)
    {
        var tf = EditorActions.InsertTextBox(s, r);
        s.Execute(new ReplaceStoryTextCommand(tf.StoryId, text));
        TextEditor.End(s);
        s.Select(tf.Id);
        EditorActions.SetFont(s, font);
        return tf;
    }

    [Theory]
    [InlineData("Frank Ruehl CLM")]
    [InlineData("Miriam CLM")]
    [InlineData("Noto Sans Hebrew")]
    public void TrueTypeHebrewFontsAreEmbeddedAsCidFontsWithSearchableText(string font)
    {
        var (s, _, _) = Ed.Session();
        Box(s, Ed.Cm(2, 2, 16, 3), "שלום עולם, מחיר 12.50 ב-2026", font);
        var path = Export(s, $"truetype_{font.Replace(' ', '_')}.pdf");
        var fonts = Run("pdffonts", path);
        if (fonts is null) return;
        var line = fonts.Split('\n').FirstOrDefault(l => l.Contains(font.Replace(" ", "")));
        Assert.NotNull(line);
        Assert.Contains("CID TrueType", line);
        Assert.Contains("Identity-H", line);
        var text = Run("pdftotext", path, "-")!;
        Assert.Contains("שלום", text);
        Assert.Contains("עולם", text);
        Assert.Contains("12.50", text);
        Assert.Contains("2026", text);
    }

    [Fact]
    public void KnownLimitationCffFontsBecomeType3()
    {
        var (s, _, _) = Ed.Session();
        Box(s, Ed.Cm(2, 2, 16, 3), "שלום עולם", "David CLM");
        var path = Export(s, "cff_david.pdf");
        var fonts = Run("pdffonts", path);
        if (fonts is null) return;
        Assert.Contains(fonts.Split('\n'), l => l.Contains("DavidCLM") && l.Contains("Type 3"));
        Assert.Contains("שלום", Run("pdftotext", path, "-")!); // still searchable (ToUnicode present)
    }

    [Fact]
    public void BracketsInHebrewTextExtractCorrectly()
    {
        var (s, _, _) = Ed.Session();
        Box(s, Ed.Cm(2, 2, 16, 3), "מוצר (חדש)", "Frank Ruehl CLM");
        var text = Run("pdftotext", Export(s, "brackets.pdf"), "-");
        if (text is null) return;
        Assert.Contains("(חדש)", text);
    }

    [Fact]
    public void KnownLimitationBracketsAroundLatinInHebrewExtractReversed()
    {
        var (s, _, _) = Ed.Session();
        Box(s, Ed.Cm(2, 2, 16, 3), "תוכנה (Publisher) חדשה", "Frank Ruehl CLM");
        var text = Run("pdftotext", Export(s, "brackets_latin.pdf"), "-");
        if (text is null) return;
        // Observed with pdftotext: the brackets come out mirrored and misplaced (e.g. ") חדשה Publisher( תוכנה").
        // The PDF holds the text in visual order without /ActualText (Skia's PDF backend does not write it), so the
        // reader has to rebuild the logical order, and does not for neutral characters between scripts.
        Assert.Contains("Publisher", text);
        Assert.DoesNotContain("(Publisher)", text);
    }

    [Fact]
    public void PageNumberFieldsArePrintedPerPage()
    {
        var (s, _, _) = Ed.Session();
        EditorActions.InsertPage(s);
        for (int p = 0; p < 2; p++)
        {
            s.ActivePageIndex = p;
            var tf = Box(s, Ed.Cm(2, 2, 10, 2), "עמוד ", "Frank Ruehl CLM");
            TextEditor.Begin(s, tf);
            EditorActions.InsertField(s, StoryText.PageNumberField);
            TextEditor.End(s);
        }
        var path = Export(s, "page_numbers.pdf");
        var page2 = Run("pdftotext", "-f", "2", "-l", "2", path, "-");
        if (page2 is null) return;
        Assert.Contains("2", page2);
        Assert.Contains("עמוד", page2);
        Assert.DoesNotContain("1", Run("pdftotext", "-f", "2", "-l", "2", path, "-")!);
        Assert.Contains("1", Run("pdftotext", "-f", "1", "-l", "1", path, "-")!);
    }
}
