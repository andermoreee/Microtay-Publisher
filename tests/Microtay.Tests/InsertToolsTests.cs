using System.Text;
using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;
using Microtay.IO.Native;
using Microtay.Rendering;
using SkiaSharp;

namespace Microtay.Tests;

public class FindReplaceTests
{
    static readonly CommandRegistry Reg = StandardCommands.Create();

    static (EditorApp A, FakeHost H) App() { var h = new FakeHost(); return (new EditorApp(h), h); }

    static TextFrame Box(EditorSession s, string text, double y = 2)
    {
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, y, 12, 3));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, text));
        return f;
    }

    static string Text(EditorSession s, ObjectId story) => s.Document.Stories[story].PlainText;

    [Fact]
    public void MatchingIgnoresNiqqudCaseAndHonoursWholeWords()
    {
        var o = new FindOptions("שלום");
        Assert.Equal([(0, 7)], FindReplace.MatchesIn("שָׁלוֹם עולם", o)); // the points of the last letter belong to the match
        Assert.Empty(FindReplace.MatchesIn("שָׁלוֹם", o with { IgnoreNiqqud = false }));
        Assert.Equal([(4, 8)], FindReplace.MatchesIn("abc Word", new FindOptions("word")));
        Assert.Empty(FindReplace.MatchesIn("abc Word", new FindOptions("word") { MatchCase = true }));
        Assert.Equal(3, FindReplace.MatchesIn("כל כלב וכל", new FindOptions("כל")).Count);
        Assert.Equal([(0, 2)], FindReplace.MatchesIn("כל כלב וכל", new FindOptions("כל") { WholeWord = true }));
        Assert.Equal([(1, 3)], FindReplace.MatchesIn("a\tb", new FindOptions("^tb")));
    }

    [Fact]
    public void FindNextGoesThroughBoxesPagesAndTablesThenWraps()
    {
        var (a, _) = App();
        var s = a.Session;
        var one = Box(s, "תפוח ובננה");
        EditorActions.InsertPage(s, after: true);
        var t = TableActions.Insert(s, 2, 2);
        s.Execute(new ReplaceStoryTextCommand(t.Cells[1][1].StoryId, "עוד תפוח"));
        s.ActivePageIndex = 0;
        TextEditor.End(s); s.ClearSelection();

        var o = new FindOptions("תפוח");
        Assert.True(FindReplace.Next(s, o));
        Assert.Equal(one.StoryId, s.TextEdit!.StoryId);
        Assert.Equal("תפוח", TextEditor.SelectedText(s));
        Assert.True(FindReplace.Next(s, o));
        Assert.Equal(1, s.ActivePageIndex);
        Assert.Equal(t.Cells[1][1].StoryId, s.TextEdit!.StoryId);
        Assert.Equal(new TextPosition(0, 4), s.TextEdit.From);
        Assert.True(FindReplace.Next(s, o)); // wraps to the first page
        Assert.Equal(0, s.ActivePageIndex);
        Assert.Equal(one.StoryId, s.TextEdit!.StoryId);
        Assert.True(FindReplace.Next(s, o with { Backward = true })); // back to the table
        Assert.Equal(t.Cells[1][1].StoryId, s.TextEdit!.StoryId);
        Assert.False(FindReplace.Next(s, new FindOptions("אבטיח")));
    }

    [Fact]
    public void ReplaceAllKeepsFormattingAndIsOneUndoStep()
    {
        var (a, _) = App();
        var s = a.Session;
        var one = Box(s, "חתול שחור, חתול לבן");
        var two = Box(s, "חתול\nכלב", 6);
        s.Select(one.Id);
        EditorActions.FormatText(s, "x", f => f with { ComplexScriptSizePoints = 30 });
        Assert.Equal(3, FindReplace.ReplaceAll(s, new FindOptions("חתול") { Replacement = "כלבלב" }));
        Assert.Equal("כלבלב שחור, כלבלב לבן", Text(s, one.StoryId));
        Assert.Equal("כלבלב\nכלב", Text(s, two.StoryId));
        Assert.All(s.Document.Stories[one.StoryId].Paragraphs[0].Runs, r => Assert.Equal(30, r.Format.ComplexScriptSizePoints));
        Assert.Equal("החלפת הכול", s.History.UndoDescription);
        s.History.Undo();
        Assert.Equal("חתול שחור, חתול לבן", Text(s, one.StoryId));
        // ^p in the replacement starts a new paragraph.
        FindReplace.ReplaceAll(s, new FindOptions(", ") { Replacement = "^p" });
        Assert.Equal("חתול שחור\nחתול לבן", Text(s, one.StoryId));
    }

    [Fact]
    public void ReplaceDialogReplacesOneAtATimeAndStaysOpen()
    {
        var (a, h) = App();
        var box = Box(a.Session, "א ב א ב א");
        h.Answer("next", ("find", "א"), ("replace", "ג"));
        h.Answer("replace");
        h.Answer("replace");
        h.Forms.Enqueue(_ => null); // Cancel closes
        Assert.True(Reg["ReplaceDialog"].Run(a));
        Assert.Equal("ג ב ג ב א", Text(a.Session, box.StoryId));
        Assert.Equal("א", TextEditor.SelectedText(a.Session)); // the next match is selected
        Assert.Equal("ג", h.FormsShown[1].Fields.Single(f => f.Key == "replace").Value); // the dialog came back filled in
        // F3 repeats the last search without the dialog.
        Assert.True(Reg["MtpFindNext"].Run(a));
        Assert.Equal(new TextPosition(0, 8), a.Session.TextEdit!.From); // wrapped: only one א is left, so it is found again
    }

    [Fact]
    public void FindDialogReportsNotFound()
    {
        var (a, h) = App();
        Box(a.Session, "טקסט");
        h.Answer("next", ("find", "אין"));
        h.Forms.Enqueue(_ => null);
        Reg["MtpFind"].Run(a);
        Assert.Contains(h.FormsShown[1].Fields, f => f.Kind == FieldKind.Label && f.Label == "הטקסט לא נמצא.");
    }
}

