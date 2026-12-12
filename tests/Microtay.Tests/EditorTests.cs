using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;

namespace Microtay.Tests;

public class CommandRegistryTests
{
    static readonly CommandRegistry Registry = StandardCommands.Create();

    [Fact]
    public void EveryRibbonAndBackstageItemHasACommand()
    {
        var ids = RibbonLayout.Tabs.SelectMany(t => t.Groups).SelectMany(g => g.Items).Select(i => i.CommandId)
            .Concat(RibbonLayout.Backstage).Concat(RibbonLayout.QuickAccess);
        foreach (var id in ids) Assert.True(Registry.Contains(id), $"no command for ribbon item '{id}'");
    }

    [Fact]
    public void UnimplementedCommandsSayWhenTheyArePlanned()
    {
        foreach (var c in Registry.All.Where(c => !c.Implemented))
        {
            Assert.NotNull(c.PlannedFor);
            Assert.Contains("עדיין לא מומש", c.ScreenTip);
            Assert.False(c.IsEnabled(new EditorApp(new FakeHost())));
        }
    }

    [Fact]
    public void LabelsAreHebrewAndShortcutsUnique()
    {
        foreach (var c in Registry.All)
            Assert.False(string.IsNullOrWhiteSpace(c.Label), c.Id);
        var dupes = Registry.All.Where(c => c.Shortcut is not null).GroupBy(c => c.Shortcut, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(dupes);
    }

    [Fact]
    public void ControlIdsMatchPublishersInventoryWhereNotMicrotaySpecific()
    {
        var csv = File.ReadAllLines(Path.Combine(TestPaths.RepoRoot, "docs", "publisher_controls_m365.csv")).Skip(1)
            .Select(l => l.Split(',')[0]).ToHashSet();
        // Commands named after Publisher controls must use the real id; Microtay's own start with "Mtp".
        var unknown = Registry.All.Select(c => c.Id).Where(id => !id.StartsWith("Mtp") && !csv.Contains(id)).ToList();
        // A few ids come from contextual tabs that the 2016+ inventory names differently; keep the list explicit.
        string[] allowed = ["Spelling", "Thesaurus", "SetLanguage", "TextBoxLinkCreate", "TextFitMenu", "ShapeFillColorPicker", "OutlineColorPicker",
            "OutlineWeightGallery", "ShapeChangeShapeGallery", "ShapeEffectsGallery", "PictureChange", "PictureCrop", "PictureRecolorGallery", "PictureStylesGallery"];
        Assert.Empty(unknown.Except(allowed));
    }

    [Fact]
    public void ToggleStateFollowsSelection()
    {
        var app = new EditorApp(new FakeHost());
        var s = app.Session;
        var frame = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 8, 3));
        s.Execute(new ReplaceStoryTextCommand(frame.StoryId, "שלום"));
        s.Select(frame.Id);
        Assert.False(Registry["Bold"].IsChecked!(app));
        Assert.True(Registry["Bold"].Run(app));
        Assert.True(Registry["Bold"].IsChecked!(app));
        s.ClearSelection();
        Assert.False(Registry["Bold"].IsEnabled(app)); // no text selected
        Assert.False(Registry["Bold"].Run(app));
    }

    [Fact]
    public void ContextualTabsAppearForTheirObjects()
    {
        var (s, _, _) = Ed.Session();
        var tf = EditorActions.InsertTextBox(s, Ed.Cm(1, 1, 5, 2));
        var shape = EditorActions.InsertShape(s, Ed.Cm(1, 5, 2, 2), "ellipse");
        bool Visible(string id) => RibbonLayout.Tabs.Single(t => t.Id == id).Visible!(s);
        s.Select(tf.Id);
        Assert.True(Visible("TabTextBoxToolsFormat")); Assert.False(Visible("TabDrawingToolsFormat"));
        s.Select(shape.Id);
        Assert.True(Visible("TabDrawingToolsFormat")); Assert.False(Visible("TabTextBoxToolsFormat"));
        s.Select([tf.Id, shape.Id]);
        Assert.False(Visible("TabDrawingToolsFormat")); Assert.False(Visible("TabTextBoxToolsFormat"));
    }
}

