using Microtay.Document;
using Microtay.Editor;

namespace Microtay.Tests;

/// <summary>Scripted dialogs for editor tests.</summary>
sealed class FakeHost : IEditorHost
{
    public Queue<string?> OpenPaths { get; } = new();
    public Queue<string?> SavePaths { get; } = new();
    public Queue<bool?> Answers { get; } = new();
    public Queue<string?> Prompts { get; } = new();
    public List<string> Messages { get; } = new();
    public int ReportsShown { get; private set; }
    public string? LastSaveSuggestion { get; private set; }

    public string? PickFileToOpen(string title, string filter) => OpenPaths.Dequeue();
    public string? PickFileToSave(string title, string filter, string suggestedName) { LastSaveSuggestion = suggestedName; return SavePaths.Dequeue(); }
    public bool? Ask(string title, string message) { Messages.Add(message); return Answers.Dequeue(); }
    public void ShowMessage(string title, string message, bool isError = false) => Messages.Add(message);
    public string? Prompt(string title, string label, string initial) => Prompts.Dequeue();
    public (int Width, int Height, double DpiX, double DpiY)? ProbeImage(byte[] bytes) => bytes.Length > 0 ? (200, 100, 96, 96) : null;
    public void ShowImportReport(EditorSession session) => ReportsShown++;
    public string? Clipboard { get; set; }
    public string? GetClipboardText() => Clipboard;
    public void SetClipboardText(string text) => Clipboard = text;

    /// <summary>Scripted dialogs: each entry gets the fields shown and returns the result (null = cancel).</summary>
    public Queue<Func<IReadOnlyList<FormField>, FormResult?>> Forms { get; } = new();
    public List<(string Title, IReadOnlyList<FormField> Fields)> FormsShown { get; } = new();
    public FormResult? ShowForm(string title, IReadOnlyList<FormField> fields, IReadOnlyList<FormButton>? buttons = null)
    {
        FormsShown.Add((title, fields));
        return Forms.Dequeue()(fields);
    }

    /// <summary>A form answer: the fields' own values with some changed, and the button pressed.</summary>
    public void Answer(string button = "ok", params (string Key, string Value)[] changes) => Forms.Enqueue(fields =>
    {
        var values = fields.Where(f => f.Key.Length > 0).ToDictionary(f => f.Key, f => f.Value);
        foreach (var (k, v) in changes) values[k] = v;
        return new FormResult(button, values);
    });

    public Dictionary<string, string> Files { get; } = new();
    public string? ReadTextFile(string path) => Files.TryGetValue(path, out var t) ? t : null;
}

static class Ed
{
    public static EmuRect Cm(double x, double y, double w, double h) =>
        new(Emu.FromCentimeters(x), Emu.FromCentimeters(y), Emu.FromCentimeters(w), Emu.FromCentimeters(h));

    /// <summary>A new A4 session at 100 % zoom with the page at a known place, plus an interaction bound to it.</summary>
    public static (EditorSession S, CanvasInteraction I, PagePlacement P) Session()
    {
        var doc = new Publication();
        doc.AddPage();
        var s = new EditorSession(doc, DocumentOrigin.New);
        var layout = CanvasLayout.For(s);
        var i = new CanvasInteraction(s) { Layout = layout, Transform = new ViewTransform(ViewTransform.ScaleFor(1), 0, 0) };
        return (s, i, layout.Pages[0]);
    }

    public static (Emu, Emu) At(PagePlacement p, double xCm, double yCm) =>
        (p.X + Emu.FromCentimeters(xCm), p.Y + Emu.FromCentimeters(yCm));

    public static void Drag(CanvasInteraction i, PagePlacement p, (double X, double Y) from, (double X, double Y) to, PointerModifiers mods = PointerModifiers.None, int steps = 5)
    {
        var (x0, y0) = At(p, from.X, from.Y);
        i.PointerDown(x0, y0, mods);
        for (int k = 1; k <= steps; k++)
        {
            var (x, y) = At(p, from.X + (to.X - from.X) * k / steps, from.Y + (to.Y - from.Y) * k / steps);
            i.PointerMove(x, y, mods);
        }
        var (x1, y1) = At(p, to.X, to.Y);
        i.PointerUp(x1, y1, mods);
    }
}