public class InsertToolsTests
{
    static readonly CommandRegistry Reg = StandardCommands.Create();

    static (EditorApp A, FakeHost H, TextFrame F) Editing(string text)
    {
        var h = new FakeHost();
        var a = new EditorApp(h);
        var f = EditorActions.InsertTextBox(a.Session, Ed.Cm(2, 2, 12, 4));
        a.Session.Execute(new ReplaceStoryTextCommand(f.StoryId, text));
        TextEditor.Begin(a.Session, f);
        return (a, h, f);
    }

    static Story StoryOf(EditorApp a, TextFrame f) => a.Session.Document.Stories[f.StoryId];

    [Fact]
    public void SymbolsGoInAtTheCaret()
    {
        var (a, h, f) = Editing("מחיר: 5");
        Assert.True(Reg["SymbolInsertGallery"].Run(a, "₪"));
        h.Answer("ok", ("code", "U+05D0"));
        Assert.True(Reg["SymbolInsertGallery"].Run(a, "more"));
        Assert.Equal("מחיר: 5₪א", StoryOf(a, f).PlainText);
        Assert.Equal("₪", InsertTools.ParseSymbol("20AA"));
        Assert.Equal("😀", InsertTools.ParseSymbol("U+1F600"));
        Assert.Equal("§", InsertTools.ParseSymbol("§"));
        Assert.Null(InsertTools.ParseSymbol("not a code"));
        TextEditor.End(a.Session);
        Assert.False(Reg["SymbolInsertGallery"].CanExecute!(a));
    }

    [Fact]
    public void DateFormatsIncludeTheHebrewCalendar()
    {
        var formats = InsertTools.DateFormats(new DateTime(2026, 12, 12, 14, 5, 0)).Select(c => c.Arg).ToList();
        Assert.Contains("12/12/2026", formats);
        Assert.Contains("12 בדצמבר 2026", formats);
        Assert.Contains(formats, x => x.Contains("טבת") && x.Contains("תשפ\"ז"));
        Assert.Contains("14:05", formats);
    }