public class CanvasInteractionTests
{
    [Fact]
    public void DrawingATextBoxCreatesFrameAndStoryAsOneUndoStep()
    {
        var (s, i, p) = Ed.Session();
        Shape? editing = null;
        i.EditTextRequested += (shape, _) => editing = shape;
        s.Tool = EditorTool.TextBox;
        Ed.Drag(i, p, (2, 3), (12, 6));
        var frame = Assert.IsType<TextFrame>(Assert.Single(s.ActivePage.Shapes));
        Assert.Equal(Ed.Cm(2, 3, 10, 3), frame.Bounds);
        Assert.True(s.Document.Stories.ContainsKey(frame.StoryId));
        Assert.Equal(EditorTool.Select, s.Tool);
        Assert.Equal([frame.Id], s.Selection);
        Assert.Same(frame, editing);
        s.History.Undo();
        Assert.Empty(s.ActivePage.Shapes);
        Assert.Empty(s.Document.Stories);
        Assert.False(s.History.CanUndo);
    }

    [Fact]
    public void ClickWithShapeToolCreatesDefaultSize()
    {
        var (s, i, p) = Ed.Session();
        s.Tool = EditorTool.Shape; s.ShapePreset = "star5";
        var (x, y) = Ed.At(p, 5, 5);
        i.PointerDown(x, y, PointerModifiers.None);
        i.PointerUp(x, y, PointerModifiers.None);
        var shape = Assert.IsType<AutoShape>(Assert.Single(s.ActivePage.Shapes));
        Assert.Equal("star5", shape.Preset);
        Assert.Equal(Emu.FromCentimeters(3), shape.Bounds.Width);
    }

    [Fact]
    public void DragMovesSelectionAndIsOneUndoStep()
    {
        var (s, i, p) = Ed.Session();
        s.View.SnapToGuides = s.View.SnapToObjects = false;
        var shape = EditorActions.InsertShape(s, Ed.Cm(5, 5, 2, 2), "rect");
        s.History.SealLast();
        Ed.Drag(i, p, (6, 6), (9, 10), steps: 10);
        Assert.Equal(Ed.Cm(8, 9, 2, 2), shape.Bounds);
        s.History.Undo();
        Assert.Equal(Ed.Cm(5, 5, 2, 2), shape.Bounds);
        s.History.Undo();
        Assert.Empty(s.ActivePage.Shapes);
    }

    [Fact]
    public void ShiftConstrainsMoveToOneAxis()
    {
        var (s, i, p) = Ed.Session();
        s.View.SnapToGuides = s.View.SnapToObjects = false;
        var shape = EditorActions.InsertShape(s, Ed.Cm(5, 5, 2, 2), "rect");
        Ed.Drag(i, p, (6, 6), (10, 7), PointerModifiers.Shift);
        Assert.Equal(Ed.Cm(9, 5, 2, 2), shape.Bounds);
    }

    [Fact]
    public void MovingNearMarginSnapsToIt()
    {
        var (s, i, p) = Ed.Session(); // margins 0.5 in = 1.27 cm
        var shape = EditorActions.InsertShape(s, Ed.Cm(5, 5, 2, 2), "rect");
        Ed.Drag(i, p, (6, 6), (6 - 3.6, 6)); // left edge would land at 1.4 cm, 0.13 cm (≈5 px) from the margin
        Assert.Equal(Emu.FromInches(0.5), shape.Bounds.X);
        Ed.Drag(i, p, (2.27, 6), (2.27 - 0.13, 6), PointerModifiers.Alt); // Alt: no snapping
        Assert.Equal(Emu.FromInches(0.5) - Emu.FromCentimeters(0.13), shape.Bounds.X);
    }

