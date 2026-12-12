using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Fluent;
using Microtay.Document;
using Microtay.Editor;
using Microtay.Editor.Commands;
using Microtay.History;
using Microtay.Rendering;
using Button = Fluent.Button;
using Image = System.Windows.Controls.Image;
using TextBox = System.Windows.Controls.TextBox;
using ToolTipService = System.Windows.Controls.ToolTipService;

namespace Microtay.App;

public partial class MainWindow : RibbonWindow
{
    readonly EditorApp app;
    readonly CommandRegistry registry = StandardCommands.Create();
    readonly RibbonBuilder ribbon;
    readonly CanvasView canvas = new();
    readonly List<(KeyGesture Gesture, UiCommand Command)> shortcuts = new();
    readonly DispatcherTimer autoSaveTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    /// <summary>The editor application behind this window.</summary>
    public EditorApp Editor => app;
    readonly AppSettings settings;
    /// <summary>Used by the smoke test so that it leaves no settings or recent files behind.</summary>
    public static AppSettings? SettingsOverride { get; set; }
    public int CommandCount => registry.All.Count();
    readonly DispatcherTimer thumbnailTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    EditorSession? boundSession;
    long thumbnailsVersion = -1;
    bool refreshing;

    public MainWindow()
    {
        InitializeComponent();
        app = new EditorApp(new WpfHost(this)) { PdfExporter = ExportPdf, ImageExporter = ExportImage };
        app.Printer = a => Printing.Print(a, this);
        Catalogs.Fonts = InstalledFonts();
        ribbon = new RibbonBuilder(() => app, registry, Run);
        ribbon.Build(Ribbon);
        BuildQuickAccess();
        BuildBackstage();
        BuildShortcuts();

        CanvasHost.Content = canvas;
        canvas.Changed += Refresh;
        app.SessionChanged += (_, _) => BindSession();
        PageList.SelectionChanged += OnPageSelected;
        PageList.ContextMenu = PageContextMenu();
        ZoomSlider.ValueChanged += OnZoomSlider;
        FitPageButton.Click += (_, _) => Run(registry["ZoomOnePage"], null);
        thumbnailTimer.Tick += (_, _) => { thumbnailTimer.Stop(); RebuildThumbnails(); };
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += (_, e) =>
        {
            e.Cancel = !app.ConfirmDiscard();
            if (!e.Cancel) { autoSaveTimer.Stop(); app.Shutdown(); }
        };
        // Settings: %APPDATA%\Microtay, or a Data folder beside the .exe in the portable version.
        settings = SettingsOverride ?? AppSettings.For(AppContext.BaseDirectory);
        app.RecentFiles.AddRange(settings.LoadRecent());
        app.RecentFilesChanged += (_, _) => { settings.SaveRecent(app.RecentFiles); TaskbarJumpList.Update(app.RecentFiles); };
        TaskbarJumpList.Update(app.RecentFiles);
        // AutoRecover: a copy of unsaved work every few minutes, in the user's local app data (never over their file).
        app.EnableRecovery(new AutoRecovery(settings.RecoveryDirectory));
        autoSaveTimer.Tick += (_, _) => { if (app.AutoSaveTick() || app.Recovery?.LastError is not null) Refresh(); };
        autoSaveTimer.Start();
        BindSession();
        Loaded += (_, _) => canvas.FocusCanvas();
    }

    /// <summary>Offers AutoRecover copies left by a session that did not close normally.</summary>
    public void OfferRecovery() => app.OfferRecovery();

    /// <summary>A file named on the command line: Explorer's Open / Open with, a file dropped on the .exe, the jump list.</summary>
    public void OpenFromCommandLine(string path) => app.OpenFromCommandLine(path);

    // ------------------------------------------------------------------ session

    void BindSession()
    {
        if (boundSession is not null) boundSession.Changed -= OnSessionChanged;
        boundSession = app.Session;
        boundSession.Changed += OnSessionChanged;
        canvas.Bind(boundSession);
        thumbnailsVersion = -1;
        RebuildThumbnails();
        Refresh();
    }

