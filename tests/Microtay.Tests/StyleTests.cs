using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.IO.Native;

namespace Microtay.Tests;

public class StyleTests
{
    static (EditorSession S, TextFrame F) Box(string text)
    {
        var (s, _, _) = Ed.Session();
        var f = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 10, 5));
        s.Execute(new ReplaceStoryTextCommand(f.StoryId, text));
        TextEditor.End(s);
        s.Select(f.Id);
        return (s, f);
    }

    [Fact]
    public void ApplyingABuiltInStyleCopiesItIntoThePublication()
    {
        var (s, f) = Box("כותרת\nגוף");
        TextEditor.Begin(s, f, new TextPosition(0, 0));
        Assert.True(StyleActions.Apply(s, "כותרת 1"));
        var story = s.Document.Stories[f.StoryId];
        Assert.Equal("כותרת 1", story.Paragraphs[0].Format.StyleName);
        Assert.Equal(24, story.Paragraphs[0].Runs[0].Format.ComplexScriptSizePoints);
        Assert.Null(story.Paragraphs[1].Format.StyleName); // only the caret's paragraph
        Assert.NotNull(s.Document.FindStyle("כותרת 1"));
        Assert.Equal("כותרת 1", StyleActions.Current(s));
        s.History.Undo();
        Assert.Null(s.Document.FindStyle("כותרת 1"));
        Assert.Null(story.Paragraphs[0].Format.StyleName);
    }

    [Fact]
    public void StyleKeepsTheParagraphDirection()
    {
        var (s, f) = Box("English heading");
        EditorActions.SetDirection(s, rtl: false);
        StyleActions.Apply(s, "כותרת 2");
        Assert.Equal(TextDirection.LeftToRight, s.Document.Stories[f.StoryId].Paragraphs[0].Format.Direction);
    }

    [Fact]
    public void UpdatingAStyleChangesEveryParagraphThatUsesIt()
    {
        var (s, f) = Box("א\nב\nג");
        StyleActions.Apply(s, "כותרת 3"); // whole frame selected: all three paragraphs
        TextEditor.Begin(s, f, new TextPosition(1, 0));
        TextEditor.Select(s, new(1, 0), new(1, 1));
        EditorActions.SetFontSize(s, 30);
        Assert.True(StyleActions.UpdateFromSelection(s));
        var story = s.Document.Stories[f.StoryId];
        Assert.All(story.Paragraphs, p => Assert.Equal(30, p.Runs[0].Format.ComplexScriptSizePoints));
        Assert.Equal(30, s.Document.FindStyle("כותרת 3")!.Character.ComplexScriptSizePoints);
    }

    [Fact]
    public void NewStyleFromSelectionRejectsDuplicates()
    {
        var (s, f) = Box("טקסט");
        EditorActions.SetFontSize(s, 20);
        Assert.True(StyleActions.NewFromSelection(s, "שלי"));
        Assert.False(StyleActions.NewFromSelection(s, "שלי"));
        Assert.Equal(20, s.Document.FindStyle("שלי")!.Character.SizePoints);
        Assert.Equal("שלי", s.Document.Stories[f.StoryId].Paragraphs[0].Format.StyleName);
    }

    [Fact]
    public void StylesSurviveSaveAndLoad()
    {
        var (s, f) = Box("טקסט");
        StyleActions.Apply(s, "ציטוט");
        var path = Path.Combine(Path.GetTempPath(), $"styles-{Guid.NewGuid():N}.mtp");
        try
        {
            MtpPackage.Save(s.Document, path);
            var back = MtpPackage.Load(path);
            var st = Assert.Single(back.Styles);
            Assert.Equal("ציטוט", st.Name);
            Assert.Equal(ParagraphAlignment.Center, st.Paragraph.Alignment);
            Assert.IsType<SchemeColor>(st.Character.Color);
        }
        finally { File.Delete(path); }
    }
}