    [Fact]
    public void CornerResizeWithShiftKeepsProportions()
    {
        var (s, i, p) = Ed.Session();
        s.View.SnapToGuides = s.View.SnapToObjects = false;
        var shape = EditorActions.InsertShape(s, Ed.Cm(5, 5, 4, 2), "rect");
        s.Select(shape.Id);
        Ed.Drag(i, p, (9, 7), (13, 8), PointerModifiers.Shift); // bottom-right handle
        Assert.Equal(Emu.FromCentimeters(5).Value, shape.Bounds.X.Value);
        Assert.Equal(2.0, shape.Bounds.Width.Value / (double)shape.Bounds.Height.Value, 3);
        Assert.Equal(Ed.Cm(5, 5, 6, 3), shape.Bounds); // pointer at 8 × 3 cm: the smaller scale wins
    }

    [Fact]
    public void ResizingAGroupScalesItsChildren()
    {
        var (s, i, p) = Ed.Session();
        s.View.SnapToGuides = s.View.SnapToObjects = false;
        var a = EditorActions.InsertShape(s, Ed.Cm(2, 2, 2, 2), "rect");
        var b = EditorActions.InsertShape(s, Ed.Cm(6, 2, 2, 2), "rect");
        s.Select([a.Id, b.Id]);
        Assert.True(EditorActions.Group(s));
        Ed.Drag(i, p, (8, 3), (14, 3)); // right handle: width 6 → 12
        Assert.Equal(Ed.Cm(2, 2, 4, 2), a.Bounds);
        Assert.Equal(Ed.Cm(10, 2, 4, 2), b.Bounds);
        s.History.Undo();
        Assert.Equal(Ed.Cm(6, 2, 2, 2), b.Bounds);
    }

    [Fact]
    public void RotationHandleRotatesWithFifteenDegreeSteps()
    {
        var (s, i, p) = Ed.Session();
        var shape = EditorActions.InsertShape(s, Ed.Cm(5, 5, 4, 4), "rect");
        s.Select(shape.Id);
        var rot = i.HandlePositions().Single(h => h.Handle == Handle.Rotate);
        i.PointerDown(rot.X + p.X, rot.Y + p.Y, PointerModifiers.None);
        var (x, y) = Ed.At(p, 10, 6.9); // to the right of centre (7,7), slightly above
        i.PointerMove(x, y, PointerModifiers.Shift);
        (x, y) = Ed.At(p, 10, 7.1);
        i.PointerMove(x, y, PointerModifiers.Shift);
        i.PointerUp(x, y, PointerModifiers.Shift);
        Assert.Equal(90, shape.Rotation, 6);
        s.History.Undo();
        Assert.Equal(0, shape.Rotation);
        s.History.Redo();
        Assert.Equal(90, shape.Rotation, 6);
    }

    [Fact]
    public void HitTestHonoursRotationAndZOrder()
    {
        var (s, i, p) = Ed.Session();
        var under = EditorActions.InsertShape(s, Ed.Cm(2, 2, 10, 10), "rect");
        var thin = EditorActions.InsertShape(s, Ed.Cm(6, 2, 2, 10), "rect");
        var (x, y) = Ed.At(p, 7, 3);
        Assert.Same(thin, i.HitTest(x, y));
        thin.Rotation = 90; // now spans x 2..12, y 6..8
        Assert.Same(under, i.HitTest(x, y));
        (x, y) = Ed.At(p, 3, 7);
        Assert.Same(thin, i.HitTest(x, y));
    }

    [Fact]
    public void MarqueeSelectsEnclosedObjects()
    {
        var (s, i, p) = Ed.Session();
        var a = EditorActions.InsertShape(s, Ed.Cm(2, 2, 2, 2), "rect");
        var b = EditorActions.InsertShape(s, Ed.Cm(5, 2, 2, 2), "rect");
        EditorActions.InsertShape(s, Ed.Cm(10, 2, 2, 2), "rect");
        Ed.Drag(i, p, (1, 1), (8, 5));
        Assert.Equal([a.Id, b.Id], s.Selection);
    }