    void OnSessionChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>Brings every view in line with the session: ribbon state, canvas, page list, status bar, title.</summary>
    void Refresh()
    {
        if (refreshing) return;
        refreshing = true;
        try
        {
            var s = app.Session;
            ribbon.Refresh();
            canvas.Redraw();
            NavigatorPane.Visibility = s.View.ShowPageNavigation ? Visibility.Visible : Visibility.Collapsed;
            if (s.History.Version != thumbnailsVersion || PageList.Items.Count != s.Document.Pages.Count)
            {
                thumbnailTimer.Stop();
                thumbnailTimer.Start();
            }
            if (PageList.SelectedIndex != s.ActivePageIndex && s.ActivePageIndex < PageList.Items.Count) PageList.SelectedIndex = s.ActivePageIndex;
            UpdateStatus();
            Title = $"{s.DisplayName}{(s.IsDirty ? " *" : "")} - המוציא לאור של מיקרוטיי";
        }
        finally { refreshing = false; }
    }

    void Run(UiCommand c, string? arg)
    {
        if (Ribbon.Menu is Backstage { IsOpen: true } backstage) backstage.IsOpen = false;
        c.Run(app, arg);
        Refresh();
        canvas.FocusCanvas();
    }

    // ------------------------------------------------------------------ ribbon extras

    void BuildQuickAccess()
    {
        foreach (var id in RibbonLayout.QuickAccess)
        {
            var target = ribbon.Control(registry[id], ItemSize.Small);
            Ribbon.QuickAccessItems.Add(new QuickAccessMenuItem { Target = (Control)target, IsChecked = true, Header = registry[id].Label });
        }
    }

    void BuildBackstage()
    {
        var tabs = new BackstageTabControl();

        // New: blank publications by page size.
        var sizes = new WrapPanel { Margin = new Thickness(24) };
        var newCmd = registry["MtpNewFromSize"];
        foreach (var choice in newCmd.Choices!(app))
        {
            var b = new System.Windows.Controls.Button
            {
                Width = 120, Height = 120, Margin = new Thickness(0, 0, 12, 12), ToolTip = newCmd.ScreenTip,
                Content = new StackPanel
                {
                    Children =
                    {
                        new Image { Source = IconSource.Get("new", 32), Width = 48, Height = 48 },
                        new TextBlock { Text = choice.Label, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0) },
                    },
                },
            };
            b.Click += (_, _) => Run(newCmd, choice.Arg);
            sizes.Children.Add(b);
        }
        tabs.Items.Add(new BackstageTabItem { Header = "חדש", Content = Page("פרסום ריק חדש", sizes) });

