using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Microtay.Editor;

namespace Microtay.App;

/// <summary>Dialogs and services for the editor (<see cref="IEditorHost"/>), all right-to-left.</summary>
sealed class WpfHost(Window owner) : IEditorHost
{
    const MessageBoxOptions Rtl = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    public string? PickFileToOpen(string title, string filter)
    {
        var d = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        return d.ShowDialog(owner) == true ? d.FileName : null;
    }

    public string? PickFileToSave(string title, string filter, string suggestedName)
    {
        // OverwritePrompt: replacing an existing file always needs the user's explicit confirmation.
        var d = new SaveFileDialog { Title = title, Filter = filter, FileName = suggestedName, OverwritePrompt = true, AddExtension = true };
        return d.ShowDialog(owner) == true ? d.FileName : null;
    }

    /// <summary>Set in the unattended smoke test (<see cref="SmokeTest"/>): dialogs are logged, not shown; questions are cancelled.</summary>
    public static List<string>? Unattended { get; set; }

    public bool? Ask(string title, string message) => Unattended is { } log ? Log(log, "ask", title, message, null) :
        MessageBox.Show(owner, message, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel, Rtl) switch
        {
            MessageBoxResult.Yes => true,
            MessageBoxResult.No => false,
            _ => null,
        };

    static bool? Log(List<string> log, string kind, string title, string message, bool? answer)
    {
        log.Add($"[{kind}] {title}: {message.Replace('\n', ' ')}");
        return answer;
    }

    public void ShowMessage(string title, string message, bool isError = false)
    {
        if (Unattended is { } log) { Log(log, isError ? "error" : "message", title, message, null); return; }
        MessageBox.Show(owner, message, title, MessageBoxButton.OK, isError ? MessageBoxImage.Error : MessageBoxImage.Information, MessageBoxResult.OK, Rtl);
    }

    public string? Prompt(string title, string label, string initial) => Dialogs.Prompt(owner, title, label, initial);

    public (int Width, int Height, double DpiX, double DpiY)? ProbeImage(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            // The page renderer decodes with Skia: only accept what it can draw too.
            using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(bytes));
            if (codec is null) return null;
            double dx = frame.DpiX > 1 ? frame.DpiX : 96, dy = frame.DpiY > 1 ? frame.DpiY : 96;
            return (frame.PixelWidth, frame.PixelHeight, dx, dy);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    public void ShowImportReport(EditorSession session)
    {
        if (Unattended is { } log) { foreach (var line in session.ImportReport?.SummaryLines() ?? []) log.Add("[import] " + line); return; }
        Dialogs.ImportReport(owner, session);
    }