    [Fact]
    public void ShiftClickTogglesAndClickInMultiSelectionNarrowsIt()
    {
        var (s, i, p) = Ed.Session();
        var a = EditorActions.InsertShape(s, Ed.Cm(2, 2, 2, 2), "rect");
        var b = EditorActions.InsertShape(s, Ed.Cm(5, 2, 2, 2), "rect");
        void Click(double x, double y, PointerModifiers m = PointerModifiers.None) { var (wx, wy) = Ed.At(p, x, y); i.PointerDown(wx, wy, m); i.PointerUp(wx, wy, m); }
        Click(3, 3); Click(6, 3, PointerModifiers.Shift);
        Assert.Equal([a.Id, b.Id], s.Selection);
        Click(6, 3);
        Assert.Equal([b.Id], s.Selection);
        Click(15, 20);
        Assert.Empty(s.Selection);
    }

    [Fact]
    public void ArrowKeysNudgePhysicallyAndTabCycles()
    {
        var (s, i, _) = Ed.Session();
        var a = EditorActions.InsertShape(s, Ed.Cm(2, 2, 2, 2), "rect");
        var b = EditorActions.InsertShape(s, Ed.Cm(5, 2, 2, 2), "rect");
        s.Select(a.Id);
        i.KeyDown(NavigationKey.Right, PointerModifiers.None);
        i.KeyDown(NavigationKey.Down, PointerModifiers.Alt);
        Assert.Equal(Ed.Cm(2.1, 2.01, 2, 2), a.Bounds);
        i.KeyDown(NavigationKey.Tab, PointerModifiers.None);
        Assert.Equal([b.Id], s.Selection);
        Assert.True(i.KeyDown(NavigationKey.Delete, PointerModifiers.None));
        Assert.Equal([a], s.ActivePage.Shapes);
    }

    [Fact]
    public void TwoPageSpreadFollowsBinding()
    {
        Assert.Equal([0], CanvasLayout.SpreadPages(0, 5, true, Binding.RightToLeft));
        Assert.Equal([2, 1], CanvasLayout.SpreadPages(1, 5, true, Binding.RightToLeft));
        Assert.Equal([1, 2], CanvasLayout.SpreadPages(2, 5, true, Binding.LeftToRight));
        Assert.Equal([3], CanvasLayout.SpreadPages(3, 4, true, Binding.LeftToRight));
        Assert.Equal([3], CanvasLayout.SpreadPages(3, 5, false, Binding.LeftToRight));
    }

    [Fact]
    public void ViewTransformRoundTripsAndFitsPage()
    {
        var (s, _, _) = Ed.Session();
        var layout = CanvasLayout.For(s);
        double z = ViewTransform.FitZoom(layout, ZoomMode.WholePage, 800, 600);
        var t = ViewTransform.For(layout, z, 800, 600, 0, 0);
        var spread = layout.SpreadBounds;
        var (_, top) = t.ToScreen(spread.X, spread.Y);
        var (_, bottom) = t.ToScreen(spread.X, spread.Bottom);
        Assert.Equal(600 - 48, bottom - top, 1);
        var (wx, wy) = t.ToWorld(123.4, 456.7);
        var (sx, sy) = t.ToScreen(wx, wy);
        Assert.Equal(123.4, sx, 0.01); Assert.Equal(456.7, sy, 0.01);
    }
}

public class EditorActionTests
{
    [Fact]
    public void CopyPasteDuplicatesStoryAndOffsetsOnSamePage()
    {
        var (s, _, _) = Ed.Session();
        var frame = EditorActions.InsertTextBox(s, Ed.Cm(2, 2, 6, 2));
        s.Execute(new ReplaceStoryTextCommand(frame.StoryId, "טקסט מקורי"));
        s.Select(frame.Id);
        Assert.True(EditorActions.Copy(s));
        s.Execute(new ReplaceStoryTextCommand(frame.StoryId, "שונה אחרי ההעתקה"));
        Assert.True(EditorActions.Paste(s));
        var copy = Assert.IsType<TextFrame>(s.ActivePage.Shapes[1]);
        Assert.NotEqual(frame.StoryId, copy.StoryId);
        Assert.Equal("טקסט מקורי", s.Document.Stories[copy.StoryId].PlainText);
        Assert.Equal(Ed.Cm(2.5, 2.5, 6, 2), copy.Bounds);
        Assert.Equal([copy.Id], s.Selection);
        s.History.Undo();
        Assert.Single(s.ActivePage.Shapes);
        Assert.False(s.Document.Stories.ContainsKey(copy.StoryId));
    }

