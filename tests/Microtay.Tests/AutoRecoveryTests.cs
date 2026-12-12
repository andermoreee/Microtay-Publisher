using Microtay.Document;
using Microtay.Editor;
using Microtay.History;
using Microtay.IO.Native;

namespace Microtay.Tests;

public sealed class AutoRecoveryTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), $"autorecover-{Guid.NewGuid():N}");
    DateTime now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }

    EditorApp App(FakeHost host)
    {
        var app = new EditorApp(host) { UtcNow = () => now };
        app.EnableRecovery(new AutoRecovery(dir, TimeSpan.FromMinutes(5)));
        return app;
    }

    static void Edit(EditorApp app) => EditorActions.InsertTextBox(app.Session, Ed.Cm(1, 1, 5, 2));

    string[] Copies() => Directory.Exists(dir) ? Directory.GetFiles(dir, "*.mtp") : [];

    [Fact]
    public void CopyIsSavedOnlyWhenChangedAndAfterTheInterval()
    {
        var app = App(new FakeHost());
        Assert.False(app.AutoSaveTick());
        now = now.AddMinutes(6);
        Assert.False(app.AutoSaveTick()); // nothing changed
        Assert.Empty(Copies());
        Edit(app);
        now = now.AddMinutes(1);
        Assert.False(app.AutoSaveTick()); // too soon
        now = now.AddMinutes(5);
        Assert.True(app.AutoSaveTick());
        Assert.Single(Copies());
        now = now.AddMinutes(6);
        Assert.False(app.AutoSaveTick()); // no change since the copy
    }

    [Fact]
    public void CopyNeverTouchesTheUsersFileAndGoesAwayWhenTheUserSaves()
    {
        var host = new FakeHost();
        var app = App(host);
        var userFile = Path.Combine(dir, "user", "mine.mtp");
        Directory.CreateDirectory(Path.GetDirectoryName(userFile)!);
        host.SavePaths.Enqueue(userFile);
        Edit(app);
        Assert.True(app.Save());
        var savedBytes = File.ReadAllBytes(userFile);
        Edit(app);
        now = now.AddMinutes(10);
        Assert.True(app.AutoSaveTick());
        Assert.Equal(savedBytes, File.ReadAllBytes(userFile));
        Assert.DoesNotContain(Copies(), p => p == userFile);
        Assert.True(app.Save());
        Assert.Empty(Directory.GetFiles(dir, "*.mtp"));
    }

    [Fact]
    public void ARunningSessionsCopyIsNotOfferedButACrashedOneIs()
    {
        var app = App(new FakeHost());
        Edit(app);
        now = now.AddMinutes(10);
        app.AutoSaveTick();
        Assert.Empty(AutoRecovery.FindOrphans(dir)); // still running: its lock is held

        // Simulate a crash: the lock is released but the copy stays.
        app.Recovery!.ReleaseLockForTest();
        var orphan = Assert.Single(AutoRecovery.FindOrphans(dir));
        Assert.Equal("פרסום" + app.Session.UntitledNumber, orphan.DisplayName);
        Assert.Equal(now, orphan.SavedAtUtc);
    }

    static void LeaveCrashedCopy(string dir, DateTime when, string? originalPath = null)
    {
        Directory.CreateDirectory(dir);
        var doc = new Publication();
        doc.AddPage();
        var s = new EditorSession(doc, DocumentOrigin.New);
        EditorActions.InsertTextBox(s, Ed.Cm(1, 1, 5, 2));
        var id = $"crashed-{Guid.NewGuid():N}";
        MtpPackage.Save(doc, Path.Combine(dir, id + ".mtp"));
        File.WriteAllText(Path.Combine(dir, id + ".json"),
            System.Text.Json.JsonSerializer.Serialize(new RecoveryInfo(id, "עלון", originalPath, null, when)));
        File.WriteAllText(Path.Combine(dir, id + ".lock"), "");
    }

    [Fact]
    public void RecoveredCopyOpensAsAnUnsavedPublicationAndSaveAsksForAName()
    {
        var original = Path.Combine(dir, "user", "עלון.mtp");
        LeaveCrashedCopy(dir, now.AddHours(-1), original);
        var host = new FakeHost();
        host.Answers.Enqueue(true);
        var app = App(host);
        Assert.True(app.OfferRecovery());
        Assert.Contains("עלון", host.Messages.Last());
        Assert.Contains("לא שונה", host.Messages.Last());
        Assert.NotNull(app.Session.RecoveredFrom);
        Assert.True(app.Session.IsDirty);
        Assert.Null(app.Session.FilePath);
        Assert.Equal("עלון (משוחזר)", app.Session.DisplayName);
        Assert.Single(app.Session.Document.Pages[0].Shapes);
        // The old copy was replaced by the new session's own copy.
        Assert.DoesNotContain(Directory.GetFiles(dir, "crashed-*"), _ => true);
        Assert.Single(Copies());

        host.SavePaths.Enqueue(null); // Save goes through Save As; cancelling writes nothing
        Assert.False(app.Save());
        Assert.False(File.Exists(original));
    }

    [Fact]
    public void DecliningDeletesTheCopyAndCancelKeepsItForNextTime()
    {
        LeaveCrashedCopy(dir, now.AddHours(-2));
        LeaveCrashedCopy(dir, now.AddHours(-1));
        var host = new FakeHost();
        host.Answers.Enqueue(false); // newest: delete
        host.Answers.Enqueue(null);  // older: later
        var app = App(host);
        Assert.False(app.OfferRecovery());
        var left = Assert.Single(AutoRecovery.FindOrphans(dir));
        Assert.Equal(now.AddHours(-2), left.SavedAtUtc);
    }

    [Fact]
    public void ClosingNormallyRemovesTheSessionsFiles()
    {
        var app = App(new FakeHost());
        Edit(app);
        now = now.AddMinutes(10);
        app.AutoSaveTick();
        app.Shutdown();
        Assert.Empty(Directory.GetFiles(dir));
    }
}
