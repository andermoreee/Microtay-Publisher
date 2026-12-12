using Microtay.Editor.Commands;

namespace Microtay.Editor;

public enum FieldKind { Text, MultilineText, Number, Choice, Check, Label }

/// <summary>
/// One field of a dialog built by the UI from a description (font, paragraph, find and replace ...). Values travel
/// as strings: numbers in invariant culture, checks as "true"/"false", choices as the choice's Arg.
/// </summary>
public sealed record FormField(string Key, string Label, FieldKind Kind, string Value = "")
{
    public IReadOnlyList<UiChoice>? Choices { get; init; }
    /// <summary>For choices: the user may also type a value that is not in the list (e.g. a font name).</summary>
    public bool Editable { get; init; }
    public double Min { get; init; } = double.MinValue;
    public double Max { get; init; } = double.MaxValue;

    public static FormField Text(string key, string label, string value = "") => new(key, label, FieldKind.Text, value);
    public static FormField Number(string key, string label, double value, double min, double max) =>
        new(key, label, FieldKind.Number, Fmt(value)) { Min = min, Max = max };
    public static FormField Check(string key, string label, bool value) => new(key, label, FieldKind.Check, value ? "true" : "false");
    public static FormField Choice(string key, string label, string value, IReadOnlyList<UiChoice> choices, bool editable = false) =>
        new(key, label, FieldKind.Choice, value) { Choices = choices, Editable = editable };
    public static FormField Note(string text) => new("", text, FieldKind.Label);

    public static string Fmt(double v) => Math.Round(v, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A button of a dialog besides Cancel. The first one is the default.</summary>
public sealed record FormButton(string Id, string Label);

/// <summary>What the user did: the button pressed and every field's value.</summary>
public sealed record FormResult(string Button, IReadOnlyDictionary<string, string> Values)
{
    public string Get(string key) => Values.TryGetValue(key, out var v) ? v : "";
    public bool Check(string key) => Get(key) == "true";
    public double? Number(string key) =>
        double.TryParse(Get(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
}

public static class FormExtensions
{
    public static readonly FormButton Ok = new("ok", "אישור");

    /// <summary>
    /// The fields whose value the user changed. Dialogs apply only these, so a value that was mixed in the
    /// selection (shown empty) is not forced onto all of it.
    /// </summary>
    public static IReadOnlySet<string> Changed(this FormResult r, IReadOnlyList<FormField> fields) =>
        fields.Where(f => f.Kind != FieldKind.Label && r.Values.TryGetValue(f.Key, out var v) && v != f.Value).Select(f => f.Key).ToHashSet();
}