    [Fact]
    public void PasteIntoAnotherPublicationCarriesPictures()
    {
        var (a, _, _) = Ed.Session();
        EditorActions.InsertPicture(a, [1, 2, 3], 96, 48);
        EditorActions.Copy(a);
        var (b, _, _) = Ed.Session();
        EditorActions.Paste(b);
        var pic = Assert.IsType<PictureFrame>(Assert.Single(b.ActivePage.Shapes));
        Assert.Equal(new byte[] { 1, 2, 3 }, b.Document.Assets[pic.AssetId!]);
        Assert.Equal(Emu.FromInches(1), pic.Bounds.Width);
    }

    [Fact]
    public void ZOrderOfSeveralObjectsKeepsTheirOrder()
    {
        var (s, _, _) = Ed.Session();
        var sh = Enumerable.Range(0, 4).Select(k => EditorActions.InsertShape(s, Ed.Cm(k, k, 1, 1), "rect")).ToList();
        s.Select([sh[0].Id, sh[1].Id]);
        EditorActions.ChangeZOrder(s, ZOrderChange.BringToFront);
        Assert.Equal([sh[2], sh[3], sh[0], sh[1]], s.ActivePage.Shapes);
        EditorActions.ChangeZOrder(s, ZOrderChange.SendToBack);
        Assert.Equal([sh[0], sh[1], sh[2], sh[3]], s.ActivePage.Shapes);
        s.Select([sh[1].Id, sh[2].Id]);
        EditorActions.ChangeZOrder(s, ZOrderChange.BringForward);
        Assert.Equal([sh[0], sh[3], sh[1], sh[2]], s.ActivePage.Shapes);
        s.History.Undo();
        Assert.Equal([sh[0], sh[1], sh[2], sh[3]], s.ActivePage.Shapes);
    }

    [Fact]
    public void GroupKeepsZPositionAndUngroupRestores()
    {
        var (s, _, _) = Ed.Session();
        var sh = Enumerable.Range(0, 4).Select(k => EditorActions.InsertShape(s, Ed.Cm(k, k, 1, 1), "rect")).ToList();
        s.Select([sh[0].Id, sh[2].Id]);
        Assert.True(EditorActions.Group(s));
        var g = Assert.IsType<GroupShape>(s.ActivePage.Shapes[1]);
        Assert.Equal([sh[1], g, sh[3]], s.ActivePage.Shapes);
        Assert.Equal(Ed.Cm(0, 0, 3, 3), g.Bounds);
        Assert.True(EditorActions.Ungroup(s));
        Assert.Equal([sh[1], sh[0], sh[2], sh[3]], s.ActivePage.Shapes);
        s.History.Undo(); s.History.Undo();
        Assert.Equal(sh, s.ActivePage.Shapes);
    }

    [Fact]
    public void AlignAndDistribute()
    {
        var (s, _, _) = Ed.Session();
        var a = EditorActions.InsertShape(s, Ed.Cm(1, 1, 2, 2), "rect");
        var b = EditorActions.InsertShape(s, Ed.Cm(4, 3, 2, 2), "rect");
        var c = EditorActions.InsertShape(s, Ed.Cm(12, 5, 2, 2), "rect");
        s.Select([a.Id, b.Id, c.Id]);
        EditorActions.Align(s, ObjectAlignment.Top);
        Assert.All(new[] { a, b, c }, x => Assert.Equal(Emu.FromCentimeters(1), x.Bounds.Y));
        EditorActions.Align(s, ObjectAlignment.DistributeHorizontally);
        Assert.Equal(Emu.FromCentimeters(6.5), b.Bounds.X);
        s.Select(a.Id);
        EditorActions.Align(s, ObjectAlignment.Right); // single object: to the margin
        Assert.Equal(PageSetup.A4Portrait.Width - Emu.FromInches(0.5), a.Bounds.Right);
    }

