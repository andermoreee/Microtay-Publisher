using Microtay.Document;
using Microtay.History;
using Microtay.IO.Pub;

namespace Microtay.Editor;

/// <summary>Where the open publication came from. Decides what Save does (ADR-0004).</summary>
public enum DocumentOrigin
{
    /// <summary>Created in Microtay, never saved.</summary>
    New,
    /// <summary>Opened from or saved as a .mtp file: Save writes to that file.</summary>
    Native,
    /// <summary>Imported from a .pub: Save never writes to the .pub; it asks for a new .mtp name.</summary>
    ImportedPub,
}

/// <summary>What a pointer drag on the canvas does.</summary>
public enum EditorTool { Select, TextBox, Shape, PicturePlaceholder, VerticalTextBox, LinkText }

/// <summary>View settings of one document window (View tab). Not saved in the publication.</summary>
public sealed class ViewOptions
{
    public bool ShowBoundaries { get; set; } = true;
    public bool ShowGuides { get; set; } = true;
    public bool ShowRulers { get; set; } = true;
    public bool ShowPageNavigation { get; set; } = true;
    public bool ShowScratchArea { get; set; } = true;
    public bool TwoPageSpread { get; set; }
    public bool SnapToGuides { get; set; } = true;
    public bool SnapToObjects { get; set; } = true;
    /// <summary>Formatting marks: ¶ at paragraph ends, ↵ at line breaks, · for spaces (screen only).</summary>
    public bool ShowFormattingMarks { get; set; }
    /// <summary>Baseline guides (View → Baselines): lines at the baseline spacing inside the margins.</summary>
    public bool ShowBaselineGuides { get; set; }
    /// <summary>1.0 = 100 %.</summary>
    public double Zoom { get; set; } = 1.0;
    public ZoomMode ZoomMode { get; set; } = ZoomMode.WholePage;
    public const double MinZoom = 0.1, MaxZoom = 10.0;
    /// <summary>Size of the canvas in device-independent pixels; set by the UI, used by zoom commands.</summary>
    public double ViewportWidth { get; set; } = 1000;
    public double ViewportHeight { get; set; } = 700;
    /// <summary>A request to scroll so that this world point is centred; the canvas clears it after scrolling.</summary>
    public (Emu X, Emu Y)? CenterOn { get; set; }
}

public enum ZoomMode { Custom, WholePage, PageWidth }

/// <summary>
/// One open publication and its editing state: history, selection, active page, tool and view settings.
/// The UI talks to this class only; it has no dependency on WPF so that all of it is testable.
/// </summary>
public sealed class EditorSession
{
    readonly List<ObjectId> selection = new();
    long savedVersion;
    int activePage;

    public EditorSession(Publication doc, DocumentOrigin origin, string? path = null, PubImportReport? importReport = null)
    {
        Document = doc;
        Origin = origin;
        if (origin == DocumentOrigin.Native) FilePath = path;
        else SourcePath = path;
        ImportReport = importReport;
        History = new HistoryStack(doc);
        History.Changed += (_, _) => { ClampActivePage(); PruneSelection(); TextEditor.Validate(this); EditorActions.ApplyGrowToFit(this); OnChanged(); };
        if (doc.Pages.Count == 0) doc.AddPage();
    }

    public Publication Document { get; }
    public HistoryStack History { get; }
    public DocumentOrigin Origin { get; private set; }
    /// <summary>The .mtp file Save writes to; null until the publication has been saved in Microtay.</summary>
    public string? FilePath { get; private set; }
    /// <summary>For an imported publication: the .pub it came from. Never written to.</summary>
    public string? SourcePath { get; }
    public PubImportReport? ImportReport { get; }
    public ViewOptions View { get; } = new();
    public EditorTool Tool { get; set; }
    /// <summary>Preset used when Tool is Shape (OOXML preset name).</summary>
    public string ShapePreset { get; set; } = "rect";
    /// <summary>A number that tells untitled windows apart ("פרסום1", "פרסום2").</summary>
    public int UntitledNumber { get; init; } = 1;

    public bool IsDirty => History.Version != savedVersion;
    public string DisplayName => FilePath is not null ? Path.GetFileNameWithoutExtension(FilePath)
        : RecoveredFrom is { } r ? $"{r.DisplayName} (משוחזר)"
        : SourcePath is not null ? Path.GetFileName(SourcePath) : $"פרסום{UntitledNumber}";
    /// <summary>Set for a publication opened from an AutoRecover copy.</summary>
    public RecoveryInfo? RecoveredFrom { get; init; }

    /// <summary>Marks the publication as having unsaved changes (a recovered copy).</summary>
    public void MarkUnsaved() { savedVersion = -1; OnChanged(); }

    public void MarkSaved(string path)
    {
        FilePath = path;
        Origin = DocumentOrigin.Native;
        savedVersion = History.Version;
        OnChanged();
    }

    /// <summary>Raised after any change to the document, selection, page or view.</summary>
    public event EventHandler? Changed;
    public void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    // ---- pages ----
    public int ActivePageIndex
    {
        get => activePage;
        set
        {
            var v = Math.Clamp(value, 0, Document.Pages.Count - 1);
            if (v == activePage) return;
            activePage = v;
            selection.Clear();
            TextEdit = null;
            OnChanged();
        }
    }
    public Page ActivePage => Document.Pages[activePage];

