using Microtay.Document;
using Microtay.IO.Native;
using Microtay.IO.Pub;

namespace Microtay.Editor;

/// <summary>Dialogs and services the UI provides. Tests use a scripted implementation.</summary>
public interface IEditorHost
{
    /// <summary>Returns a path, or null if the user cancelled. Filter uses the WPF/WinForms format.</summary>
    string? PickFileToOpen(string title, string filter);
    string? PickFileToSave(string title, string filter, string suggestedName);
    /// <summary>Yes/No/Cancel question; null = cancel.</summary>
    bool? Ask(string title, string message);
    void ShowMessage(string title, string message, bool isError = false);
    /// <summary>Asks for a line of text; null if cancelled.</summary>
    string? Prompt(string title, string label, string initial);
    /// <summary>Decodes an image file's pixel size and resolution; null if it isn't a supported image.</summary>
    (int Width, int Height, double DpiX, double DpiY)? ProbeImage(byte[] bytes);
    /// <summary>Shows the import report of a .pub (compatibility warnings, ADR-0004).</summary>
    void ShowImportReport(EditorSession session);
    /// <summary>Plain text on the system clipboard; null if there is none.</summary>
    string? GetClipboardText();
    void SetClipboardText(string text);
    /// <summary>Shows a dialog built from fields; null if cancelled. Buttons default to a single OK.</summary>
    FormResult? ShowForm(string title, IReadOnlyList<FormField> fields, IReadOnlyList<FormButton>? buttons = null);
    /// <summary>Reads a text file chosen by the user (Insert → Text from file); null if cancelled.</summary>
    string? ReadTextFile(string path);
}

/// <summary>
/// The application: the open publication (one per window, as in Publisher) and the File-tab operations.
/// Implements the save rules of ADR-0004: an imported .pub is never written; saving asks for a .mtp name.
/// </summary>
public sealed class EditorApp(IEditorHost host)
{
    static int untitledCounter;
    public const string MtpFilter = "פרסום Microtay (*.mtp)|*.mtp";
    public const string OpenFilter = "כל הפרסומים (*.mtp;*.pub)|*.mtp;*.pub|פרסום Microtay (*.mtp)|*.mtp|פרסום Microsoft Publisher (*.pub)|*.pub";
    public const string PictureFilter = "תמונות (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp";
    public const string PdfFilter = "PDF (*.pdf)|*.pdf";

    public IEditorHost Host { get; } = host;
    public EditorSession Session { get; private set; } = NewSession(PageSetup.A4Portrait);
    /// <summary>Raised when a different publication becomes the current one.</summary>
    public event EventHandler? SessionChanged;
    public List<string> RecentFiles { get; } = new();
    /// <summary>Raised when the recent-files list changes (the UI saves it and updates the taskbar jump list).</summary>
    public event EventHandler? RecentFilesChanged;