    [Fact]
    public void AlignmentButtonsArePhysicalForHebrewAndEnglish()
    {
        var (s, _, _) = Ed.Session();
        var he = EditorActions.InsertTextBox(s, Ed.Cm(1, 1, 5, 2));
        s.Execute(new ReplaceStoryTextCommand(he.StoryId, "שלום"));
        var en = EditorActions.InsertTextBox(s, Ed.Cm(1, 5, 5, 2));
        s.Execute(new ReplaceStoryTextCommand(en.StoryId, "Hello"));
        s.Document.Stories[en.StoryId].Paragraphs[0].Format = new ParagraphFormat { Direction = TextDirection.LeftToRight };
        s.Select([he.Id, en.Id]);
        EditorActions.SetAlignment(s, EditorActions.PhysicalAlignment.Right);
        Assert.Equal(ParagraphAlignment.Start, s.Document.Stories[he.StoryId].Paragraphs[0].Format.Alignment);
        Assert.Equal(ParagraphAlignment.End, s.Document.Stories[en.StoryId].Paragraphs[0].Format.Alignment);
        // Changing direction keeps the paragraph on the same side of the frame.
        s.Select(en.Id);
        EditorActions.SetDirection(s, rtl: true);
        var f = s.Document.Stories[en.StoryId].Paragraphs[0].Format;
        Assert.Equal((TextDirection.RightToLeft, ParagraphAlignment.Start), (f.Direction, f.Alignment));
        s.History.Undo();
        Assert.Equal(ParagraphAlignment.End, s.Document.Stories[en.StoryId].Paragraphs[0].Format.Alignment);
    }

    [Fact]
    public void BoldTogglesForWholeFrameAndUndoes()
    {
        var (s, _, _) = Ed.Session();
        var tf = EditorActions.InsertTextBox(s, Ed.Cm(1, 1, 5, 2));
        s.Execute(new ReplaceStoryTextCommand(tf.StoryId, "שורה ראשונה\nשורה שנייה"));
        s.Select(tf.Id);
        EditorActions.ToggleBold(s);
        Assert.True(EditorActions.AllRuns(s, f => f.Bold && f.ComplexScriptBold));
        EditorActions.ToggleBold(s);
        Assert.True(EditorActions.AllRuns(s, f => !f.Bold));
        EditorActions.GrowFont(s, true);
        Assert.Equal(14, EditorActions.Common(s, f => f.SizePoints));
        s.History.Undo();
        Assert.Equal(12, EditorActions.Common(s, f => f.SizePoints));
    }

    [Fact]
    public void ReplaceStoryTextKeepsFormattingOfUnchangedParagraphs()
    {
        var (s, _, _) = Ed.Session();
        var tf = EditorActions.InsertTextBox(s, Ed.Cm(1, 1, 5, 2));
        var story = s.Document.Stories[tf.StoryId];
        s.Execute(new ReplaceStoryTextCommand(tf.StoryId, "אחת\nשתיים"));
        story.Paragraphs[0].Runs[0].Format = story.Paragraphs[0].Runs[0].Format with { Bold = true };
        story.Paragraphs[0].Runs.Add(new TextRun(" נוסף", new CharacterFormat { Italic = true }));
        s.Execute(new ReplaceStoryTextCommand(tf.StoryId, "אחת נוסף\nשתיים ושלוש\nארבע"));
        Assert.Equal(2, story.Paragraphs[0].Runs.Count); // unchanged paragraph keeps both runs
        Assert.Equal("אחת נוסף\nשתיים ושלוש\nארבע", story.PlainText);
        s.History.Undo();
        Assert.Equal("אחת נוסף\nשתיים", story.PlainText);
    }

