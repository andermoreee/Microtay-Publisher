using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace Microtay.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Hebrew UI culture: Fluent.Ribbon ships Hebrew strings for its own controls (minimise, customise QAT ...).
        var he = new CultureInfo("he-IL");
        CultureInfo.DefaultThreadCurrentCulture = he;
        CultureInfo.DefaultThreadCurrentUICulture = he;
        Thread.CurrentThread.CurrentUICulture = he;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(he.IetfLanguageTag)));
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        // A file passed on the command line (Explorer "Open with", drag onto the .exe) is opened, never modified.
        if (e.Args.Length > 0) window.OpenFromCommandLine(e.Args[0]);
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Keep the window (and the user's unsaved work) alive; report the error instead of crashing.
        MessageBox.Show(MainWindow, $"אירעה שגיאה בלתי צפויה. העבודה שלך לא נשמרה אוטומטית; מומלץ לשמור בשם קובץ חדש.\n\n{e.Exception.Message}",
            "המוציא לאור של מיקרוטיי", MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        e.Handled = true;
    }
}
