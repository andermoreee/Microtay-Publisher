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

    public bool? Ask(string title, string message) =>
        MessageBox.Show(owner, message, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel, Rtl) switch
        {
            MessageBoxResult.Yes => true,
            MessageBoxResult.No => false,
            _ => null,
        };

    public void ShowMessage(string title, string message, bool isError = false) =>
        MessageBox.Show(owner, message, title, MessageBoxButton.OK, isError ? MessageBoxImage.Error : MessageBoxImage.Information, MessageBoxResult.OK, Rtl);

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

    public void ShowImportReport(EditorSession session) => Dialogs.ImportReport(owner, session);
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

    /// <summary>Plain text editing of a story until in-place editing arrives (Phase 4). Returns the new text or null.</summary>
    public static string? EditText(Window owner, string initial, bool rtl, string fontFamily)
    {
        var w = Make(owner, "עריכת טקסט", 560);
        w.SizeToContent = SizeToContent.Manual; w.Height = 420; w.ResizeMode = ResizeMode.CanResizeWithGrip;
        var box = new TextBox
        {
            Text = initial, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            FontFamily = new FontFamily(fontFamily + ", David, Arial"), FontSize = 15,
        };
        var note = new TextBlock
        {
            Text = "שורה חדשה (Enter) פותחת פסקה חדשה. העיצוב של פסקאות שלא שונו נשמר. עריכה ישירות על העמוד תתווסף בשלב 4.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 6),
        };
        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(note, Dock.Top);
        var buttons = Buttons(w);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(note); root.Children.Add(buttons); root.Children.Add(box);
        w.Content = root;
        w.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
        return w.ShowDialog() == true ? box.Text.Replace("\r\n", "\n") : null;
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
        Line($"עמודים: {r.Pages}   תיבות טקסט: {r.TextFrames}   תווים: {r.Characters:N0}");
        if (r.Warnings.Count > 0)
        {
            Line("אזהרות", true, Brushes.DarkOrange);
            foreach (var x in r.Warnings) Line("• " + x);
        }
        if (r.NotImported.Count > 0)
        {
            Line("לא יובא עדיין (מופיע בקובץ המקורי ונשמר בו):", true, Brushes.DarkRed);
            foreach (var (op, n) in r.NotImported.OrderByDescending(kv => kv.Value))
                Line($"• {Describe(op)} ×{n}");
        }
        var close = new Button { Content = "סגירה", IsDefault = true, IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(10, 3, 10, 3) };
        close.Click += (_, _) => w.Close();
        root.Children.Add(close);
        w.Content = new ScrollViewer { Content = root, MaxHeight = 640, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        w.ShowDialog();
    }

    static string Describe(string op) => op switch
    {
        "drawGraphicObject" => "תמונות",
        "drawPolygon" or "drawPath" or "drawRectangle" or "drawEllipse" or "drawPolyline" => $"צורות ({op})",
        "startTableObject" or "openTableRow" or "openTableCell" => $"טבלאות ({op})",
        "setStyle" => "סגנונות מילוי וקו",
        "startLayer" or "startMasterPage" => $"עמודי מאסטר ושכבות ({op})",
        _ => op,
    };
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
