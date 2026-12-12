namespace Microtay.Editor.Commands;

public enum ControlKind { Button, ToggleButton, CheckBox, Gallery, ComboBox, Menu }

/// <summary>One choice of a gallery, menu or combo box. Arg is passed to the command's Execute.</summary>
public sealed record UiChoice(string Arg, string Label, string? Icon = null);

/// <summary>
/// A user command: what a ribbon control, menu item or shortcut does. The ribbon is built only from these, so a
/// control can't exist without a command. A command without Execute is "not implemented yet": the UI shows it
/// disabled with <see cref="PlannedFor"/> in its tooltip (brief: no buttons that do nothing).
/// </summary>
public sealed class UiCommand
{
    /// <summary>Publisher's control id where one exists (docs/publisher_controls_m365.csv), else a Microtay id.</summary>
    public required string Id { get; init; }
    public required string Label { get; init; }
    public ControlKind Kind { get; init; } = ControlKind.Button;
    public string? Description { get; init; }
    /// <summary>WPF key gesture, e.g. "Ctrl+Shift+N".</summary>
    public string? Shortcut { get; init; }
    /// <summary>Shortcut as shown to the user, when it differs from <see cref="Shortcut"/> (e.g. "Ctrl+Shift+&gt;").</summary>
    public string? ShortcutText { get; init; }
    public string? KeyTip { get; init; }
    /// <summary>Icon key in the app's own icon set (no Microsoft artwork, decision D9).</summary>
    public string? Icon { get; init; }
    public Func<EditorApp, bool>? CanExecute { get; init; }
    public Action<EditorApp, string?>? Execute { get; init; }
    public Func<EditorApp, bool>? IsChecked { get; init; }
    public Func<EditorApp, IReadOnlyList<UiChoice>>? Choices { get; init; }
    /// <summary>Text shown in a combo box (current font, size, zoom ...).</summary>
    public Func<EditorApp, string?>? CurrentValue { get; init; }
    /// <summary>For commands not implemented yet: when they are planned, e.g. "שלב 4".</summary>
    public string? PlannedFor { get; init; }

    public bool Implemented => Execute is not null;
    public bool IsEnabled(EditorApp app) => Implemented && (CanExecute?.Invoke(app) ?? true);
    public string DisplayShortcut => ShortcutText ?? Shortcut ?? "";

    /// <summary>Tooltip text: description, shortcut, or why the command is unavailable.</summary>
    public string ScreenTip =>
        !Implemented ? $"{Label}\nעדיין לא מומש{(PlannedFor is null ? "" : $" (מתוכנן ל{PlannedFor})")}."
        : Description is null ? (Shortcut is null ? Label : $"{Label} ({DisplayShortcut})")
        : $"{Label}{(Shortcut is null ? "" : $" ({DisplayShortcut})")}\n{Description}";

    /// <summary>Runs the command if it is enabled. Returns true if it ran.</summary>
    public bool Run(EditorApp app, string? arg = null)
    {
        if (!IsEnabled(app)) return false;
        Execute!(app, arg);
        app.Session.OnChanged();
        return true;
    }
}

public sealed class CommandRegistry
{
    readonly Dictionary<string, UiCommand> commands = new(StringComparer.Ordinal);
    public IEnumerable<UiCommand> All => commands.Values;
    public UiCommand this[string id] => commands.TryGetValue(id, out var c) ? c : throw new KeyNotFoundException($"command '{id}' is not registered");
    public bool Contains(string id) => commands.ContainsKey(id);

    public void Add(UiCommand c)
    {
        if (!commands.TryAdd(c.Id, c)) throw new InvalidOperationException($"command '{c.Id}' registered twice");
    }

    /// <summary>Shortcut gesture → command, for the window's key bindings.</summary>
    public IReadOnlyDictionary<string, UiCommand> Shortcuts =>
        commands.Values.Where(c => c.Shortcut is not null && c.Implemented).ToDictionary(c => c.Shortcut!, StringComparer.OrdinalIgnoreCase);
}