    /// <summary>Removes a path from the recent list (a recent file that no longer exists).</summary>
    public void ForgetRecent(string path)
    {
        if (RecentFiles.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)) > 0) RecentFilesChanged?.Invoke(this, EventArgs.Empty);
    }

    static EditorSession NewSession(PageSetup setup)
    {
        var doc = new Publication { PageSetup = setup };
        doc.AddPage();
        return new EditorSession(doc, DocumentOrigin.New) { UntitledNumber = Interlocked.Increment(ref untitledCounter) };
    }

    /// <summary>AutoRecover for the current publication; null when the UI did not set it up (tests).</summary>
    public AutoRecovery? Recovery { get; private set; }
    /// <summary>Clock for AutoRecover (tests replace it).</summary>
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    /// <summary>Turns AutoRecover on for this window, starting with the current publication.</summary>
    public void EnableRecovery(AutoRecovery recovery)
    {
        Recovery = recovery;
        recovery.Attach(Session, UtcNow());
    }

    /// <summary>Called by the UI's timer.</summary>
    public bool AutoSaveTick() => Recovery?.SaveIfNeeded(UtcNow()) ?? false;

    /// <summary>The window is closing (after <see cref="ConfirmDiscard"/>): this session's copy is no longer needed.</summary>
    public void Shutdown() => Recovery?.Detach();

    void Replace(EditorSession s)
    {
        Recovery?.Attach(s, UtcNow());
        Session = s;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Asks to save unsaved changes. Returns false if the user cancelled (the caller must stop).</summary>
    public bool ConfirmDiscard()
    {
        if (!Session.IsDirty) return true;
        var answer = Host.Ask("Microtay", $"האם לשמור את השינויים ב-\"{Session.DisplayName}\"?");
        return answer switch { null => false, true => Save(), false => true };
    }

    /// <summary>
    /// On start: offers the AutoRecover copies of sessions that ended without closing, newest first.
    /// Yes opens the copy (as an unsaved publication), No deletes it, Cancel keeps it for the next start.
    /// Only one copy can be opened per window; the rest stay for later.
    /// </summary>
    public bool OfferRecovery()
    {
        if (Recovery is null) return false;
        foreach (var info in AutoRecovery.FindOrphans(Recovery.Directory))
        {
            var when = info.SavedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            var where = info.FilePath ?? info.SourcePath;
            var answer = Host.Ask("שחזור מסמכים",
                $"Microtay לא נסגר כראוי. נמצא עותק שנשמר אוטומטית של \"{info.DisplayName}\" מ-{when}." +
                (where is null ? "" : $"\nהקובץ המקורי: {where} (לא שונה).") +
                "\n\nכן – לפתוח את העותק המשוחזר\nלא – למחוק את העותק\nביטול – להחליט בפעם הבאה");
            if (answer is null) continue;
            if (answer == false) { AutoRecovery.Delete(Recovery.Directory, info); continue; }
            if (!ConfirmDiscard()) return false;
            try
            {
                Replace(AutoRecovery.Open(info));
                // The recovered publication gets its own copy at once; only then the old copy goes.
                if (Recovery.SaveNow(UtcNow())) AutoRecovery.Delete(Recovery.Directory, info);
                return true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                Host.ShowMessage("שחזור מסמכים", $"לא ניתן לפתוח את העותק המשוחזר.\n{Message(e)}\nהעותק נשאר בתיקייה {Recovery.Directory}.", isError: true);
            }
        }
        return false;
    }

    public bool New(PageSetup setup, bool landscape = false)
    {
        if (!ConfirmDiscard()) return false;
        if (landscape && !setup.Landscape) setup = new PageSetup(setup.Height, setup.Width);
        Replace(NewSession(setup));
        return true;
    }

    public bool Open() =>
        Host.PickFileToOpen("פתיחת פרסום", OpenFilter) is { } path && Open(path);

    /// <summary>Opens a file from the recent list or the taskbar jump list. A file that is gone is offered for removal from the list.</summary>
    public bool OpenRecent(string path)
    {
        if (!File.Exists(path))
        {
            var remove = Host.Ask("פתיחת פרסום", $"הקובץ \"{Path.GetFileName(path)}\" לא נמצא (ייתכן שהועבר או נמחק).\nלהסיר אותו מרשימת הקבצים האחרונים?");
            if (remove == true) ForgetRecent(path);
            return false;
        }
        return Open(path);
    }

    /// <summary>Opens a file named on the command line (Explorer "Open with", a file dropped on the .exe, the jump list).</summary>
    public bool OpenFromCommandLine(string arg)
    {
        string path;
        try { path = Path.GetFullPath(arg.Trim('"')); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Host.ShowMessage("פתיחת פרסום", $"שם הקובץ אינו תקין:\n{arg}", isError: true);
            return false;
        }
        return Open(path);
    }

    public bool Open(string path)
    {
        if (!ConfirmDiscard()) return false;
        try
        {
            EditorSession s;
            if (Path.GetExtension(path).Equals(".pub", StringComparison.OrdinalIgnoreCase))
            {
                var (doc, report) = PubImporter.Import(File.ReadAllBytes(path));
                s = new EditorSession(doc, DocumentOrigin.ImportedPub, path, report);
            }
            else
                s = new EditorSession(MtpPackage.Load(path), DocumentOrigin.Native, path);
            Replace(s);
            AddRecent(path);
            if (s.ImportReport is not null) Host.ShowImportReport(s);
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or DllNotFoundException or System.Text.Json.JsonException)
        {
            Host.ShowMessage("פתיחת פרסום", $"לא ניתן לפתוח את \"{Path.GetFileName(path)}\".\n{Message(e)}", isError: true);
            return false;
        }
    }

    static string Message(Exception e) => e switch
    {
        DllNotFoundException => "רכיב הייבוא של קובצי Publisher (pubbridge) לא נמצא. יש להתקין מחדש את התוכנה.",
        FileNotFoundException => "הקובץ לא נמצא.",
        UnauthorizedAccessException => "אין הרשאה לקרוא את הקובץ.",
        System.Text.Json.JsonException => "תוכן הקובץ פגום.",
        _ => e.Message,
    };

    /// <summary>
    /// Save: writes to the publication's own .mtp file. A new or imported publication goes through Save As;
    /// the .pub it was imported from is never overwritten (ADR-0004).
    /// </summary>
    public bool Save() => Session.FilePath is { } path ? SaveTo(path) : SaveAs();

    public bool SaveAs()
    {
        var suggested = Path.GetFileNameWithoutExtension(Session.FilePath ?? Session.RecoveredFrom?.FilePath ?? Session.SourcePath ?? Session.DisplayName) + MtpPackage.Extension;
        var path = Host.PickFileToSave("שמירה בשם", MtpFilter, suggested);
        if (path is null) return false;
        // A publication is saved only as .mtp; picking the .pub it came from gives a .mtp next to it.
        if (Path.GetExtension(path).Equals(".pub", StringComparison.OrdinalIgnoreCase)) path = Path.ChangeExtension(path, MtpPackage.Extension);
        else if (!path.EndsWith(MtpPackage.Extension, StringComparison.OrdinalIgnoreCase)) path += MtpPackage.Extension;
        if (Session.SourcePath is { } src && Path.GetFullPath(path).Equals(Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase))
        {
            Host.ShowMessage("שמירה בשם", "לא ניתן לשמור על גבי הקובץ המקורי. יש לבחור שם אחר.", isError: true);
            return false;
        }
        return SaveTo(path);
    }

    bool SaveTo(string path)
    {
        try
        {
            MtpPackage.Save(Session.Document, path);
            Session.MarkSaved(path);
            Recovery?.OnUserSaved();
            AddRecent(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Host.ShowMessage("שמירה", $"השמירה נכשלה; הקובץ הקודם לא השתנה.\n{Message(e)}", isError: true);
            return false;
        }
    }

    public bool InsertPictureFromFile()
    {
        var path = Host.PickFileToOpen("הוספת תמונה", PictureFilter);
        if (path is null) return false;
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Host.ShowMessage("הוספת תמונה", Message(e), isError: true);
            return false;
        }
        if (Host.ProbeImage(bytes) is not { } info)
        {
            Host.ShowMessage("הוספת תמונה", "תבנית התמונה אינה נתמכת.", isError: true);
            return false;
        }
        EditorActions.InsertPicture(Session, bytes, info.Width, info.Height, info.DpiX, info.DpiY);
        return true;
    }

    /// <summary>Starts in-place editing of the selected frame's text, caret at the end (F2).</summary>
    public bool BeginTextEdit() => Session.SelectedShapes is [var shape] && TextEditor.Begin(Session, shape);

    /// <summary>Copies the selected text (while editing) or the selected objects.</summary>
    public bool Copy()
    {
        if (Session.TextEdit is { HasRange: true }) { Host.SetClipboardText(TextEditor.SelectedText(Session)); return true; }
        return Session.TextEdit is null && EditorActions.Copy(Session);
    }

    public bool Cut()
    {
        if (Session.TextEdit is { HasRange: true }) { Host.SetClipboardText(TextEditor.SelectedText(Session)); return TextEditor.DeleteSelection(Session, "גזירה"); }
        return Session.TextEdit is null && EditorActions.Cut(Session);
    }

    /// <summary>While editing, pastes clipboard text at the caret; otherwise pastes copied objects.</summary>
    public bool Paste()
    {
        if (Session.TextEdit is not null) return Host.GetClipboardText() is { Length: > 0 } t && TextEditor.Paste(Session, t);
        return EditorActions.Paste(Session);
    }

    /// <summary>Replaces the image of the selected picture frame, keeping the frame's position and size.</summary>
    public bool ChangePicture()
    {
        if (Session.SelectedShapes is not [PictureFrame frame]) return false;
        var path = Host.PickFileToOpen("שינוי תמונה", PictureFilter);
        if (path is null) return false;
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Host.ShowMessage("שינוי תמונה", Message(e), isError: true); return false; }
        if (Host.ProbeImage(bytes) is null) { Host.ShowMessage("שינוי תמונה", "תבנית התמונה אינה נתמכת.", isError: true); return false; }
        var assetId = "img-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..16].ToLowerInvariant();
        using (Session.History.BeginTransaction("שינוי תמונה"))
        {
            if (!Session.Document.Assets.ContainsKey(assetId)) Session.Execute(new AddAssetCommand(assetId, bytes));
            Session.Execute(new Microtay.History.SetShapePropertyCommand<string?>([frame.Id], "שינוי תמונה",
                x => ((PictureFrame)x).AssetId, (x, v) => ((PictureFrame)x).AssetId = v, _ => assetId));
        }
        return true;
    }

    /// <summary>Exports the publication as a draft PDF through the page renderer. Set by the UI layer (needs fonts).</summary>
    public Action<EditorApp, string>? PdfExporter { get; set; }

    public const string ImageFilter = "תמונת PNG (*.png)|*.png|תמונת JPEG (*.jpg)|*.jpg";

    /// <summary>Writes one page (index) to an image file at a resolution in DPI. Set by the UI layer (needs the renderer).</summary>
    public Action<EditorApp, int, string, int>? ImageExporter { get; set; }

    /// <summary>The files "Save as picture" writes: the chosen file for one page, or name-1, name-2 ... for all pages.</summary>
    public static IReadOnlyList<(int Page, string Path)> ImageTargets(string chosen, int pageCount, int currentPage, bool allPages)
    {
        if (!allPages || pageCount == 1) return [(currentPage, chosen)];
        var dir = Path.GetDirectoryName(chosen) ?? "";
        var name = Path.GetFileNameWithoutExtension(chosen);
        var ext = Path.GetExtension(chosen);
        return Enumerable.Range(0, pageCount).Select(i => (i, Path.Combine(dir, $"{name}-{i + 1}{ext}"))).ToList();
    }

    /// <summary>Save as picture: the current page or every page, as PNG or JPEG.</summary>
    public bool ExportImages()
    {
        if (ImageExporter is null) { Host.ShowMessage("שמירה כתמונה", "שמירה כתמונה אינה זמינה בגרסה זו.", isError: true); return false; }
        bool all = false;
        if (Session.Document.Pages.Count > 1)
        {
            var answer = Host.Ask("שמירה כתמונה", "לשמור את כל העמודים?\n\nכן – כל העמודים (קובץ לכל עמוד)\nלא – העמוד הנוכחי בלבד");
            if (answer is null) return false;
            all = answer.Value;
        }
        var dpiText = Host.Prompt("שמירה כתמונה", "רזולוציה (נקודות לאינץ', 72–600):", "150");
        if (dpiText is null) return false;
        if (!int.TryParse(dpiText, out var dpi) || dpi is < 72 or > 600)
        {
            Host.ShowMessage("שמירה כתמונה", "יש לכתוב מספר בין 72 ל-600.", isError: true);
            return false;
        }
        var name = Path.GetFileNameWithoutExtension(Session.FilePath ?? Session.SourcePath ?? Session.DisplayName) + ".png";
        var path = Host.PickFileToSave("שמירה כתמונה", ImageFilter, name);
        if (path is null) return false;
        if (!Path.GetExtension(path).ToLowerInvariant().Equals(".png") && !Path.GetExtension(path).ToLowerInvariant().Equals(".jpg")
            && !Path.GetExtension(path).ToLowerInvariant().Equals(".jpeg")) path += ".png";
        var targets = ImageTargets(path, Session.Document.Pages.Count, Session.ActivePageIndex, all);
        // The save dialog confirmed only the name it showed; numbered files that already exist are confirmed here.
        var existing = targets.Where(t => t.Path != path && File.Exists(t.Path)).Select(t => Path.GetFileName(t.Path)).ToList();
        if (existing.Count > 0 && Host.Ask("שמירה כתמונה", $"הקבצים הבאים כבר קיימים ויוחלפו:\n{string.Join("\n", existing.Take(10))}{(existing.Count > 10 ? "\n…" : "")}\n\nלהמשיך?") != true)
            return false;
        if (targets.Any(t => Session.SourcePath is { } src && Path.GetFullPath(t.Path).Equals(Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase))) return false;
        try
        {
            foreach (var (page, file) in targets) ImageExporter(this, page, file, dpi);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Host.ShowMessage("שמירה כתמונה", $"השמירה נכשלה.\n{Message(e)}", isError: true);
            return false;
        }
    }

    /// <summary>Shows the system print dialog and prints. Set by the UI layer; returns false if cancelled or failed.</summary>
    public Func<EditorApp, bool>? Printer { get; set; }

    public bool Print()
    {
        if (Printer is null) { Host.ShowMessage("הדפסה", "הדפסה אינה זמינה בגרסה זו.", isError: true); return false; }
        try { return Printer(this); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Host.ShowMessage("הדפסה", $"ההדפסה נכשלה.\n{Message(e)}", isError: true);
            return false;
        }
    }

    public bool ExportPdf()
    {
        if (PdfExporter is null) { Host.ShowMessage("ייצוא ל-PDF", "ייצוא PDF אינו זמין בגרסה זו.", isError: true); return false; }
        var name = Path.GetFileNameWithoutExtension(Session.FilePath ?? Session.SourcePath ?? Session.DisplayName) + ".pdf";
        var path = Host.PickFileToSave("ייצוא ל-PDF", PdfFilter, name);
        if (path is null) return false;
        if (Session.SourcePath is { } src && Path.GetFullPath(path).Equals(Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase)) return false;
        try { PdfExporter(this, path); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Host.ShowMessage("ייצוא ל-PDF", $"הייצוא נכשל.\n{Message(e)}", isError: true);
            return false;
        }
    }

    void AddRecent(string path)
    {
        RecentFiles.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, path);
        if (RecentFiles.Count > AppSettings.MaxRecent) RecentFiles.RemoveRange(AppSettings.MaxRecent, RecentFiles.Count - AppSettings.MaxRecent);
        RecentFilesChanged?.Invoke(this, EventArgs.Empty);
    }
}