        // Open: browse + recent files.
        var open = new StackPanel { Margin = new Thickness(24) };
        var browse = new System.Windows.Controls.Button { Content = "עיון…", Padding = new Thickness(16, 6, 16, 6), HorizontalAlignment = HorizontalAlignment.Left };
        browse.Click += (_, _) => Run(registry["FileOpenUsingBackstage"], null);
        var recent = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        open.Children.Add(browse);
        open.Children.Add(new TextBlock { Text = "קבצים אחרונים", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 4) });
        open.Children.Add(recent);
        var openTab = new BackstageTabItem { Header = "פתיחה", Content = Page("פתיחת פרסום (‎.mtp‎ או ‎.pub‎)", open) };
        openTab.GotFocus += (_, _) => FillRecent(recent);
        tabs.SelectionChanged += (_, _) => { if (tabs.SelectedItem == openTab) FillRecent(recent); };
        tabs.Items.Add(openTab);

        var commandButtons = new List<(Button Button, UiCommand Command)>();
        foreach (var id in new[] { "FileSave", "FileSaveAs", "MtpExportPdf", "MtpExportImage", "FilePrint", "MtpImportReport" })
        {
            var c = registry[id];
            var b = new Button { Header = c.Label, Icon = IconSource.Get(c.Icon, 16), ToolTip = RibbonBuilder.Tip(c) };
            ToolTipService.SetShowOnDisabled(b, true);
            b.Click += (_, _) => Run(c, null);
            tabs.Items.Add(b);
            b.IsEnabled = c.IsEnabled(app);
            commandButtons.Add((b, c));
        }
        tabs.Items.Add(new BackstageTabItem { Header = "אודות", Content = Page("אודות", About()) });
        var exit = new Button { Header = "יציאה" };
        exit.Click += (_, _) => Close();
        tabs.Items.Add(exit);

        var backstage = new Backstage { Header = "קובץ", Content = tabs };
        backstage.IsOpenChanged += (_, _) =>
        {
            if (!backstage.IsOpen) return;
            foreach (var (b, c) in commandButtons) b.IsEnabled = c.IsEnabled(app);
        };
        Ribbon.Menu = backstage;
    }

    static FrameworkElement Page(string title, UIElement body)
    {
        var p = new DockPanel { Margin = new Thickness(24, 24, 24, 0) };
        var t = new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.Light, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(t, Dock.Top);
        p.Children.Add(t);
        p.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        return p;
    }

    void FillRecent(StackPanel panel)
    {
        panel.Children.Clear();
        if (app.RecentFiles.Count == 0) { panel.Children.Add(new TextBlock { Text = "אין עדיין קבצים אחרונים.", Foreground = Brushes.Gray }); return; }
        foreach (var path in app.RecentFiles)
        {
            var b = new System.Windows.Controls.Button
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(8, 4, 8, 4),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = Path.GetFileName(path), FontWeight = FontWeights.SemiBold },
                        new TextBlock { Text = Path.GetDirectoryName(path), Foreground = Brushes.Gray, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Right },
                    },
                },
            };
            b.Click += (_, _) =>
            {
                if (Ribbon.Menu is Backstage bs) bs.IsOpen = false;
                app.OpenRecent(path);
                FillRecent(panel);
                Refresh();
            };
            panel.Children.Add(b);
        }
    }

    static UIElement About()
    {
        var p = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Right };
        void Line(string text, double size = 13, bool ltr = false) => p.Children.Add(new TextBlock
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            FlowDirection = ltr ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
        });
        var version = typeof(MainWindow).Assembly.GetName().Version;
        Line("המוציא לאור של מיקרוטיי", 18);
        Line($"Microtay's Publisher {version}", 13, ltr: true);
        Line("גרסת פיתוח (שלב 3). פתיחת קובצי ‎.pub‎ חלקית: טקסט ומסגרות טקסט מיובאים; תמונות, צורות וטבלאות מ-Publisher עדיין לא. " +
             "הקובץ המקורי אף פעם לא נכתב מחדש, ודוח תאימות מראה מה לא יובא.");
        Line("רכיבי קוד פתוח: Fluent.Ribbon (MIT), SkiaSharp (MIT), HarfBuzz (MIT), ICU (Unicode License), libmspub ו-librevenge (MPL-2.0), OpenMcdf (MPL-2.0).");
        Line("המוצר אינו קשור ל-Microsoft. Microsoft Publisher הוא סימן מסחרי של Microsoft Corporation.");
        return p;
    }

    void BuildShortcuts()
    {
        var converter = new KeyGestureConverter();
        foreach (var (gesture, command) in registry.Shortcuts)
        {
            try
            {
                if (converter.ConvertFromInvariantString(gesture) is KeyGesture g) shortcuts.Add((g, command));
            }
            catch (Exception e) when (e is NotSupportedException or ArgumentException) { /* shown in the tooltip only */ }
        }
    }

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Text fields (font box, zoom box, dialogs) keep their own editing keys.
        if (Keyboard.FocusedElement is TextBox or System.Windows.Controls.Primitives.TextBoxBase) return;
        foreach (var (g, c) in shortcuts)
        {
            if (!g.Matches(null, e)) continue;
            if (c.IsEnabled(app)) Run(c, null);
            e.Handled = true;
            return;
        }
    }

    // ------------------------------------------------------------------ pages

    void RebuildThumbnails()
    {
        var s = app.Session;
        thumbnailsVersion = s.History.Version;
        using var renderer = new PageRenderer(s.Document);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int width = (int)Math.Round(110 * dpi);
        refreshing = true;
        try
        {
            PageList.Items.Clear();
            for (int i = 0; i < s.Document.Pages.Count; i++)
            {
                var page = s.Document.Pages[i];
                using var bmp = renderer.RenderPage(page, width);
                var item = new StackPanel { Margin = new Thickness(4, 6, 4, 6) };
                item.Children.Add(new Border
                {
                    BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                    Child = new Image { Source = IconSource.ToBitmapSource(bmp), Width = 110, Stretch = Stretch.Uniform },
                });
                item.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(page.Name) ? (i + 1).ToString() : $"{i + 1}  {page.Name}", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
                PageList.Items.Add(new ListBoxItem { Content = item, ToolTip = $"עמוד {i + 1}" });
            }
            PageList.SelectedIndex = s.ActivePageIndex;
        }
        finally { refreshing = false; }
    }

    void OnPageSelected(object sender, SelectionChangedEventArgs e)
    {
        if (refreshing || PageList.SelectedIndex < 0) return;
        app.Session.ActivePageIndex = PageList.SelectedIndex;
        Refresh();
    }

    System.Windows.Controls.ContextMenu PageContextMenu()
    {
        var menu = new System.Windows.Controls.ContextMenu();
        void Item(string id, string? arg, string? label = null)
        {
            var c = registry[id];
            var mi = new System.Windows.Controls.MenuItem { Header = label ?? c.Label, Icon = new Image { Source = IconSource.Get(c.Icon, 16), Width = 16 } };
            mi.Click += (_, _) => Run(c, arg);
            menu.Items.Add(mi);
            menu.Opened += (_, _) => mi.IsEnabled = c.IsEnabled(app);
        }
        Item("PageInsertMenu", "after", "הוספת עמוד אחרי");
        Item("PageInsertMenu", "before", "הוספת עמוד לפני");
        Item("PageDelete", null);
        Item("MovePage", null);
        Item("RenamePagePublisher", null);
        return menu;
    }

    // ------------------------------------------------------------------ status bar

    static double SliderToZoom(double t) => ViewOptions.MinZoom * Math.Pow(ViewOptions.MaxZoom / ViewOptions.MinZoom, t);
    static double ZoomToSlider(double z) => Math.Log(z / ViewOptions.MinZoom) / Math.Log(ViewOptions.MaxZoom / ViewOptions.MinZoom);

    void OnZoomSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (refreshing) return;
        StandardCommands.SetZoom(app.Session, SliderToZoom(e.NewValue));
        Refresh();
    }

    void UpdateStatus()
    {
        var s = app.Session;
        PageText.Text = $"עמוד {s.ActivePageIndex + 1} מתוך {s.Document.Pages.Count}";
        if (s.SelectedShapes.Count > 0)
        {
            var b = EmuRect.Union(s.SelectedShapes.Select(x => x.Bounds));
            // Position as on the ruler: measured from the right edge in right-to-left publications.
            var x = s.Document.DefaultDirection == TextDirection.RightToLeft ? s.Document.PageSetup.Width - b.Right : b.X;
            SelectionText.Text = $"מיקום: {x.ToCentimeters():0.00}, {b.Y.ToCentimeters():0.00} ס\"מ    גודל: {b.Width.ToCentimeters():0.00} × {b.Height.ToCentimeters():0.00} ס\"מ";
        }
        else SelectionText.Text = "";
        var notices = new List<string>();
        if (s.Origin == DocumentOrigin.ImportedPub) notices.Add("יובא מ-Publisher: השמירה תיצור קובץ ‎.mtp‎ חדש");
        if (s.RecoveredFrom is not null) notices.Add("פרסום משוחזר: יש לשמור אותו בשם");
        if (app.Recovery?.LastError is { } err) notices.Add($"השמירה האוטומטית נכשלה: {err}");
        var missing = FontCache.Shared.MissingFonts;
        if (missing.Count > 0) notices.Add($"גופנים חסרים (מוצגים בגופן חלופי): {string.Join(", ", missing.Take(3))}{(missing.Count > 3 ? "…" : "")}");
        NoticeText.Text = string.Join("   |   ", notices);
        ZoomText.Text = $"{Math.Round(s.View.Zoom * 100)}%";
        ZoomSlider.Value = ZoomToSlider(s.View.Zoom);
    }

    // ------------------------------------------------------------------ services

    static IReadOnlyList<string> InstalledFonts()
    {
        var names = SkiaSharp.SKFontManager.Default.FontFamilies.Where(n => !string.IsNullOrWhiteSpace(n) && !n.StartsWith('@'))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCulture).ToList();
        return names.Count > 0 ? names : Catalogs.Fonts;
    }

    static void ExportImage(EditorApp a, int page, string path, int dpi)
    {
        using var renderer = new PageRenderer(a.Session.Document);
        renderer.ExportImage(a.Session.Document.Pages[page], path, dpi);
    }

    static void ExportPdf(EditorApp a, string path)
    {
        // Written to a temporary file first, so a failed export never leaves a damaged PDF in place of an existing one.
        var temp = path + ".tmp";
        try
        {
            using (var renderer = new PageRenderer(a.Session.Document))
            using (var fs = File.Create(temp))
                renderer.ExportPdf(fs, a.Session.DisplayName);
            File.Move(temp, path, overwrite: true); // the save dialog has already confirmed replacing an existing file
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