    public string? GetClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (System.Runtime.InteropServices.ExternalException) { return null; } // clipboard held by another program
    }

    public void SetClipboardText(string text)
    {
        // Paragraph breaks become Windows line ends; line breaks inside a paragraph too, so other programs see them.
        var t = text.Replace("\n", "\r\n").Replace("\u2028", "\r\n");
        try { Clipboard.SetText(t); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }

    public FormResult? ShowForm(string title, IReadOnlyList<FormField> fields, IReadOnlyList<FormButton>? buttons = null) =>
        Dialogs.Form(owner, title, fields, buttons ?? [FormExtensions.Ok]);

    public string? ReadTextFile(string path)
    {
        try
        {
            // UTF-8 (with or without BOM) or UTF-16 with BOM; otherwise Windows-1255, the Hebrew code page of older files.
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 2 && (bytes[0] == 0xFF && bytes[1] == 0xFE || bytes[0] == 0xFE && bytes[1] == 0xFF)) return System.Text.Encoding.Unicode.GetString(bytes);
            try { return new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF'); }
            catch (System.Text.DecoderFallbackException)
            {
                System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
                return System.Text.Encoding.GetEncoding(1255).GetString(bytes);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowMessage("הוספת קובץ", e.Message, isError: true); return null; }
    }
}

static class Dialogs
{
    static Window Make(Window owner, string title, double width) => new()
    {
        Title = title, Owner = owner, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
        WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
        FlowDirection = FlowDirection.RightToLeft, FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
    };

    static StackPanel Buttons(Window w, string okText = "אישור")
    {
        var ok = new Button { Content = okText, IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 3, 10, 3) };
        ok.Click += (_, _) => w.DialogResult = true;
        var cancel = new Button { Content = "ביטול", IsCancel = true, MinWidth = 80, Padding = new Thickness(10, 3, 10, 3) };
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        p.Children.Add(ok); p.Children.Add(cancel);
        return p;
    }

    /// <summary>A dialog built from field descriptions: a two-column grid of labels and inputs, then the buttons.</summary>
    public static FormResult? Form(Window owner, string title, IReadOnlyList<FormField> fields, IReadOnlyList<FormButton> buttons)
    {
        var w = Make(owner, title, 460);
        var grid = new Grid { Margin = new Thickness(16, 16, 16, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var readers = new Dictionary<string, Func<string>>();
        Control? first = null;
        foreach (var f in fields)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int row = grid.RowDefinitions.Count - 1;
            if (f.Kind == FieldKind.Label)
            {
                var note = new TextBlock { Text = f.Label, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(note, row); Grid.SetColumnSpan(note, 2); grid.Children.Add(note);
                continue;
            }
            Control input;
            switch (f.Kind)
            {
                case FieldKind.Check:
                    var check = new CheckBox { Content = f.Label, IsChecked = f.Value == "true", Margin = new Thickness(0, 4, 0, 4) };
                    readers[f.Key] = () => check.IsChecked == true ? "true" : "false";
                    Grid.SetColumnSpan(check, 2);
                    input = check;
                    break;
                case FieldKind.Choice:
                    var combo = new ComboBox { IsEditable = f.Editable, Margin = new Thickness(0, 3, 0, 3), DisplayMemberPath = "Label" };
                    foreach (var c in f.Choices ?? []) combo.Items.Add(c);
                    combo.SelectedItem = (f.Choices ?? []).FirstOrDefault(c => c.Arg == f.Value);
                    if (f.Editable && combo.SelectedItem is null) combo.Text = f.Value;
                    readers[f.Key] = () => combo.SelectedItem is Microtay.Editor.Commands.UiChoice ch && (!f.Editable || ch.Label == combo.Text) ? ch.Arg
                        : f.Editable ? combo.Text : f.Value;
                    input = combo;
                    break;
                default:
                    var box = new TextBox { Text = f.Value, Margin = new Thickness(0, 3, 0, 3) };
                    if (f.Kind == FieldKind.MultilineText) { box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.Height = 90; box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
                    if (f.Kind == FieldKind.Number) { box.FlowDirection = FlowDirection.LeftToRight; box.TextAlignment = TextAlignment.Right; }
                    readers[f.Key] = () => f.Kind == FieldKind.Number ? box.Text.Trim().Replace(',', '.') : box.Text.Replace("\r\n", "\n");
                    input = box;
                    break;
            }
            first ??= input;
            if (f.Kind != FieldKind.Check)
            {
                // The margin's "right" side is the label's far side in this right-to-left window: space before the input.
                var label = new TextBlock { Text = f.Label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
                Grid.SetRow(label, row); grid.Children.Add(label);
                Grid.SetColumn(input, 1);
            }
            Grid.SetRow(input, row);
            grid.Children.Add(input);
        }
        string? pressed = null;
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(16, 12, 16, 16) };
        for (int i = 0; i < buttons.Count; i++)
        {
            var b = buttons[i];
            var btn = new Button { Content = b.Label, IsDefault = i == 0, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 3, 10, 3) };
            btn.Click += (_, _) =>
            {
                // Numbers are checked before the dialog closes.
                // A number left empty where the selection had mixed values (shown empty) stays unchanged.
                foreach (var f in fields.Where(x => x.Kind == FieldKind.Number && !(x.Value.Length == 0 && readers[x.Key]().Length == 0)))
                    if (!double.TryParse(readers[f.Key](), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || v < f.Min || v > f.Max)
                    {
                        MessageBox.Show(w, $"\"{f.Label}\": יש לכתוב מספר בין {FormField.Fmt(f.Min)} ל-{FormField.Fmt(f.Max)}.", title, MessageBoxButton.OK, MessageBoxImage.Warning,
                            MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                        return;
                    }
                pressed = b.Id;
                w.DialogResult = true;
            };
            bar.Children.Add(btn);
        }
        bar.Children.Add(new Button { Content = "ביטול", IsCancel = true, MinWidth = 80, Padding = new Thickness(10, 3, 10, 3) });
        var root = new StackPanel();
        root.Children.Add(grid);
        root.Children.Add(bar);
        w.Content = new ScrollViewer { Content = root, MaxHeight = 720, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        w.Loaded += (_, _) => first?.Focus();
        if (w.ShowDialog() != true || pressed is null) return null;
        return new FormResult(pressed, readers.ToDictionary(kv => kv.Key, kv => kv.Value()));
    }

    public static string? Prompt(Window owner, string title, string label, string initial)
    {
        var w = Make(owner, title, 380);
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 0) };
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(box);
        root.Children.Add(Buttons(w));
        w.Content = root;
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return w.ShowDialog() == true ? box.Text : null;
    }

    /// <summary>The compatibility report of an imported .pub: what came in, what did not, and why (ADR-0004).</summary>
    public static void ImportReport(Window owner, EditorSession session)
    {
        var r = session.ImportReport;
        if (r is null) return;
        var w = Make(owner, "דוח תאימות - ייבוא Publisher", 560);
        var root = new StackPanel { Margin = new Thickness(16) };
        void Line(string text, bool bold = false, Brush? color = null) =>
            root.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = color ?? Brushes.Black, Margin = new Thickness(0, 2, 0, 2) });
        Line($"הקובץ: {Path.GetFileName(session.SourcePath)}", true);
        Line("הקובץ המקורי לא שונה ולא יישמר מעליו. השמירה נעשית לקובץ ‎.mtp‎ חדש, והבתים המקוריים נשמרים בתוכו.");
        foreach (var x in r.SummaryLines()) Line(x);
        if (r.Warnings.Count > 0)
        {
            Line("אזהרות", true, Brushes.DarkOrange);
            foreach (var x in r.Warnings) Line("• " + x);
        }
        if (r.Approximated.Count > 0)
        {
            Line("יובא בקירוב (נראה שונה מעט מ-Publisher):", true, Brushes.DarkGoldenrod);
            foreach (var (what, n) in r.Approximated.OrderByDescending(kv => kv.Value))
                Line($"• {what} ×{n}");
        }
        if (r.NotImported.Count > 0)
        {
            Line("לא יובא עדיין (מופיע בקובץ המקורי ונשמר בו):", true, Brushes.DarkRed);
            foreach (var (op, n) in r.NotImported.OrderByDescending(kv => kv.Value))
                Line($"• {Microtay.IO.Pub.PubImportReport.Describe(op)} ×{n}");
        }
        var close = new Button { Content = "סגירה", IsDefault = true, IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(10, 3, 10, 3) };
        close.Click += (_, _) => w.Close();
        root.Children.Add(close);
        w.Content = new ScrollViewer { Content = root, MaxHeight = 640, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        w.ShowDialog();
    }

}

/// <summary>Converts the Skia-drawn icon set to WPF image sources (cached per key and size).</summary>
static class IconSource
{
    static readonly Dictionary<(string, int), ImageSource> cache = new();

    public static ImageSource? Get(string? key, int size)
    {
        if (key is null) return null;
        if (cache.TryGetValue((key, size), out var s)) return s;
        // Rendered at 2x for high-DPI screens; WPF scales it to the requested size.
        using var bmp = Microtay.Rendering.Icons.Render(key, size * 2);
        var wb = new WriteableBitmap(bmp.Width, bmp.Height, 192, 192, PixelFormats.Pbgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, bmp.Width, bmp.Height), bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
        wb.Freeze();
        return cache[(key, size)] = wb;
    }

    public static BitmapSource ToBitmapSource(SkiaSharp.SKBitmap bmp)
    {
        var wb = new WriteableBitmap(bmp.Width, bmp.Height, 96, 96, PixelFormats.Pbgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, bmp.Width, bmp.Height), bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
        wb.Freeze();
        return wb;
    }
}