    [Fact]
    public void DateAndTimeMakesATextBoxWhenNotEditing()
    {
        var h = new FakeHost();
        var a = new EditorApp(h);
        h.Answer("ok");
        Assert.True(Reg["DateAndTimeInsert"].Run(a));
        var frame = Assert.Single(a.Session.ActivePage.Shapes.OfType<TextFrame>());
        Assert.Equal(DateTime.Now.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture), a.Session.Document.Stories[frame.StoryId].PlainText);
        Assert.Equal(AutoFit.GrowBox, frame.AutoFit);
        a.Session.History.Undo();
        Assert.Empty(a.Session.ActivePage.Shapes);
    }

    [Fact]
    public void TextFromFile()
    {
        var h = new FakeHost();
        var a = new EditorApp(h);
        h.OpenPaths.Enqueue("/x/a.txt");
        h.Files["/x/a.txt"] = "שורה א\r\nשורה ב\r\n";
        Assert.True(Reg["TextFromFileInsert"].Run(a));
        var frame = Assert.Single(a.Session.ActivePage.Shapes.OfType<TextFrame>());
        Assert.Equal("שורה א\nשורה ב", a.Session.Document.Stories[frame.StoryId].PlainText);
        Assert.Equal(a.Session.ActivePage.Margins.Top, frame.Bounds.Y);
        // While editing, the text goes in at the caret.
        TextEditor.Begin(a.Session, frame, new TextPosition(0, 4));
        h.OpenPaths.Enqueue("/x/b.txt");
        h.Files["/x/b.txt"] = "!";
        Reg["TextFromFileInsert"].Run(a);
        Assert.StartsWith("שורה! א", a.Session.Document.Stories[frame.StoryId].PlainText);
        // A file that cannot be read says so.
        h.OpenPaths.Enqueue("/x/missing.docx");
        Assert.False(Reg["TextFromFileInsert"].Run(a) && h.Messages.Count == 0);
        Assert.Contains(h.Messages, m => m.Contains("Word"));
    }

    [Fact]
    public void BusinessInformationIsAskedForStoredInsertedAndSaved()
    {
        var h = new FakeHost();
        var a = new EditorApp(h);
        h.Answer("ok", ("OrganizationName", "מאפיית השכונה"), ("Phone", "03-1234567"));
        Assert.True(Reg["BusinessInfoGallery"].Run(a, "Phone")); // empty: the dialog comes first
        Assert.Equal("03-1234567", a.Session.Document.BusinessInfo.Phone);
        var frame = Assert.Single(a.Session.ActivePage.Shapes.OfType<TextFrame>());
        Assert.Equal("03-1234567", a.Session.Document.Stories[frame.StoryId].PlainText);
        Assert.Contains(Reg["BusinessInfoGallery"].Choices!(a), c => c.Arg == "OrganizationName" && c.Label.Contains("מאפיית השכונה"));
        Reg["BusinessInfoGallery"].Run(a, "card");
        Assert.Equal(2, a.Session.ActivePage.Shapes.Count);

        var ms = new MemoryStream();
        MtpPackage.Write(a.Session.Document, ms);
        ms.Position = 0;
        Assert.Equal("מאפיית השכונה", MtpPackage.Read(ms).BusinessInfo.OrganizationName);
    }

    [Fact]
    public void HyperlinksOnSelectedTextAndNewText()
    {
        var (a, h, f) = Editing("בקרו באתר שלנו");
        TextEditor.Select(a.Session, new(0, 5), new(0, 9));
        h.Answer("ok", ("address", "www.example.com"));
        Assert.True(Reg["HyperlinkInsert"].Run(a));
        var link = StoryOf(a, f).Paragraphs[0].Runs.Single(r => r.Format.Hyperlink is not null);
        Assert.Equal("באתר", link.Text);
        Assert.Equal("https://www.example.com", link.Format.Hyperlink);
        Assert.Equal(new SchemeColor(SchemeSlot.Hyperlink), link.Format.Color);
        Assert.Equal(UnderlineStyle.Single, link.Format.Underline);

        // Typing right after a link is not part of it; typing inside it is.
        TextEditor.MoveTo(a.Session, new(0, 9));
        TextEditor.Type(a.Session, "!");
        TextEditor.MoveTo(a.Session, new(0, 7));
        TextEditor.Type(a.Session, "+");
        Assert.Equal("בא+תר", StoryOf(a, f).Paragraphs[0].Runs.Single(r => r.Format.Hyperlink is not null).Text);

        // With no selection the dialog asks for the text to show.
        TextEditor.MoveTo(a.Session, StoryText.End(StoryOf(a, f)));
        h.Answer("ok", ("text", " מייל"), ("address", "info@example.com"));
        Reg["HyperlinkInsert"].Run(a);
        Assert.Contains(StoryOf(a, f).Paragraphs[0].Runs, r => r.Text == "מייל" && r.Format.Hyperlink == "mailto:info@example.com");

        // Remove.
        TextEditor.SelectAll(a.Session);
        TextEditor.Select(a.Session, new(0, 5), new(0, 10));
        h.Answer("remove");
        Assert.True(Reg["HyperlinkInsert"].Run(a));
        Assert.DoesNotContain(StoryOf(a, f).Paragraphs[0].Runs.Take(2), r => r.Format.Hyperlink is not null);
        Assert.Equal(new SchemeColor(SchemeSlot.Text), StoryOf(a, f).Paragraphs[0].Runs[0].Format.Color);
    }

    [Theory]
    [InlineData("a@b.co", "mailto:a@b.co")]
    [InlineData("example.com/x", "https://example.com/x")]
    [InlineData("http://x.org", "http://x.org")]
    [InlineData("#פרק_1", "#פרק_1")]
    public void AddressesAreCompleted(string input, string expected) => Assert.Equal(expected, InsertTools.NormalizeAddress(input));

    [Fact]
    public void BookmarksAreTargetsForLinksAndExportToPdf()
    {
        var (a, h, f) = Editing("פרק ראשון\nתוכן");
        var s = a.Session;
        TextEditor.MoveTo(s, new(0, 1));
        h.Answer("add", ("name", "פרק_1"));
        Assert.True(Reg["BookmarkInsertPublisher"].Run(a));
        Assert.Equal("פרק", StoryOf(a, f).Paragraphs[0].Runs.Single(r => r.Format.Bookmark == "פרק_1").Text);
        Assert.False(InsertTools.IsValidBookmarkName("שם עם רווח"));

        // A link to the bookmark from another box on page 2.
        EditorActions.InsertPage(s, after: true);
        var other = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 12, 4));
        s.Execute(new ReplaceStoryTextCommand(other.StoryId, "חזרה לפרק וגם לאתר"));
        TextEditor.Begin(s, other);
        TextEditor.Select(s, new(0, 0), new(0, 4));
        h.Answer("ok", ("bookmark", "פרק_1"));
        Reg["HyperlinkInsert"].Run(a);
        Assert.Contains(h.FormsShown.Last().Fields, x => x.Key == "bookmark" && x.Choices!.Any(c => c.Arg == "פרק_1"));
        TextEditor.Select(s, new(0, 14), new(0, 18));
        InsertTools.SetHyperlink(s, "https://example.org/");

        // Go to: back to page 1 with the bookmarked word selected.
        h.Answer("goto", ("name", "פרק_1"));
        Reg["BookmarkInsertPublisher"].Run(a);
        Assert.Equal(0, s.ActivePageIndex);
        Assert.Equal("פרק", TextEditor.SelectedText(s));

        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "pdf");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "links.pdf");
        using (var file = File.Create(path))
        using (var pr = new PageRenderer(s.Document)) pr.ExportPdf(file, "links");
        var pdf = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.Contains("/URI (https://example.org/)", pdf);
        Assert.Contains("/Dests", pdf);
        Assert.Matches(@"/Subtype /Link", pdf);

        // Delete.
        h.Answer("delete", ("name", "פרק_1"));
        Reg["BookmarkInsertPublisher"].Run(a);
        Assert.Empty(InsertTools.Bookmarks(s.Document));
    }

    [Fact]
    public void WordArtMakesStyledTextOrStylesTheSelection()
    {
        var h = new FakeHost();
        var a = new EditorApp(h);
        var s = a.Session;
        var r = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(r, s);
        Assert.True(Reg["WordArtInsertGallery"].Run(a, "outlineShadow"));
        Assert.NotNull(s.TextEdit);
        Assert.Equal("הטקסט שלך כאן", TextEditor.SelectedText(s)); // ready to type over
        var run = s.Document.Stories[s.TextEdit!.StoryId].Paragraphs[0].Runs[0];
        Assert.Equal(40, run.Format.ComplexScriptSizePoints);
        Assert.NotNull(run.Format.OutlineColor);
        Assert.NotNull(run.Format.ShadowColor);
        TextEditor.Type(s, "מבצע!");
        Assert.NotNull(s.Document.Stories[s.TextEdit.StoryId].Paragraphs[0].Runs[0].Format.ShadowColor);

        // On a selected box: the style goes on its text.
        TextEditor.End(s);
        var box = EditorActions.InsertTextBox(s, Ed.Cm(2, 15, 10, 3));
        s.Execute(new ReplaceStoryTextCommand(box.StoryId, "רגיל"));
        s.Select(box.Id);
        Reg["WordArtInsertGallery"].Run(a, "dark");
        Assert.Equal(new SchemeColor(SchemeSlot.Accent3), s.Document.Stories[box.StoryId].Paragraphs[0].Runs[0].Format.ShadowColor);
        Assert.Equal(2, s.ActivePage.Shapes.Count);
    }

    [Fact]
    public void FontDialogOutlineAndShadow()
    {
        var (a, h, f) = Editing("טקסט");
        TextEditor.SelectAll(a.Session);
        h.Answer("ok", ("outline", "true"), ("shadow", "true"));
        Reg["FontDialog"].Run(a);
        var fmt = StoryOf(a, f).Paragraphs[0].Runs[0].Format;
        Assert.NotNull(fmt.OutlineColor);
        Assert.NotNull(fmt.ShadowColor);
        Assert.Equal(new SchemeColor(SchemeSlot.Background), fmt.Color); // outline makes the letters hollow, as in Publisher
        Assert.Equal("true", TextTools.FontFields(a.Session).Single(x => x.Key == "outline").Value);
    }
}

