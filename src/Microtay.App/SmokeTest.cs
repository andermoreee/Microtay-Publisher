using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microtay.Editor;

namespace Microtay.App;

/// <summary>
/// Unattended start for CI on Windows: <c>MicrotayPublisher.exe --smoke-test &lt;out-dir&gt; [file]</c>.
/// Starts the real window, opens the file (if given), saves a picture of the window and the Backstage,
/// writes smoke-report.txt, and exits: 0 = fine, 1 = an error, 2 = timed out.
/// Dialogs are logged instead of shown; settings go to a temporary folder; the file is only read.
/// </summary>
static class SmokeTest
{
    public static void Run(Application app, string outDir, string? file)
    {
        Directory.CreateDirectory(outDir);
        var log = new List<string> { $"Microtay smoke test {DateTime.UtcNow:O}", $"OS: {Environment.OSVersion}", $".NET: {Environment.Version}" };
        WpfHost.Unattended = log;
        var temp = Directory.CreateTempSubdirectory("microtay-smoke-");
        MainWindow.SettingsOverride = AppSettings.At(Path.Combine(temp.FullName, "settings"), Path.Combine(temp.FullName, "rec"));
        bool done = false;

        void Finish(int code)
        {
            if (done) return;
            done = true;
            log.Add($"exit code: {code}");
            File.WriteAllLines(Path.Combine(outDir, "smoke-report.txt"), log);
            try { temp.Delete(true); } catch (IOException) { }
            app.Shutdown(code);
        }

        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(90) };
        timeout.Tick += (_, _) => { timeout.Stop(); log.Add("timed out"); Finish(2); };
        timeout.Start();

        try
        {
            var window = new MainWindow();
            app.MainWindow = window;
            window.Width = 1360;
            window.Height = 860;
            window.ContentRendered += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                try
                {
                    log.Add($"window: {window.ActualWidth}x{window.ActualHeight}, DPI scale {VisualTreeHelper.GetDpi(window).DpiScaleX}");
                    log.Add($"commands registered: {window.CommandCount}");
                    log.Add($"ribbon tabs: {string.Join(", ", window.Ribbon.Tabs.Select(t => t.Header))}");
                    Capture(window, Path.Combine(outDir, "window-empty.png"));
                    if (file is not null)
                    {
                        window.OpenFromCommandLine(file);
                        var s = window.Editor.Session;
                        log.Add($"opened: {s.DisplayName}, pages {s.Document.Pages.Count}, origin {s.Origin}");
                    }
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
                    {
                        try
                        {
                            Capture(window, Path.Combine(outDir, "window-document.png"));
                            if (window.Ribbon.Menu is Fluent.Backstage bs)
                            {
                                bs.IsOpen = true;
                                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
                                {
                                    try { Capture(window, Path.Combine(outDir, "window-backstage.png")); bs.IsOpen = false; Finish(0); }
                                    catch (Exception ex) { log.Add(ex.ToString()); Finish(1); }
                                });
                            }
                            else Finish(0);
                        }
                        catch (Exception ex) { log.Add(ex.ToString()); Finish(1); }
                    });
                }
                catch (Exception ex) { log.Add(ex.ToString()); Finish(1); }
            });
            window.Show();
        }
        catch (Exception ex) { log.Add(ex.ToString()); Finish(1); }
    }

    static void Capture(Window w, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(w);
        var target = (FrameworkElement)w.Content;
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(target.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(target);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(path);
        enc.Save(f);
    }
}