    // ---- master view ----
    /// <summary>
    /// Master view (View → Master Page): the canvas shows and edits the master page of the active page instead of
    /// the page. Turning it on or off ends text editing and clears the selection.
    /// </summary>
    public bool EditingMaster
    {
        get => editingMaster && ActiveMaster is not null;
        set
        {
            if (value == editingMaster) return;
            editingMaster = value;
            selection.Clear();
            TextEdit = null;
            OnChanged();
        }
    }
    bool editingMaster;
    /// <summary>The master page of the active page, if it has one.</summary>
    public MasterPage? ActiveMaster => Document.MasterFor(ActivePage);
    /// <summary>What new objects go on and what clicks select: the active page, or its master in master view.</summary>
    public PageBase ActiveSurface => EditingMaster ? ActiveMaster! : ActivePage;
    void ClampActivePage() => activePage = Math.Clamp(activePage, 0, Document.Pages.Count - 1);

    // ---- selection ----
    public IReadOnlyList<ObjectId> Selection => selection;
    public bool HasSelection => selection.Count > 0;

    /// <summary>The selected shapes that still exist, in z-order of their owner list.</summary>
    public IReadOnlyList<Shape> SelectedShapes =>
        selection.Select(id => Document.FindShape(id)).Where(h => h is not null).Select(h => h!.Value.Shape).ToList();

    public void Select(IEnumerable<ObjectId> ids)
    {
        selection.Clear();
        selection.AddRange(ids.Distinct());
        if (CroppingPicture is { } crop && !selection.Contains(crop)) CroppingPicture = null;
        // Selecting anything other than the shape being edited ends text editing.
        if (TextEdit is { } e && (selection.Count != 1 || selection[0] != e.HostId)) TextEdit = null;
        if (tableSelection is { } ts && (selection.Count != 1 || selection[0] != ts.TableId)) tableSelection = null;
        OnChanged();
    }
    public void Select(ObjectId id) => Select([id]);
    public void ClearSelection() { TextEdit = null; tableSelection = null; CroppingPicture = null; if (selection.Count == 0) return; selection.Clear(); OnChanged(); }

    // ---- text editing ----
    /// <summary>In-place text editing state; null when not editing text.</summary>
    public TextEditState? TextEdit { get; private set; }
    internal void SetTextEdit(TextEditState? state) { TextEdit = state; OnChanged(); }
    /// <summary>Format Painter: formats picked up, waiting to be applied to the next text or object selected.</summary>
    public PainterFormat? FormatPainter { get; set; }
    /// <summary>The last find or replace, for Find Next (F3) and to fill the dialog again.</summary>
    public FindOptions? LastFind { get; set; }
    /// <summary>Crop mode: the picture whose handles crop instead of resize (and which pans its picture when dragged).</summary>
    public ObjectId? CroppingPicture { get; set; }
    /// <summary>Create Link: the text box whose text the next text box clicked continues (Tool is LinkText).</summary>
    public ObjectId? LinkSource { get; set; }
    /// <summary>A short note for the canvas (e.g. why a link could not be made); cleared by the next selection change.</summary>
    public string? Notice { get; set; }

    /// <summary>Selected range of table cells (for merging, alignment, fill); null when none.</summary>
    public TableCellSelection? TableSelection { get => tableSelection; set { if (tableSelection == value) return; tableSelection = value; OnChanged(); } }
    TableCellSelection? tableSelection;
    /// <summary>Where laid-out text is; set by the UI (the renderer implements it). Needed for clicks, Up/Down and Home/End.</summary>
    public ITextGeometry? TextGeometry { get; set; }
    public void ToggleSelection(ObjectId id)
    {
        if (!selection.Remove(id)) selection.Add(id);
        OnChanged();
    }
    void PruneSelection() => selection.RemoveAll(id => Document.FindShape(id) is null);

    /// <summary>The shapes that are visible and editable with the active page: the page's own shapes and the scratch area.</summary>
    public IEnumerable<(Shape Shape, IList<Shape> Owner)> EditableShapes(int pageIndex) =>
        (EditingMaster && pageIndex == activePage ? ActiveMaster!.Shapes : Document.Pages[pageIndex].Shapes).Select(s => (s, (IList<Shape>)(EditingMaster && pageIndex == activePage ? ActiveMaster!.Shapes : Document.Pages[pageIndex].Shapes)))
            .Concat(View.ShowScratchArea ? Document.ScratchArea.Select(s => (s, (IList<Shape>)Document.ScratchArea)) : []);

    /// <summary>Stories of the selected shapes (for text formatting applied to whole frames).</summary>
    public IReadOnlyList<ObjectId> SelectedStories =>
        SelectedShapes.SelectMany(ShapeOps.StoryIds).Distinct().ToList();

    public void Execute(IDocumentCommand command) => History.Execute(command);

    /// <summary>
    /// The area inside a page's margins, in page coordinates. "Inside" is the margin at the binding: on a spread the
    /// edge next to the other page; on a single page, the right edge for right-to-left binding (Hebrew), else the left.
    /// </summary>
    public EmuRect MarginBox(int pageIndex)
    {
        var m = Document.Pages[pageIndex].Margins;
        var spread = CanvasLayout.SpreadPages(pageIndex, Document.Pages.Count, View.TwoPageSpread, Document.Binding);
        bool bindingOnLeft = spread.Count == 2 ? spread[1] == pageIndex : Document.Binding == Binding.LeftToRight;
        var (left, right) = bindingOnLeft ? (m.Inside, m.Outside) : (m.Outside, m.Inside);
        var size = Document.PageSetup;
        return new EmuRect(left, m.Top, size.Width - left - right, size.Height - m.Top - m.Bottom);
    }
}
