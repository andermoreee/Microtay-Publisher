using System.Globalization;
using System.Text.RegularExpressions;
using Microtay.Document;
using Microtay.Editor.Commands;
using Microtay.History;

namespace Microtay.Editor;

/// <summary>Insert tab text items: symbols, date and time, text from a file, business information, hyperlinks, bookmarks and WordArt.</summary>
public static partial class InsertTools
{
    // ---------------------------------------------------------------- placing text

    /// <summary>
    /// Puts text at the caret when text is being edited; otherwise in a new text box in the middle of the page
    /// (its height follows the text). Returns the box created, or null when the text went to the caret.
    /// </summary>
    public static TextFrame? InsertText(EditorSession s, string text, Func<CharacterFormat, CharacterFormat>? format = null, double widthCm = 10)
    {
        if (s.TextEdit is not null && format is null) { TextEditor.Paste(s, text); return null; }
        using var tx = s.History.BeginTransaction("הוספת טקסט");
        if (s.TextEdit is { } e)
        {
            var (storyId, from, to) = (e.StoryId, e.From, e.To);
            var baseFormat = StoryText.FormatAt(s.Document.Stories[storyId], from) ?? EditorActions.DefaultCharacterFormat(s.Document);
            TextPosition end = from;
            s.History.SealLast();
            s.Execute(new StoryEditCommand(storyId, "הוספת טקסט", st => end = StoryText.Insert(st, StoryText.Delete(st, from, to), text, format!(baseFormat))));
            s.History.SealLast();
            TextEditor.Select(s, end, end);
            return null;
        }
        var page = s.Document.PageSetup;
        var w = Emu.FromCentimeters(Math.Min(widthCm, page.Width.ToCentimeters() - 2));
        var h = Emu.FromCentimeters(2);
        var frame = EditorActions.InsertTextBox(s, new EmuRect(new Emu((page.Width.Value - w.Value) / 2), new Emu((page.Height.Value - h.Value) / 2), w, h));
        var f = format ?? (x => x);
        s.Execute(new StoryEditCommand(frame.StoryId, "הוספת טקסט", st =>
        {
            var start = StoryText.Start;
            var fmt = f(StoryText.FormatAt(st, start) ?? EditorActions.DefaultCharacterFormat(s.Document));
            StoryText.Insert(st, start, text, fmt);
            StoryText.Normalize(st.Paragraphs[0], fmt);
        }));
        s.Execute(new SetShapePropertyCommand<AutoFit>([frame.Id], "התאמת טקסט", x => ((TextFrame)x).AutoFit, (x, v) => ((TextFrame)x).AutoFit = v, _ => AutoFit.GrowBox));
        EditorActions.ApplyGrowToFit(s);
        s.Select(frame.Id);
        return frame;
    }

    // ---------------------------------------------------------------- symbols

    public static readonly (string Text, string Label)[] Symbols =
    [
        ("₪", "שקל חדש"), ("€", "אירו"), ("$", "דולר"), ("£", "לירה שטרלינג"),
        ("©", "זכויות יוצרים"), ("®", "סימן רשום"), ("™", "סימן מסחרי"), ("§", "סעיף"),
        ("°", "מעלות"), ("±", "פלוס מינוס"), ("×", "כפל"), ("÷", "חילוק"),
        ("•", "תבליט"), ("…", "שלוש נקודות"), ("–", "קו מפריד קצר"), ("—", "קו מפריד ארוך"),
        ("־", "מקף עברי"), ("׳", "גרש"), ("״", "גרשיים"), ("„", "מירכאות תחתונות"),
        ("“", "מירכאות פותחות"), ("”", "מירכאות סוגרות"), ("½", "חצי"), ("¼", "רבע"),
        ("✓", "וי"), ("★", "כוכב"), ("♥", "לב"), ("☎", "טלפון"),
        ("‏", "סימן כיוון מימין לשמאל (RLM, בלתי נראה)"), ("‎", "סימן כיוון משמאל לימין (LRM, בלתי נראה)"), (" ", "רווח קשיח (בלתי נראה)"),
    ];

