using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microtay.IO.Pub;

namespace Microtay.App;

public partial class App : Application
{
    const string PubWorkerArg = "--pub-worker";

    protected override void OnStartup(StartupEventArgs e)
    {
        // Worker mode: this same .exe, started by itself, reads one .pub with libmspub and exits (see PubWorker).
        // No window, no settings; a crash here ends only the worker.
        if (e.Args.Length == 1 && e.Args[0] == PubWorkerArg)
        {
            Shutdown(PubWorker.Serve(Console.OpenStandardInput(), Console.OpenStandardOutput()));
            return;
        }
        // Every .pub is read in a separate process, so a file that crashes the native reader cannot close the editor.
        if (Environment.ProcessPath is { } exe) PubImporter.Worker = new PubWorkerCommand(exe, [PubWorkerArg], PubWorkerCommand.DefaultTimeout);

        // Hebrew UI culture: Fluent.Ribbon ships Hebrew strings for its own controls (minimise, customise QAT ...).
        var he = new CultureInfo("he-IL");
        CultureInfo.DefaultThreadCurrentCulture = he;
        CultureInfo.DefaultThreadCurrentUICulture = he;
        Thread.CurrentThread.CurrentUICulture = he;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(he.IetfLanguageTag)));
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);
        if (e.Args.Length >= 2 && e.Args[0] == "--smoke-test") { SmokeTest.Run(this, e.Args[1], e.Args.Length > 2 ? e.Args[2] : null); return; }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        // A file passed on the command line (Explorer "Open with", drag onto the .exe) is opened, never modified.
        if (e.Args.Length > 0) window.OpenFromCommandLine(e.Args[0]);
        window.OfferRecovery();
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Keep the window (and the user's unsaved work) alive; report the error instead of crashing.
        // Save an AutoRecover copy first, in case the error leaves the program unusable.
        bool saved = false;
        try { if (MainWindow is MainWindow w && w.Editor.Recovery is { } r) { r.SaveNow(DateTime.UtcNow); saved = r.LastError is null; } }
        catch (Exception) { }
        var note = saved ? "עותק של העבודה נשמר לשחזור אוטומטי." : "לא ניתן היה לשמור עותק לשחזור.";
        MessageBox.Show(MainWindow, $"אירעה שגיאה בלתי צפויה. {note} מומלץ לשמור בשם קובץ חדש.\n\n{e.Exception.Message}",
            "המוציא לאור של מיקרוטיי", MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        e.Handled = true;
    }
}
