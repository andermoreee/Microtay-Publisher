using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microtay.Document;
using Microtay.Editor;
using Microtay.Rendering;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;

namespace Microtay.App;

/// <summary>
/// The page canvas: Skia surface, rulers and scroll bars. All behaviour lives in <see cref="CanvasInteraction"/>
/// and <see cref="CanvasViewport"/>; this control only forwards input and paints.
/// The canvas is a physical page, so it is laid out left-to-right even in the right-to-left window
/// (WPF would otherwise mirror the drawing and the mouse coordinates).
/// </summary>
sealed class CanvasView : Grid
{
    readonly SKElement surface = new() { Focusable = true, FocusVisualStyle = null };
    readonly SKElement hRuler = new() { Height = RulerRenderer.Thickness };
    readonly SKElement vRuler = new() { Width = RulerRenderer.Thickness };
    readonly ScrollBar hScroll = new() { Orientation = Orientation.Horizontal };
    readonly ScrollBar vScroll = new() { Orientation = Orientation.Vertical };
    readonly Border corner = new() { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF3, 0xF3, 0xF3)) };

    EditorSession? session;
    CanvasInteraction? interaction;
    CanvasViewport? viewport;
    PageRenderer? pages;
    CanvasRenderer? renderer;
    bool syncingScroll;

    public CanvasInteraction? Interaction => interaction;
    public CanvasViewport? Viewport => viewport;
    /// <summary>Raised after any pointer or key action that may have changed the document or selection.</summary>
    public event Action? Changed;
    readonly System.Windows.Threading.DispatcherTimer caretTimer = new() { Interval = TimeSpan.FromMilliseconds(530) };

    public CanvasView()
    {
        FlowDirection = FlowDirection.LeftToRight;
        Background = System.Windows.Media.Brushes.LightGray;
        // Columns: vertical scroll bar (left, as in right-to-left apps) | canvas | vertical ruler (right).
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Place(hRuler, 0, 1); Place(corner, 0, 2); Place(vScroll, 1, 0); Place(surface, 1, 1); Place(vRuler, 1, 2); Place(hScroll, 2, 1);

        surface.PaintSurface += OnPaint;
        hRuler.PaintSurface += (_, e) => PaintRuler(e, horizontal: true);
        vRuler.PaintSurface += (_, e) => PaintRuler(e, horizontal: false);
        surface.SizeChanged += (_, _) => Redraw();
        surface.MouseDown += OnMouseDown;
        surface.MouseMove += OnMouseMove;
        surface.MouseUp += OnMouseUp;
        surface.MouseWheel += OnWheel;
        surface.KeyDown += OnKeyDown;
        surface.TextInput += OnTextInput;
        // Lets keyboard layouts and input methods deliver text to the canvas (the composition itself is not shown yet).
        InputMethod.SetIsInputMethodEnabled(surface, true);
        caretTimer.Tick += (_, _) =>
        {
            if (renderer is null || session?.TextEdit is null) return;
            renderer.CaretVisible = !renderer.CaretVisible;
            surface.InvalidateVisual();
        };
        caretTimer.Start();
        hScroll.Scroll += (_, _) => OnScroll();
        vScroll.Scroll += (_, _) => OnScroll();
    }

    void Place(UIElement e, int row, int col) { SetRow(e, row); SetColumn(e, col); Children.Add(e); }

    public void Bind(EditorSession s)
    {
        session = s;
        interaction = new CanvasInteraction(s);
        viewport = new CanvasViewport(s, interaction);
        pages?.Dispose();
        pages = new PageRenderer(s.Document);
        renderer = new CanvasRenderer(s, pages);
        s.TextGeometry = new TextGeometry(pages, s);
        Redraw();
    }

    public void FocusCanvas() => surface.Focus();

    public bool ShowRulers
    {
        set
        {
            var v = value ? Visibility.Visible : Visibility.Collapsed;
            hRuler.Visibility = vRuler.Visibility = corner.Visibility = v;
        }
    }

    /// <summary>Recomputes the view (zoom mode, page change, size) and repaints.</summary>
    public void Redraw()
    {
        if (viewport is null || session is null) return;
        viewport.Update(surface.ActualWidth, surface.ActualHeight);
        SyncScrollBars();
        ShowRulers = session.View.ShowRulers;
        surface.InvalidateVisual();
        hRuler.InvalidateVisual();
        vRuler.InvalidateVisual();
    }

    void SyncScrollBars()
    {
        if (viewport is null) return;
        syncingScroll = true;
        Setup(hScroll, viewport.ContentWidth, viewport.ViewportWidth, viewport.ScrollX, viewport.CanScrollX);
        Setup(vScroll, viewport.ContentHeight, viewport.ViewportHeight, viewport.ScrollY, viewport.CanScrollY);
        syncingScroll = false;

        static void Setup(ScrollBar bar, double content, double view, double value, bool enabled)
        {
            bar.Minimum = 0;
            bar.Maximum = Math.Max(0, content - view);
            bar.ViewportSize = view;
            bar.LargeChange = view * 0.9;
            bar.SmallChange = 40;
            bar.Value = value;
            bar.IsEnabled = enabled;
        }
    }

    void OnScroll()
    {
        if (syncingScroll || viewport is null) return;
        viewport.ScrollTo(hScroll.Value, vScroll.Value);
        Repaint();
    }

    void Repaint()
    {
        surface.InvalidateVisual();
        hRuler.InvalidateVisual();
        vRuler.InvalidateVisual();
    }

    void OnPaint(object? sender, SKPaintSurfaceEventArgs e)
    {
        var c = e.Surface.Canvas;
        if (renderer is null || interaction is null || session is null) { c.Clear(CanvasRenderer.Pasteboard); return; }
        // Device pixels → device-independent pixels (the interaction works in DIPs).
        float k = surface.ActualWidth > 0 ? (float)(e.Info.Width / surface.ActualWidth) : 1;
        c.Save();
        c.Scale(k);
        pages!.Sync(session.History.Version);
        renderer.Draw(c, interaction, surface.ActualWidth, surface.ActualHeight);
        c.Restore();
    }

    void PaintRuler(SKPaintSurfaceEventArgs e, bool horizontal)
    {
        var c = e.Surface.Canvas;
        if (interaction is null || session is null) { c.Clear(SKColors.WhiteSmoke); return; }
        var el = horizontal ? hRuler : vRuler;
        float k = el.ActualWidth > 0 ? (float)(e.Info.Width / el.ActualWidth) : 1;
        c.Save();
        c.Scale(k);
        if (horizontal) RulerRenderer.DrawHorizontal(c, session, interaction, (float)el.ActualWidth);
        else RulerRenderer.DrawVertical(c, session, interaction, (float)el.ActualHeight);
        c.Restore();
    }

    static PointerModifiers Mods()
    {
        var m = PointerModifiers.None;
        var k = Keyboard.Modifiers;
        if (k.HasFlag(ModifierKeys.Shift)) m |= PointerModifiers.Shift;
        if (k.HasFlag(ModifierKeys.Control)) m |= PointerModifiers.Control;
        if (k.HasFlag(ModifierKeys.Alt)) m |= PointerModifiers.Alt;
        return m;
    }

    (Emu X, Emu Y) World(MouseEventArgs e)
    {
        var p = e.GetPosition(surface);
        return interaction!.Transform.ToWorld(p.X, p.Y);
    }

    void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (interaction is null) return;
        surface.Focus();
        if (e.ChangedButton != MouseButton.Left) return;
        var (x, y) = World(e);
        interaction.PointerDown(x, y, Mods(), e.ClickCount);
        surface.CaptureMouse();
        AfterInput();
        e.Handled = true;
    }

    void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (interaction is null) return;
        var (x, y) = World(e);
        interaction.PointerMove(x, y, Mods());
        surface.Cursor = interaction.Cursor switch
        {
            CursorKind.Move => Cursors.SizeAll,
            CursorKind.SizeNWSE => Cursors.SizeNWSE,
            CursorKind.SizeNESW => Cursors.SizeNESW,
            CursorKind.SizeNS => Cursors.SizeNS,
            CursorKind.SizeWE => Cursors.SizeWE,
            CursorKind.Rotate => Cursors.Hand,
            CursorKind.Cross => Cursors.Cross,
            CursorKind.Text => Cursors.IBeam,
            _ => Cursors.Arrow,
        };
        if (e.LeftButton == MouseButtonState.Pressed) Repaint();
    }

    void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (interaction is null || e.ChangedButton != MouseButton.Left) return;
        var (x, y) = World(e);
        interaction.PointerUp(x, y, Mods());
        surface.ReleaseMouseCapture();
        AfterInput();
    }

    void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (viewport is null) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            var p = e.GetPosition(surface);
            viewport.ZoomAt(e.Delta > 0 ? CanvasViewport.WheelZoomStep : 1 / CanvasViewport.WheelZoomStep, p.X, p.Y);
            SyncScrollBars();
            Repaint();
            Changed?.Invoke(); // zoom shows in the status bar
        }
        else
        {
            double step = -e.Delta / 120.0 * 60;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) viewport.ScrollBy(step, 0);
            else viewport.ScrollBy(0, step);
            SyncScrollBars();
            Repaint();
        }
        e.Handled = true;
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (interaction is null || session is null) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (session.TextEdit is not null)
        {
            TextKey? tk = key switch
            {
                Key.Left => TextKey.Left, Key.Right => TextKey.Right, Key.Up => TextKey.Up, Key.Down => TextKey.Down,
                Key.Home => TextKey.Home, Key.End => TextKey.End, Key.Back => TextKey.Backspace, Key.Delete => TextKey.Delete,
                Key.Enter => TextKey.Enter, Key.Escape => TextKey.Escape, Key.Tab => TextKey.Tab,
                _ => null,
            };
            var m = Keyboard.Modifiers;
            if (tk is { } k && TextEditor.Key(session, k, m.HasFlag(ModifierKeys.Shift), m.HasFlag(ModifierKeys.Control)))
            {
                AfterTextInput();
                e.Handled = true;
            }
            return;
        }
        NavigationKey? nav = key switch
        {
            Key.Left => NavigationKey.Left, Key.Right => NavigationKey.Right, Key.Up => NavigationKey.Up, Key.Down => NavigationKey.Down,
            Key.Delete or Key.Back => NavigationKey.Delete, Key.Escape => NavigationKey.Escape, Key.Tab => NavigationKey.Tab,
            _ => null,
        };
        if (nav is { } n && interaction.KeyDown(n, Mods()))
        {
            AfterInput();
            e.Handled = true;
        }
    }

    void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        if (session?.TextEdit is null || string.IsNullOrEmpty(e.Text)) return;
        // Ctrl+letter arrives as a control character: shortcuts handle those, they are not text.
        var text = new string(e.Text.Where(ch => ch >= ' ' || ch == '\t').ToArray());
        if (text.Length == 0) return;
        if (TextEditor.Type(session, text)) AfterTextInput();
        e.Handled = true;
    }

    /// <summary>After typing or caret movement: show the caret at once (restart its blink).</summary>
    void AfterTextInput()
    {
        if (renderer is not null) renderer.CaretVisible = true;
        caretTimer.Stop(); caretTimer.Start();
        AfterInput();
    }

    void AfterInput()
    {
        session?.OnChanged();
        Repaint();
        Changed?.Invoke();
    }
}