    /// <summary>A symbol from a code the user typed: "U+20AA", "20AA", or the character itself.</summary>
    public static string? ParseSymbol(string? input)
    {
        var t = (input ?? "").Trim();
        if (t.Length == 0) return null;
        var hex = t.StartsWith("U+", StringComparison.OrdinalIgnoreCase) ? t[2..] : t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? t[2..] : t;
        if (hex.Length is >= 2 and <= 6 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp) && cp is > 0x1F and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF))
            return char.ConvertFromUtf32(cp);
        return t.Length <= 2 ? t : null; // one character (or a surrogate pair)
    }

    // ---------------------------------------------------------------- date and time

    /// <summary>The formats of the Date and Time dialog for a given moment, in Hebrew, including the Hebrew calendar.</summary>
    public static IReadOnlyList<UiChoice> DateFormats(DateTime now)
    {
        var he = CultureInfo.GetCultureInfo("he-IL");
        var hebrew = (CultureInfo)he.Clone();
        hebrew.DateTimeFormat.Calendar = new HebrewCalendar();
        var list = new List<string>
        {
            now.ToString("dd'/'MM'/'yyyy", he),
            now.ToString("d'/'M'/'yy", he),
            now.ToString("d בMMMM yyyy", he),
            now.ToString("dddd, d בMMMM yyyy", he),
            now.ToString("MMMM yyyy", he),
            now.ToString("D", hebrew),
            now.ToString("d MMMM yyyy", hebrew),
            now.ToString("dd'/'MM'/'yyyy HH:mm", he),
            now.ToString("HH:mm", he),
            now.ToString("HH:mm:ss", he),
            now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            now.ToString("MMMM d, yyyy", CultureInfo.GetCultureInfo("en-US")),
        };
        return list.Distinct().Select(x => new UiChoice(x, x)).ToList();
    }

    // ---------------------------------------------------------------- text from a file

    public const string TextFileFilter = "קובצי טקסט (*.txt;*.csv;*.md)|*.txt;*.csv;*.md|כל הקבצים (*.*)|*.*";

    public static bool InsertTextFile(EditorApp a)
    {
        var path = a.Host.PickFileToOpen("הוספת טקסט מקובץ", TextFileFilter);
        if (path is null) return false;
        var text = a.Host.ReadTextFile(path);
        if (text is null) { a.Host.ShowMessage("הוספת קובץ", "לא ניתן לקרוא את הקובץ כטקסט. נתמכים קובצי טקסט פשוט (UTF-8, UTF-16 או Windows-1255); קובצי Word עדיין לא נתמכים.", true); return false; }
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
        if (text.Length == 0) { a.Host.ShowMessage("הוספת קובץ", "הקובץ ריק."); return false; }
        var s = a.Session;
        if (s.TextEdit is not null) { TextEditor.Paste(s, text); return true; }
        // A new text box filling the page margins; text that does not fit shows the overflow mark.
        var page = s.ActivePage; var setup = s.Document.PageSetup; var m = page.Margins;
        var frame = EditorActions.InsertTextBox(s, new EmuRect(m.Outside, m.Top, setup.Width - m.Outside - m.Inside, setup.Height - m.Top - m.Bottom));
        s.Execute(new StoryEditCommand(frame.StoryId, "הוספת קובץ", st => StoryText.Insert(st, StoryText.Start, text, StoryText.FormatAt(st, StoryText.Start) ?? EditorActions.DefaultCharacterFormat(s.Document))));
        s.History.SealLast();
        s.Select(frame.Id);
        return true;
    }

    // ---------------------------------------------------------------- business information

    public static readonly (string Key, string Label, Func<BusinessInfo, string> Get, Func<BusinessInfo, string, BusinessInfo> Set)[] BusinessFields =
    [
        ("IndividualName", "שם", b => b.IndividualName, (b, v) => b with { IndividualName = v }),
        ("JobTitle", "תפקיד", b => b.JobTitle, (b, v) => b with { JobTitle = v }),
        ("OrganizationName", "שם הארגון", b => b.OrganizationName, (b, v) => b with { OrganizationName = v }),
        ("Address", "כתובת", b => b.Address, (b, v) => b with { Address = v }),
        ("Phone", "טלפון", b => b.Phone, (b, v) => b with { Phone = v }),
        ("Fax", "פקס", b => b.Fax, (b, v) => b with { Fax = v }),
        ("Email", "דואר אלקטרוני", b => b.Email, (b, v) => b with { Email = v }),
        ("Website", "אתר אינטרנט", b => b.Website, (b, v) => b with { Website = v }),
        ("Tagline", "סיסמה או מוטו", b => b.Tagline, (b, v) => b with { Tagline = v }),
    ];

    public static IReadOnlyList<UiChoice> BusinessChoices(Publication doc)
    {
        var b = doc.BusinessInfo;
        var list = new List<UiChoice> { new("edit", "עריכת פרטי העסק...") };
        foreach (var f in BusinessFields)
            if (f.Get(b).Length > 0) list.Add(new(f.Key, $"{f.Label}: {f.Get(b).Replace('\n', ' ')}"));
        if (BusinessCard(b).Length > 0) list.Add(new("card", "כל הפרטים (כרטיס ביקור)"));
        return list;
    }

    static string BusinessCard(BusinessInfo b) =>
        string.Join("\n", new[] { b.IndividualName, b.JobTitle, b.OrganizationName, b.Address, b.Phone.Length > 0 ? "טלפון: " + b.Phone : "",
            b.Fax.Length > 0 ? "פקס: " + b.Fax : "", b.Email, b.Website }.Where(x => x.Length > 0));

    /// <summary>Shows the business information dialog; returns whether anything changed.</summary>
    public static bool EditBusinessInfo(EditorApp a)
    {
        var b = a.Session.Document.BusinessInfo;
        var fields = BusinessFields.Select(f => new FormField(f.Key, f.Label, f.Key == "Address" ? FieldKind.MultilineText : FieldKind.Text, f.Get(b))).ToList();
        if (a.Host.ShowForm("פרטי עסק", fields) is not { } r || r.Changed(fields).Count == 0) return false;
        var nb = BusinessFields.Aggregate(b, (acc, f) => f.Set(acc, r.Get(f.Key).Replace("\r\n", "\n").Trim()));
        a.Session.Execute(new SetDocumentValueCommand<BusinessInfo>("פרטי עסק", d => d.BusinessInfo, (d, v) => d.BusinessInfo = v, nb));
        a.Session.History.SealLast();
        return true;
    }

    public static bool InsertBusinessInfo(EditorApp a, string? key)
    {
        var s = a.Session;
        if (key is null or "edit") return EditBusinessInfo(a);
        var b = s.Document.BusinessInfo;
        string value = key == "card" ? BusinessCard(b) : BusinessFields.FirstOrDefault(f => f.Key == key).Get?.Invoke(b) ?? "";
        if (value.Length == 0)
        {
            if (!EditBusinessInfo(a)) return false;
            b = s.Document.BusinessInfo;
            value = key == "card" ? BusinessCard(b) : BusinessFields.First(f => f.Key == key).Get(b);
            if (value.Length == 0) return false;
        }
        InsertText(s, value);
        return true;
    }

    // ---------------------------------------------------------------- hyperlinks

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")] private static partial Regex EmailRx();

    /// <summary>Completes an address as Publisher does: "a@b.c" becomes mailto:, "www.x" gets https://.</summary>
    public static string NormalizeAddress(string address)
    {
        var t = address.Trim();
        if (t.Length == 0 || t.StartsWith('#')) return t;
        if (EmailRx().IsMatch(t) && !t.Contains(':')) return "mailto:" + t;
        if (!Regex.IsMatch(t, @"^[a-zA-Z][a-zA-Z0-9+.-]*:")) return "https://" + t;
        return t;
    }

    static (bool Same, T? Value) Common<T>(IEnumerable<T> values)
    {
        var v = values.Distinct().ToList();
        return v.Count == 1 ? (true, v[0]) : (false, default);
    }

    /// <summary>The Insert Hyperlink dialog: the address (or a bookmark), and the text to show when nothing is selected.</summary>
    public static bool HyperlinkDialog(EditorApp a)
    {
        var s = a.Session;
        bool insertNew = s.TextEdit is { HasRange: false };
        var current = insertNew ? null : Common(EditorActions.SelectedRunFormatsOf(s).Select(f => f.Hyperlink)) is (true, { } h) ? h : null;
        var marks = Bookmarks(s.Document).Select(b => b.Name).Distinct().ToList();
        var fields = new List<FormField>();
        if (insertNew) fields.Add(FormField.Text("text", "טקסט להצגה:", ""));
        fields.Add(FormField.Text("address", "כתובת (אתר או דואר אלקטרוני):", current is { } c && !c.StartsWith('#') ? c : ""));
        if (marks.Count > 0)
            fields.Add(FormField.Choice("bookmark", "או סימניה בפרסום:", current is { } c2 && c2.StartsWith('#') ? c2[1..] : "",
                [new("", "(ללא)"), .. marks.Select(m => new UiChoice(m, m))]));
        fields.Add(FormField.Note("הקישורים פעילים בקובץ PDF שמיוצא מהפרסום."));
        List<FormButton> buttons = current is null ? [FormExtensions.Ok] : [FormExtensions.Ok, new("remove", "הסרת הקישור")];
        if (a.Host.ShowForm("הוספת קישור", fields, buttons) is not { } r) return false;
        if (r.Button == "remove") return SetHyperlink(s, null);
        var target = r.Get("bookmark") is { Length: > 0 } bm ? "#" + bm : NormalizeAddress(r.Get("address"));
        if (target.Length == 0) return false;
        if (insertNew)
        {
            var text = r.Get("text").Trim();
            if (text.Length == 0) text = target.StartsWith("mailto:") ? target[7..] : target.StartsWith('#') ? target[1..] : target;
            InsertText(s, text, f => Linked(f, target));
            return true;
        }
        return SetHyperlink(s, target);
    }

    static CharacterFormat Linked(CharacterFormat f, string? target) => target is null
        ? f with { Hyperlink = null, Color = f.Color is SchemeColor { Slot: SchemeSlot.Hyperlink } ? new SchemeColor(SchemeSlot.Text) : f.Color, Underline = f.Hyperlink is not null ? UnderlineStyle.None : f.Underline }
        : f with { Hyperlink = target, Color = new SchemeColor(SchemeSlot.Hyperlink), Underline = UnderlineStyle.Single };

    /// <summary>Makes the selected text (or the selected boxes' text) a link to <paramref name="target"/>; null removes links.</summary>
    public static bool SetHyperlink(EditorSession s, string? target)
    {
        if (target is null && EditorActions.SelectedRunFormatsOf(s).All(f => f.Hyperlink is null)) return false;
        return EditorActions.FormatText(s, target is null ? "הסרת קישור" : "קישור", f => target is null && f.Hyperlink is null ? f : Linked(f, target));
    }

    // ---------------------------------------------------------------- bookmarks

    public sealed record BookmarkInfo(string Name, int PageIndex, Shape Host, ObjectId StoryId, TextPosition At);

    public static List<BookmarkInfo> Bookmarks(Publication doc)
    {
        var list = new List<BookmarkInfo>();
        foreach (var (page, host, id) in FindReplace.Stories(doc))
        {
            var story = doc.Stories[id];
            var seen = new HashSet<string>();
            for (int p = 0; p < story.Paragraphs.Count; p++)
            {
                int offset = 0;
                foreach (var run in story.Paragraphs[p].Runs)
                {
                    if (run.Format.Bookmark is { } n && seen.Add(n)) list.Add(new(n, page, host, id, new(p, offset)));
                    offset += run.Text.Length;
                }
            }
        }
        return list;
    }

    [GeneratedRegex(@"^\p{L}[\p{L}\p{N}_]{0,39}$")] private static partial Regex BookmarkNameRx();
    public static bool IsValidBookmarkName(string name) => BookmarkNameRx().IsMatch(name);

    /// <summary>Puts a bookmark on the selection (or the word at the caret). A name already used moves here.</summary>
    public static bool AddBookmark(EditorSession s, string name)
    {
        if (s.TextEdit is not { } e || !IsValidBookmarkName(name)) return false;
        var story = s.Document.Stories[e.StoryId];
        var (from, to) = e.HasRange ? (e.From, e.To) : StoryText.WordAt(story, e.Caret);
        var para = story.Paragraphs[to.Paragraph].PlainText;
        while (to > from && to.Offset > 0 && char.IsWhiteSpace(para[to.Offset - 1])) to = to with { Offset = to.Offset - 1 };
        if (from == to) return false;
        using (s.History.BeginTransaction("סימניה"))
        {
            DeleteBookmark(s, name);
            s.Execute(new StoryEditCommand(e.StoryId, "סימניה", st => StoryText.Format(st, from, to, f => f with { Bookmark = name })));
        }
        s.History.SealLast();
        return true;
    }

    public static bool DeleteBookmark(EditorSession s, string name)
    {
        var ids = Bookmarks(s.Document).Where(b => b.Name == name).Select(b => b.StoryId).Distinct().ToList();
        foreach (var id in ids)
            s.Execute(new StoryEditCommand(id, "מחיקת סימניה", st => StoryText.Format(st, StoryText.Start, StoryText.End(st), f => f.Bookmark == name ? f with { Bookmark = null } : f)));
        return ids.Count > 0;
    }

    public static bool GoToBookmark(EditorSession s, string name)
    {
        if (Bookmarks(s.Document).FirstOrDefault(b => b.Name == name) is not { } b) return false;
        var story = s.Document.Stories[b.StoryId];
        var end = b.At;
        // Select the bookmarked text.
        int p = b.At.Paragraph, off = 0;
        foreach (var run in story.Paragraphs[p].Runs)
        {
            if (off + run.Text.Length > b.At.Offset && run.Format.Bookmark == name) end = new(p, off + run.Text.Length);
            else if (off >= b.At.Offset && run.Format.Bookmark != name) break;
            off += run.Text.Length;
        }
        FindReplace.Show(s, new FindMatch(b.PageIndex, b.Host, b.StoryId, b.At, end));
        return true;
    }

    public static bool BookmarkDialog(EditorApp a)
    {
        var s = a.Session;
        var marks = Bookmarks(s.Document).Select(b => b.Name).Distinct().ToList();
        var suggestion = s.TextEdit is { } e ? Regex.Replace(TextEditor.SelectedText(s).Trim(), @"[^\p{L}\p{N}_]+", "_").Trim('_') : "";
        if (suggestion.Length > 40) suggestion = suggestion[..40];
        var fields = new List<FormField>
        {
            FormField.Choice("name", "שם הסימניה:", IsValidBookmarkName(suggestion) ? suggestion : "", marks.Select(m => new UiChoice(m, m)).ToList(), editable: true),
            FormField.Note("שם מתחיל באות, בלי רווחים (אותיות, ספרות וקו תחתון). הסימניה מסמנת את הטקסט הנבחר, או את המילה שבמקום הסמן."),
        };
        var buttons = new List<FormButton>();
        if (s.TextEdit is not null) buttons.Add(new("add", "הוספה"));
        if (marks.Count > 0) { buttons.Add(new("goto", "מעבר")); buttons.Add(new("delete", "מחיקה")); }
        if (buttons.Count == 0) { a.Host.ShowMessage("סימניה", "כדי להוסיף סימניה יש לבחור טקסט בתיבת טקסט."); return false; }
        if (a.Host.ShowForm("סימניה", fields, buttons) is not { } r) return false;
        var name = r.Get("name").Trim();
        switch (r.Button)
        {
            case "add":
                if (!IsValidBookmarkName(name)) { a.Host.ShowMessage("סימניה", "שם הסימניה אינו תקין.", true); return false; }
                if (!AddBookmark(s, name)) { a.Host.ShowMessage("סימניה", "אין טקסט לסמן במקום הסמן.", true); return false; }
                return true;
            case "goto": return GoToBookmark(s, name);
            case "delete":
                bool done; using (s.History.BeginTransaction("מחיקת סימניה")) done = DeleteBookmark(s, name);
                s.History.SealLast();
                return done;
        }
        return false;
    }

    // ---------------------------------------------------------------- WordArt

    public sealed record WordArtStyle(string Id, string Label, ColorRef Fill, ColorRef? Outline, double OutlineWidth, ColorRef? Shadow);

    public static readonly WordArtStyle[] WordArtStyles =
    [
        new("fill", "מילוי בצבע הדגשה", new SchemeColor(SchemeSlot.Accent1), null, 0, null),
        new("outline", "קו מתאר בלבד", new SchemeColor(SchemeSlot.Background), new SchemeColor(SchemeSlot.Accent1), 1.5, null),
        new("shadow", "מילוי עם צל", new SchemeColor(SchemeSlot.Accent1), null, 0, new RgbColor(128, 128, 128)),
        new("outlineShadow", "מילוי, קו מתאר וצל", new SchemeColor(SchemeSlot.Accent2), new SchemeColor(SchemeSlot.Text), 1, new RgbColor(160, 160, 160)),
        new("dark", "טקסט כהה עם צל צבעוני", new SchemeColor(SchemeSlot.Text), null, 0, new SchemeColor(SchemeSlot.Accent3)),
        new("accent", "מילוי בהיר וקו מתאר עבה", new SchemeColor(SchemeSlot.Accent3), new SchemeColor(SchemeSlot.Accent1), 2.5, null),
    ];

    static CharacterFormat Styled(CharacterFormat f, WordArtStyle w) =>
        f with { Color = w.Fill, OutlineColor = w.Outline, OutlineWidthPoints = w.OutlineWidth, ShadowColor = w.Shadow };

    /// <summary>
    /// WordArt: with text selected (or text boxes selected) the style goes on that text; otherwise a new text box
    /// with large text in the style, ready to type over. (Microtay's WordArt is styled text in a text box; Publisher's
    /// WordArt shapes, warps and 3-D are not available.)
    /// </summary>
    public static bool WordArt(EditorSession s, string? styleId)
    {
        var w = WordArtStyles.FirstOrDefault(x => x.Id == styleId) ?? WordArtStyles[0];
        bool hasText = s.TextEdit is { HasRange: true } || (s.TextEdit is null && s.SelectedShapes.Any(x => TextEditor.StoryOf(x) is not null));
        if (hasText) return EditorActions.FormatText(s, "WordArt", f => Styled(f, w));
        TextEditor.End(s);
        TextFrame frame;
        using (s.History.BeginTransaction("WordArt"))
        {
            frame = InsertText(s, "הטקסט שלך כאן", f => Styled(f with { SizePoints = 40, ComplexScriptSizePoints = 40, Bold = true, ComplexScriptBold = true }, w), widthCm: 14)!;
            var story = s.Document.Stories[frame.StoryId];
            s.Execute(new SetParagraphFormatsCommand(new Dictionary<Paragraph, ParagraphFormat> { [story.Paragraphs[0]] = story.Paragraphs[0].Format with { Alignment = ParagraphAlignment.Center } }, "WordArt"));
        }
        s.History.SealLast();
        TextEditor.Begin(s, frame, StoryText.Start);
        TextEditor.SelectAll(s);
        return true;
    }
}
