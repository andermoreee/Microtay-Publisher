using System.Text.Json;
using Microtay.IO.Native;

namespace Microtay.Editor;

/// <summary>What is known about an AutoRecover copy left behind by a session that did not close normally.</summary>
public sealed record RecoveryInfo(string Id, string DisplayName, string? FilePath, string? SourcePath, DateTime SavedAtUtc)
{
    /// <summary>The .mtp copy; set when the entry is read from disk.</summary>
    public string DataPath { get; init; } = "";
}

/// <summary>
/// AutoRecover: copies of the open publication saved now and then to a private folder (never over the user's file),
/// so that work survives a crash or power cut. Each running session holds a lock file; copies whose lock nobody holds
/// belong to a session that ended without closing, and are offered on the next start.
/// Files per session: {id}.mtp (the copy), {id}.json (what it is), {id}.lock (held while the session runs).
/// </summary>
public sealed class AutoRecovery : IDisposable
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    EditorSession? session;
    string id = "";
    FileStream? lockFile;
    long savedVersion = -1;
    DateTime lastSaveUtc;

    public AutoRecovery(string directory, TimeSpan? interval = null)
    {
        Directory = directory;
        Interval = interval ?? DefaultInterval;
    }

    public string Directory { get; }
    public TimeSpan Interval { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>Set when the last AutoRecover save failed (shown in the status bar; the session goes on).</summary>
    public string? LastError { get; private set; }

    /// <summary>Default folder: %LOCALAPPDATA%\Microtay\AutoRecover (or the XDG equivalent elsewhere).</summary>
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Microtay", "AutoRecover");

    string PathOf(string ext) => Path.Combine(Directory, id + ext);

    /// <summary>Starts watching a session. The previous session's copy is removed: it was saved or discarded by the user.</summary>
    public void Attach(EditorSession s, DateTime nowUtc)
    {
        Detach();
        session = s;
        id = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        savedVersion = s.History.Version;
        lastSaveUtc = nowUtc;
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            lockFile = new FileStream(PathOf(".lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LastError = e.Message; }
    }

    /// <summary>Saves a copy if the publication changed since the last copy and the interval has passed.</summary>
    public bool SaveIfNeeded(DateTime nowUtc)
    {
        if (!Enabled || session is null || nowUtc - lastSaveUtc < Interval) return false;
        return SaveNow(nowUtc);
    }

    /// <summary>Saves a copy now if there is anything not yet saved (by the user or by AutoRecover).</summary>
    public bool SaveNow(DateTime nowUtc)
    {
        if (session is null) return false;
        lastSaveUtc = nowUtc;
        if (!session.IsDirty) { RemoveCopy(); savedVersion = session.History.Version; return false; }
        if (session.History.Version == savedVersion && File.Exists(PathOf(".mtp"))) return false;
        try
        {
            MtpPackage.Save(session.Document, PathOf(".mtp"));
            var info = new RecoveryInfo(id, session.DisplayName, session.FilePath, session.SourcePath, nowUtc);
            File.WriteAllText(PathOf(".json"), JsonSerializer.Serialize(info, Json));
            savedVersion = session.History.Version;
            LastError = null;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LastError = e.Message;
            return false;
        }
    }

    /// <summary>After the user saved: the copy is out of date and is removed.</summary>
    public void OnUserSaved()
    {
        RemoveCopy();
        if (session is not null) savedVersion = session.History.Version;
    }

    void RemoveCopy()
    {
        if (id.Length == 0) return;
        TryDelete(PathOf(".json"));
        TryDelete(PathOf(".mtp"));
    }

    /// <summary>Stops watching: removes this session's files (the user saved or chose not to).</summary>
    public void Detach()
    {
        RemoveCopy();
        lockFile?.Dispose();
        lockFile = null;
        if (id.Length > 0) TryDelete(PathOf(".lock"));
        session = null;
        id = "";
    }

    public void Dispose() => Detach();

    /// <summary>Tests: behave as if the process had died (the lock is released, the files stay).</summary>
    public void ReleaseLockForTest() { lockFile?.Dispose(); lockFile = null; }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------------ after a crash

    /// <summary>Copies left by sessions that are no longer running, newest first.</summary>
    public static IReadOnlyList<RecoveryInfo> FindOrphans(string directory)
    {
        if (!System.IO.Directory.Exists(directory)) return [];
        var found = new List<RecoveryInfo>();
        foreach (var json in System.IO.Directory.EnumerateFiles(directory, "*.json"))
        {
            var entryId = Path.GetFileNameWithoutExtension(json);
            var data = Path.Combine(directory, entryId + ".mtp");
            if (!File.Exists(data) || IsLocked(Path.Combine(directory, entryId + ".lock"))) continue;
            try
            {
                if (JsonSerializer.Deserialize<RecoveryInfo>(File.ReadAllText(json)) is { } info)
                    found.Add(info with { Id = entryId, DataPath = data });
            }
            catch (Exception e) when (e is IOException or JsonException) { }
        }
        return found.OrderByDescending(i => i.SavedAtUtc).ToList();
    }

    static bool IsLocked(string lockPath)
    {
        if (!File.Exists(lockPath)) return false;
        try { using var f = new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// Opens a recovered copy as a new, unsaved publication: Save asks for a name, so the user's own file is
    /// replaced only if they choose it (and confirm) in the Save As dialog.
    /// </summary>
    public static EditorSession Open(RecoveryInfo info)
    {
        var doc = MtpPackage.Load(info.DataPath);
        var s = new EditorSession(doc, DocumentOrigin.New) { RecoveredFrom = info };
        s.MarkUnsaved();
        return s;
    }

    /// <summary>Removes a recovered copy (after it was opened and saved, or when the user declines it).</summary>
    public static void Delete(string directory, RecoveryInfo info)
    {
        foreach (var ext in new[] { ".json", ".mtp", ".lock" }) TryDelete(Path.Combine(directory, info.Id + ext));
    }
}