public class InsertToolsScreenshotTests
{
    [Fact]
    public void WordArtAndLinks()
    {
        var (s, i, _) = Ed.Session();
        var pr = new PageRenderer(s.Document);
        s.TextGeometry = new TextGeometry(pr, s);
        int y = 1;
        foreach (var w in InsertTools.WordArtStyles)
        {
            var f = EditorActions.InsertTextBox(s, Ed.Cm(1, y, 14, 2.2));
            s.Execute(new ReplaceStoryTextCommand(f.StoryId, w.Label));
            s.Select(f.Id);
            EditorActions.FormatText(s, "x", x => x with { ComplexScriptSizePoints = 30, ComplexScriptBold = true });
            InsertTools.WordArt(s, w.Id);
            y += 2;
        }
        var l = EditorActions.InsertTextBox(s, Ed.Cm(1, y + 0.3, 14, 1.5));
        s.Execute(new ReplaceStoryTextCommand(l.StoryId, "קישור: באתר שלנו"));
        TextEditor.Begin(s, l);
        TextEditor.Select(s, new(0, 7), new(0, 16));
        InsertTools.SetHyperlink(s, "https://example.com");
        TextEditor.End(s);
        s.ClearSelection();
        var v = new CanvasViewport(s, i);
        s.View.ZoomMode = ZoomMode.Custom; s.View.Zoom = 0.9;
        s.View.CenterOn = (Emu.FromCentimeters(8), Emu.FromCentimeters(8));
        v.Update(620, 560);
        using var bmp = new SKBitmap(620, 560);
        using (var c = new SKCanvas(bmp)) new CanvasRenderer(s, pr).Draw(c, i, 620, 560);
        var dir = Path.Combine(TestPaths.RepoRoot, "artifacts", "screenshots");
        Directory.CreateDirectory(dir);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "wordart_and_links.png"), data.ToArray());
    }
}
