using Microtay.Editor;
using Microtay.Editor.Commands;

namespace Microtay.Tests;

/// <summary>Phase 6: settings folders, portable mode, recent files, command-line opening, packaging files.</summary>
public class WindowsIntegrationTests
{
    static DirectoryInfo Temp() => Directory.CreateTempSubdirectory("microtay-p6-");

    [Fact]
    public void PortableMarkerKeepsAllDataBesideTheExe()
    {
        var dir = Temp();
        try
        {
            Assert.False(AppSettings.For(dir.FullName).Portable);
            File.WriteAllText(Path.Combine(dir.FullName, AppSettings.PortableMarker), "");
            var s = AppSettings.For(dir.FullName);
            Assert.True(s.Portable);
            Assert.Equal(Path.Combine(dir.FullName, "Data"), s.SettingsDirectory);
            Assert.StartsWith(s.SettingsDirectory, s.RecoveryDirectory);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void RecentFilesSurviveARestartAndADamagedFileIsIgnored()
    {
        var dir = Temp();
        try
        {
            var s = AppSettings.At(Path.Combine(dir.FullName, "settings"), Path.Combine(dir.FullName, "rec"));
            Assert.Empty(s.LoadRecent()); // nothing saved yet
            var a = Path.Combine(dir.FullName, "a.mtp");
            var b = Path.Combine(dir.FullName, "b.pub");
            Assert.True(s.SaveRecent([a, b, a.ToUpperInvariant(), "relative.mtp", ""]));
            Assert.Equal([a, b], s.LoadRecent()); // duplicates, relative and empty entries dropped
            Assert.Null(s.LastError);

            File.WriteAllText(Path.Combine(s.SettingsDirectory, "recent.json"), "{not json");
            Assert.Empty(s.LoadRecent());
            Assert.NotNull(s.LastError);
            Assert.DoesNotContain(Directory.GetFiles(s.SettingsDirectory), f => f.EndsWith(".tmp"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void OpeningAddsToRecentAndAMissingRecentFileIsOfferedForRemoval()
    {
        var dir = Temp();
        try
        {
            var pub = Path.Combine(dir.FullName, "Sample.pub");
            File.Copy(Path.Combine(TestPaths.Corpus("public"), "Sample.pub"), pub);
            var host = new FakeHost();
            var app = new EditorApp(host);
            int changes = 0;
            app.RecentFilesChanged += (_, _) => changes++;

            // A relative, quoted path from the command line is resolved against the current folder.
            var cwd = Environment.CurrentDirectory;
            try
            {
                Environment.CurrentDirectory = dir.FullName;
                Assert.True(app.OpenFromCommandLine("\"Sample.pub\""));
            }
            finally { Environment.CurrentDirectory = cwd; }
            Assert.Equal(pub, app.Session.SourcePath);
            Assert.Equal([pub], app.RecentFiles);
            Assert.Equal(1, changes);

            File.Delete(pub);
            host.Answers.Enqueue(false); // keep it in the list
            Assert.False(app.OpenRecent(pub));
            Assert.Equal([pub], app.RecentFiles);
            host.Answers.Enqueue(true); // remove it
            Assert.False(app.OpenRecent(pub));
            Assert.Empty(app.RecentFiles);
            Assert.Equal(2, changes);

            Assert.False(app.OpenFromCommandLine(Path.Combine(dir.FullName, "gone.mtp")));
            Assert.Contains(host.Messages, m => m.Contains("gone.mtp"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void PackagingFilesAreConsistent()
    {
        var root = TestPaths.RepoRoot;
        var manifest = File.ReadAllText(Path.Combine(root, "src", "Microtay.App", "app.manifest"));
        Assert.Contains("PerMonitorV2", manifest);
        Assert.Contains("longPathAware", manifest);
        var csproj = File.ReadAllText(Path.Combine(root, "src", "Microtay.App", "Microtay.App.csproj"));
        Assert.Contains("<ApplicationManifest>app.manifest</ApplicationManifest>", csproj);
        Assert.Contains("<ApplicationIcon>", csproj);

        // The icon is a real multi-size .ico (ICONDIR: reserved 0, type 1, count).
        var ico = File.ReadAllBytes(Path.Combine(root, "src", "Microtay.App", "Assets", "microtay.ico"));
        Assert.Equal(0, BitConverter.ToUInt16(ico, 0));
        Assert.Equal(1, BitConverter.ToUInt16(ico, 2));
        Assert.True(BitConverter.ToUInt16(ico, 4) >= 5);

        // The installer: per-user, Hebrew, file types opt-in, never the default for .pub unless asked.
        var iss = File.ReadAllText(Path.Combine(root, "installer", "MicrotayPublisher.iss"));
        Assert.Contains("PrivilegesRequired=lowest", iss);
        Assert.Contains("Hebrew.isl", iss);
        Assert.Matches(@"Name: ""assocpub"";[^\r\n]*Flags: unchecked", iss);
        Assert.Contains("OpenWithProgids", iss);
        Assert.Contains("uninsdeletevalue", iss);
    }

    [Fact]
    public void PrintFitsPagesAtActualSizeOrReducedAndClampsTheRange()
    {
        // A4 (794×1123 at 96/in) on a printable area that fits it: actual size, centred.
        var a = PrintLayout.Fit(794, 1123, 800, 1130);
        Assert.False(a.Reduced);
        Assert.Equal((3, 3.5, 794, 1123), (a.X, a.Y, a.Width, a.Height));
        // A3 on the same area: reduced, aspect kept, never enlarged.
        var b = PrintLayout.Fit(1123, 1587, 800, 1130);
        Assert.True(b.Reduced);
        Assert.Equal(1123 / 1587.0, b.Width / b.Height, 6);
        Assert.True(b.Width <= 800 && b.Height <= 1130);
        Assert.Equal((0, 0, 0, 0, false), PrintLayout.Fit(0, 1, 1, 1));

        Assert.Equal([0, 1, 2], PrintLayout.Pages(null, 3));
        Assert.Equal([1, 2], PrintLayout.Pages((2, 9), 3));
        Assert.Equal([0, 1], PrintLayout.Pages((2, 1), 3));
        Assert.Empty(PrintLayout.Pages(null, 0));
    }

    [Fact]
    public void PrintWithoutAPrinterLayerSaysSoAndAFailureIsReported()
    {
        var host = new FakeHost();
        var app = new EditorApp(host);
        Assert.False(app.Print());
        Assert.Contains(host.Messages, m => m.Contains("הדפסה"));
        app.Printer = _ => throw new InvalidOperationException("no printer");
        Assert.False(app.Print());
        Assert.Contains(host.Messages, m => m.Contains("no printer"));
        Assert.True(StandardCommands.Create()["FilePrint"].Implemented);
    }

    [Fact]
    public void EveryMenuChoiceCanBeShownWithoutAnError()
    {
        // The ribbon draws a swatch for colour choices only; "fill", "tile", "crop" ... are not colours and must not throw
        // (opening such a menu used to show "bad colour 'fill'").
        var app = new EditorApp(new FakeHost());
        int choices = 0, colours = 0;
        foreach (var c in StandardCommands.Create().All.Where(c => c.Choices is not null))
            foreach (var choice in c.Choices!(app))
            {
                choices++;
                if (Catalogs.TryParseColor(choice.Arg) is not null) colours++;
            }
        Assert.True(choices > 50 && colours > 10);
        Assert.Null(Catalogs.TryParseColor("fill"));
        Assert.Null(Catalogs.TryParseColor("rgb:zz"));
        Assert.NotNull(Catalogs.TryParseColor("rgb:FF0000"));
    }
}