    [Fact]
    public void PageCommandsAndActivePage()
    {
        var (s, _, _) = Ed.Session();
        EditorActions.InsertPage(s);
        Assert.Equal(1, s.ActivePageIndex);
        EditorActions.InsertPage(s, after: false);
        Assert.Equal(1, s.ActivePageIndex);
        Assert.Equal(3, s.Document.Pages.Count);
        Assert.True(EditorActions.DeletePage(s));
        s.ActivePageIndex = 1;
        s.History.Undo(); s.History.Undo(); s.History.Undo();
        Assert.Single(s.Document.Pages);
        Assert.Equal(0, s.ActivePageIndex);
        EditorActions.SetOrientation(s, landscape: true);
        Assert.True(s.Document.PageSetup.Landscape);
        EditorActions.SetPageSize(s, Emu.FromCentimeters(14.8), Emu.FromCentimeters(21));
        Assert.Equal(Emu.FromCentimeters(21), s.Document.PageSetup.Width); // stays landscape
    }
}

public class EditorAppTests
{
    [Fact]
    public void SavingAnImportedPubNeverWritesThePub()
    {
        var dir = Directory.CreateTempSubdirectory("app");
        try
        {
            var pub = Path.Combine(dir.FullName, "Sample.pub");
            File.Copy(Path.Combine(TestPaths.Corpus("public"), "Sample.pub"), pub);
            var original = File.ReadAllBytes(pub);
            var host = new FakeHost();
            var app = new EditorApp(host);
            Assert.True(app.Open(pub));
            Assert.Equal(1, host.ReportsShown);
            Assert.Equal(DocumentOrigin.ImportedPub, app.Session.Origin);
            EditorActions.InsertShape(app.Session, Ed.Cm(1, 1, 2, 2), "rect");

            host.SavePaths.Enqueue(pub); // the user picks the .pub itself: a .mtp is written next to it instead
            Assert.True(app.Save());
            Assert.Equal("Sample.mtp", host.LastSaveSuggestion);
            Assert.Equal(original, File.ReadAllBytes(pub));
            Assert.False(app.Session.IsDirty);
            Assert.Equal(Path.Combine(dir.FullName, "Sample.mtp"), app.Session.FilePath);

            EditorActions.InsertShape(app.Session, Ed.Cm(1, 1, 2, 2), "ellipse");
            Assert.True(app.Save()); // now saves to the .mtp without asking
            Assert.Empty(host.SavePaths);
            Assert.True(app.Open(Path.Combine(dir.FullName, "Sample.mtp")));
            Assert.Equal(2, app.Session.Document.Pages.Count);
            Assert.Equal(original, app.Session.Document.Foreign.Single(f => f.Key == "original").Bytes);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void UnsavedChangesAreConfirmedBeforeReplacingThePublication()
    {
        var host = new FakeHost();
        var app = new EditorApp(host);
        EditorActions.InsertShape(app.Session, Ed.Cm(1, 1, 2, 2), "rect");
        var first = app.Session;
        host.Answers.Enqueue(null); // cancel
        Assert.False(app.New(PageSetup.A4Portrait));
        Assert.Same(first, app.Session);
        host.Answers.Enqueue(false); // don't save
        Assert.True(app.New(PageSetup.LetterPortrait, landscape: true));
        Assert.NotSame(first, app.Session);
        Assert.True(app.Session.Document.PageSetup.Landscape);
    }

    [Fact]
    public void OpeningABadFileShowsAMessageAndKeepsTheCurrentPublication()
    {
        var host = new FakeHost();
        var app = new EditorApp(host);
        var before = app.Session;
        Assert.False(app.Open(Path.Combine(TestPaths.Corpus("malformed"), "EDB-22310-1.pub")));
        Assert.Same(before, app.Session);
        Assert.Contains(host.Messages, m => m.Contains("EDB-22310-1.pub"));
    }
}
