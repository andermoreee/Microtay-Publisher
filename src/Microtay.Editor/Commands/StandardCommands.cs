using Microtay.Document;
using Microtay.History;
using static Microtay.Editor.EditorActions;

namespace Microtay.Editor.Commands;

/// <summary>
/// All commands of the application. Ids are Publisher's control ids (Phase 1 inventory) so that the ribbon can be
/// checked against Publisher's; Microtay-only commands start with "Mtp".
/// </summary>
public static class StandardCommands
{
    const string Later = "גרסה עתידית (לא בגרסה זו)";

    static EditorSession S(EditorApp a) => a.Session;
    static bool HasTextOrEditing(EditorApp a) => S(a).TextEdit is not null || EditorActions.HasText(S(a));

    static void FontDialog(EditorApp a)
    {
        var fields = TextTools.FontFields(S(a));
        if (a.Host.ShowForm("גופן", fields) is { } r) TextTools.ApplyFont(S(a), fields, r);
    }

    static void ParagraphDialog(EditorApp a)
    {
        var fields = TextTools.ParagraphFields(S(a));
        if (a.Host.ShowForm("פסקה", fields) is { } r) TextTools.ApplyParagraph(S(a), fields, r);
    }

    static readonly (int R, int C)[] TableSizes = [(2, 2), (3, 3), (4, 4), (3, 5), (5, 3), (6, 4), (8, 5), (10, 6)];

    /// <summary>"3x4" (also with × or *) → 3 rows, 4 columns.</summary>
    public static (int Rows, int Cols)? ParseTableSize(string text)
    {
        var parts = text.Split(['x', 'X', '×', '*'], StringSplitOptions.TrimEntries);
        return parts.Length == 2 && int.TryParse(parts[0], out var r) && int.TryParse(parts[1], out var c) && r is >= 1 and <= 100 && c is >= 1 and <= 50
            ? (r, c) : null;
    }

    static bool HasSelection(EditorApp a) => a.Session.HasSelection;
    static bool CanCopy(EditorApp a) => a.Session.TextEdit is { } e ? e.HasRange : a.Session.HasSelection;
    static bool HasText(EditorApp a) => EditorActions.HasText(a.Session);
    static bool Single<T>(EditorApp a) where T : Shape => a.Session.SelectedShapes is [T];

    public static CommandRegistry Create()
    {
        var r = new CommandRegistry();
        void Add(UiCommand c) => r.Add(c);
        void Planned(string id, string label, string phase, ControlKind kind = ControlKind.Button, string? icon = null) =>
            r.Add(new UiCommand { Id = id, Label = label, PlannedFor = phase, Kind = kind, Icon = icon });

        // ---------------------------------------------------------------- File and quick access
        Add(new() { Id = "FileNewDefault", Label = "חדש", Shortcut = "Ctrl+N", Icon = "new", Description = "פרסום ריק חדש בגודל A4.",
            Execute = (a, _) => a.New(PageSetup.A4Portrait) });
        Add(new() { Id = "MtpNewFromSize", Label = "פרסום ריק", Kind = ControlKind.Gallery, Icon = "new",
            Choices = _ => Catalogs.PageSizes.Select(p => new UiChoice(p.Id, p.Label)).ToList(),
            Execute = (a, arg) =>
            {
                var p = Catalogs.PageSizes.First(x => x.Id == (arg ?? "A4"));
                a.New(new PageSetup(Emu.FromCentimeters(p.WidthCm), Emu.FromCentimeters(p.HeightCm)));
            } });
        Add(new() { Id = "FileOpenUsingBackstage", Label = "פתיחה", Shortcut = "Ctrl+O", Icon = "open",
            Description = "פתיחת פרסום של Microtay ‏(‎.mtp‎) או ייבוא פרסום של Microsoft Publisher ‏(‎.pub‎).", Execute = (a, _) => a.Open() });
        Add(new() { Id = "FileSave", Label = "שמירה", Shortcut = "Ctrl+S", Icon = "save",
            Description = "פרסום שיובא מ-‎.pub‎ נשמר כקובץ ‎.mtp‎ חדש; הקובץ המקורי אינו משתנה.", Execute = (a, _) => a.Save() });
        Add(new() { Id = "FileSaveAs", Label = "שמירה בשם", Shortcut = "F12", Icon = "saveas", Execute = (a, _) => a.SaveAs() });
        Add(new() { Id = "MtpExportPdf", Label = "ייצוא ל-PDF (טיוטה)", Icon = "pdf",
            Description = "ייצוא טיוטה: הטקסט נשאר בר-חיפוש, אבל גופני CFF (למשל David CLM) מוטמעים כ-Type 3, ואין CMYK או PDF/X. ייצוא לדפוס מקצועי מתוכנן (ADR-0008).",
            Execute = (a, _) => a.ExportPdf() });
        Add(new() { Id = "MtpExportImage", Label = "שמירה כתמונה", Icon = "picture",
            Description = "שמירת העמוד הנוכחי או כל העמודים כקובצי PNG או JPEG.", Execute = (a, _) => a.ExportImages() });
        Add(new() { Id = "FilePrint", Label = "הדפסה", Shortcut = "Ctrl+P", Icon = "print",
            Description = "הדפסה דרך תיבת ההדפסה של Windows: בחירת מדפסת, עמודים ועותקים. העמודים מודפסים כתמונה ב-300 DPI; עמוד גדול מהנייר מוקטן כדי להיכנס.",
            Execute = (a, _) => a.Print() });
        Add(new() { Id = "MtpImportReport", Label = "דוח תאימות", Icon = "report",
            Description = "מה יובא מקובץ ה-Publisher ומה עדיין לא נתמך.",
            CanExecute = a => a.Session.ImportReport is not null, Execute = (a, _) => a.Host.ShowImportReport(a.Session) });
        Add(new() { Id = "Undo", Label = "ביטול", Shortcut = "Ctrl+Z", Icon = "undo", CanExecute = a => S(a).History.CanUndo,
            Execute = (a, _) => S(a).History.Undo() });
        Add(new() { Id = "Redo", Label = "ביצוע חוזר", Shortcut = "Ctrl+Y", Icon = "redo", CanExecute = a => S(a).History.CanRedo,
            Execute = (a, _) => S(a).History.Redo() });

        // ---------------------------------------------------------------- Home: clipboard
        Add(new() { Id = "PasteMenu", Label = "הדבקה", Shortcut = "Ctrl+V", Icon = "paste",
            CanExecute = a => S(a).TextEdit is not null || EditorClipboard.Content is not null, Execute = (a, _) => a.Paste() });
        Add(new() { Id = "Cut", Label = "גזירה", Shortcut = "Ctrl+X", Icon = "cut", CanExecute = CanCopy, Execute = (a, _) => a.Cut() });
        Add(new() { Id = "Copy", Label = "העתקה", Shortcut = "Ctrl+C", Icon = "copy", CanExecute = CanCopy, Execute = (a, _) => a.Copy() });
        Add(new() { Id = "MtpDuplicate", Label = "שכפול", Shortcut = "Ctrl+D", Icon = "copy", CanExecute = a => a.Session.TextEdit is null && a.Session.HasSelection, Execute = (a, _) => Duplicate(S(a)) });
        Add(new() { Id = "FormatPainter", Label = "מברשת עיצוב", Kind = ControlKind.ToggleButton, Icon = "painter", Shortcut = "Ctrl+Shift+C",
            Description = "העתקת העיצוב של הבחירה. אחר כך בוחרים טקסט או אובייקט, והעיצוב מוחל עליו. לחיצה נוספת מבטלת.",
            CanExecute = a => S(a).FormatPainter is not null || EditorActions.HasText(S(a)) || S(a).SelectedShapes.Count > 0,
            IsChecked = a => S(a).FormatPainter is not null,
            Execute = (a, _) => { if (S(a).FormatPainter is not null) { S(a).FormatPainter = null; } else TextTools.PickUpFormat(S(a)); } });
        Add(new() { Id = "MtpPasteFormat", Label = "הדבקת עיצוב", Icon = "painter", Shortcut = "Ctrl+Shift+V",
            Description = "החלת העיצוב שהועתק במברשת העיצוב על הבחירה.",
            CanExecute = a => S(a).FormatPainter is not null, Execute = (a, _) => TextTools.ApplyPaintedFormat(S(a)) });
        Add(new() { Id = "MtpDelete", Label = "מחיקה", ShortcutText = "Delete", Icon = "delete", CanExecute = CanCopy,
            Execute = (a, _) => { if (S(a).TextEdit is not null) TextEditor.DeleteSelection(S(a)); else DeleteSelection(S(a)); } });

        // ---------------------------------------------------------------- Home: font
        Add(new() { Id = "Font", Label = "גופן", Kind = ControlKind.ComboBox, CanExecute = HasText,
            Choices = _ => Catalogs.Fonts.Select(f => new UiChoice(f, f)).ToList(), CurrentValue = a => CommonFont(S(a)),
            Execute = (a, arg) => { if (!string.IsNullOrWhiteSpace(arg)) SetFont(S(a), arg.Trim()); } });
        Add(new() { Id = "FontSize", Label = "גודל גופן", Kind = ControlKind.ComboBox, CanExecute = HasText,
            Choices = _ => Catalogs.FontSizes.Select(v => new UiChoice(Catalogs.Format(v), Catalogs.Format(v))).ToList(),
            CurrentValue = a => Common(S(a), f => f.ComplexScriptSizePoints) is { } v ? Catalogs.Format(v) : null,
            Execute = (a, arg) => { if (Catalogs.TryParseNumber(arg, out var v)) SetFontSize(S(a), v); } });
        Add(new() { Id = "FontSizeIncrease", Label = "הגדלת גופן", Shortcut = "Ctrl+Shift+OemPeriod", ShortcutText = "Ctrl+Shift+>", Icon = "growfont",
            CanExecute = HasText, Execute = (a, _) => GrowFont(S(a), true) });
        Add(new() { Id = "FontSizeDecrease", Label = "הקטנת גופן", Shortcut = "Ctrl+Shift+OemComma", ShortcutText = "Ctrl+Shift+<", Icon = "shrinkfont",
            CanExecute = HasText, Execute = (a, _) => GrowFont(S(a), false) });
        Add(new() { Id = "ClearFormatting", Label = "ניקוי כל העיצוב", Icon = "clearformat", CanExecute = HasText, Execute = (a, _) => EditorActions.ClearFormatting(S(a)) });
        Add(new() { Id = "Bold", Label = "מודגש", Kind = ControlKind.ToggleButton, Shortcut = "Ctrl+B", Icon = "bold", CanExecute = HasText,
            IsChecked = a => AllRuns(S(a), f => f.Bold && f.ComplexScriptBold), Execute = (a, _) => ToggleBold(S(a)) });
        Add(new() { Id = "Italic", Label = "נטוי", Kind = ControlKind.ToggleButton, Shortcut = "Ctrl+I", Icon = "italic", CanExecute = HasText,
            IsChecked = a => AllRuns(S(a), f => f.Italic && f.ComplexScriptItalic), Execute = (a, _) => ToggleItalic(S(a)) });
        Add(new() { Id = "Underline", Label = "קו תחתון", Kind = ControlKind.ToggleButton, Shortcut = "Ctrl+U", Icon = "underline", CanExecute = HasText,
            IsChecked = a => AllRuns(S(a), f => f.Underline != UnderlineStyle.None), Execute = (a, _) => ToggleUnderline(S(a)) });
        Add(new() { Id = "Subscript", Label = "כתב תחתי", Kind = ControlKind.ToggleButton, Shortcut = "Ctrl+OemPlus", ShortcutText = "Ctrl+=", Icon = "subscript",
            CanExecute = HasText, IsChecked = a => AllRuns(S(a), f => f.Superscript < 0), Execute = (a, _) => ToggleSuperscript(S(a), false) });
        Add(new() { Id = "Superscript", Label = "כתב עילי", Kind = ControlKind.ToggleButton, Shortcut = "Ctrl+Shift+OemPlus", ShortcutText = "Ctrl+Shift+=", Icon = "superscript",
            CanExecute = HasText, IsChecked = a => AllRuns(S(a), f => f.Superscript > 0), Execute = (a, _) => ToggleSuperscript(S(a), true) });
        Add(new() { Id = "ChangeCaseGalleryPublisher", Label = "שינוי רישיות", Kind = ControlKind.Menu, Icon = "case", CanExecute = HasTextOrEditing,
            Description = "לאותיות לטיניות (ולכל כתב שיש בו רישיות). אין השפעה על עברית.",
            Choices = _ => [new("Sentence", "כמו במשפט."), new("Lower", "אותיות קטנות"), new("Upper", "אותיות רישיות"), new("Title", "רישית בתחילת כל מילה"), new("Toggle", "הפיכת רישיות")],
            Execute = (a, arg) => TextTools.ChangeCase(S(a), Enum.TryParse<TextCase>(arg, out var c) ? c : TextCase.Sentence) });
        Add(new() { Id = "CharacterSpacingGallery", Label = "מרווח תווים", Kind = ControlKind.Menu, Icon = "spacing", CanExecute = HasTextOrEditing,
            Choices = _ => [.. TextTools.SpacingPresets.Select(p => new UiChoice(p.Arg, p.Label)), new UiChoice("more", "אפשרויות נוספות...")],
            Execute = (a, arg) =>
            {
                if (arg == "more") { FontDialog(a); return; }
                TextTools.SetTracking(S(a), TextTools.SpacingPresets.FirstOrDefault(p => p.Arg == arg).Points);
            } });
        Add(new() { Id = "FontColorPicker", Label = "צבע גופן", Kind = ControlKind.Gallery, Icon = "fontcolor", CanExecute = HasText,
            Choices = _ => Catalogs.Colors(includeNone: false), Execute = (a, arg) => SetTextColor(S(a), Catalogs.ParseColor(arg ?? "rgb:000000")!) });
        Add(new() { Id = "FontDialog", Label = "גופן (תיבת דו-שיח)", Icon = "fontcolor", Shortcut = "Ctrl+Shift+F", CanExecute = HasTextOrEditing,
            Description = "כל הגדרות הגופן: גופן עברי ולטיני, גודל, סגנון, קו תחתון, צבע, מיקום, קנה מידה ומרווח תווים.",
            Execute = (a, _) => FontDialog(a) });

        // ---------------------------------------------------------------- Home: paragraph
        Add(new() { Id = "BulletsGallery", Label = "תבליטים", Kind = ControlKind.Gallery, Icon = "bullets", CanExecute = HasTextOrEditing,
            Choices = _ => TextTools.BulletChoices.Select(b => new UiChoice(b.Arg, b.Label)).ToList(),
            IsChecked = a => EditorActions.AllParagraphs(S(a), p => p.Format.List?.Kind == ListKind.Bullet),
            Execute = (a, arg) => { if (arg is null) TextTools.ToggleBullets(S(a)); else TextTools.SetList(S(a), arg == "none" ? null : new ListFormat(ListKind.Bullet) { Bullet = arg }); } });
        Add(new() { Id = "NumberingGallery", Label = "מספור", Kind = ControlKind.Gallery, Icon = "numbering", CanExecute = HasTextOrEditing,
            Choices = _ => [.. TextTools.NumberChoices.Select(n => new UiChoice(n.Arg, n.Label)), new UiChoice("start", "התחלה ממספר..."), new UiChoice("none", "ללא")],
            IsChecked = a => EditorActions.AllParagraphs(S(a), p => p.Format.List?.Kind == ListKind.Number),
            Execute = (a, arg) =>
            {
                if (arg is null) { TextTools.ToggleNumbering(S(a)); return; }
                if (arg == "none") { TextTools.SetList(S(a), null); return; }
                if (arg == "start")
                {
                    if (a.Host.Prompt("מספור", "להתחיל מהמספר:", "1") is { } t)
                        if (int.TryParse(t, out var n) && n is >= 0 and <= 9999) TextTools.SetListStart(S(a), n);
                        else a.Host.ShowMessage("מספור", "יש לכתוב מספר שלם בין 0 ל-9999.", isError: true);
                    return;
                }
                var c = TextTools.NumberChoices.First(x => x.Arg == arg);
                TextTools.SetList(S(a), new ListFormat(ListKind.Number) { Style = c.Style, Suffix = c.Suffix });
            } });
        Add(new() { Id = "OutdentClassic", Label = "הקטנת כניסה", Icon = "outdent", CanExecute = HasText, Execute = (a, _) => Indent(S(a), false) });
        Add(new() { Id = "IndentClassic", Label = "הגדלת כניסה", Icon = "indent", CanExecute = HasText, Execute = (a, _) => Indent(S(a), true) });
        Add(new() { Id = "TextDirectionRightToLeft", Label = "טקסט מימין לשמאל", Kind = ControlKind.ToggleButton, Icon = "rtl", CanExecute = HasText,
            IsChecked = a => AllParagraphs(S(a), p => IsRtl(p, S(a).Document)), Execute = (a, _) => SetDirection(S(a), true) });
        Add(new() { Id = "TextDirectionLeftToRight", Label = "טקסט משמאל לימין", Kind = ControlKind.ToggleButton, Icon = "ltr",
            CanExecute = HasText, IsChecked = a => AllParagraphs(S(a), p => !IsRtl(p, S(a).Document)), Execute = (a, _) => SetDirection(S(a), false) });
        Add(new() { Id = "TableColumnsGallery", Label = "עמודות", Kind = ControlKind.Gallery, Icon = "columns",
            CanExecute = Single<TextFrame>, Choices = _ => [new("1", "עמודה אחת"), new("2", "שתי עמודות"), new("3", "שלוש עמודות")],
            Execute = (a, arg) => S(a).Execute(new SetShapePropertyCommand<int>([S(a).Selection[0]], "עמודות",
                x => ((TextFrame)x).Columns, (x, v) => ((TextFrame)x).Columns = v, _ => int.Parse(arg ?? "1"))) });
        Add(new() { Id = "ParagraphMarks", Label = "סימני עיצוב", Kind = ControlKind.ToggleButton, Icon = "pilcrow", Shortcut = "Ctrl+Shift+Y",
            Description = "הצגת סימני פסקה (¶), מעברי שורה (↵) ורווחים (·). הסימנים לא מודפסים.",
            IsChecked = a => S(a).View.ShowFormattingMarks, Execute = (a, _) => S(a).View.ShowFormattingMarks = !S(a).View.ShowFormattingMarks });
        foreach (var (id, label, align, key, icon) in new[]
                 {
                     ("AlignRight", "יישור לימין", PhysicalAlignment.Right, "Ctrl+R", "alignright"),
                     ("AlignCenter", "מרכוז", PhysicalAlignment.Center, "Ctrl+E", "aligncenter"),
                     ("AlignLeft", "יישור לשמאל", PhysicalAlignment.Left, "Ctrl+L", "alignleft"),
                     ("AlignJustify", "יישור לשני הצדדים", PhysicalAlignment.Justify, "Ctrl+J", "justify"),
                     ("DistributeAllLinesParagraph", "פיזור", PhysicalAlignment.Distribute, "Ctrl+Shift+J", "distribute"),
                 })
            Add(new() { Id = id, Label = label, Kind = ControlKind.ToggleButton, Shortcut = key, Icon = icon, CanExecute = HasText,
                IsChecked = a => AllParagraphs(S(a), p => ToPhysical(p.Format.Alignment, IsRtl(p, S(a).Document)) == align),
                Execute = (a, _) => SetAlignment(S(a), align) });
        Add(new() { Id = "LineSpacingGalleryPowerPoint", Label = "מרווח שורות", Kind = ControlKind.Gallery, Icon = "linespacing", CanExecute = HasText,
            Choices = _ => Catalogs.LineSpacings.Select(v => new UiChoice(Catalogs.Format(v), Catalogs.Format(v))).ToList(),
            Execute = (a, arg) => { if (Catalogs.TryParseNumber(arg, out var v)) SetLineSpacing(S(a), v); } });
        Add(new() { Id = "ParagraphSpacing", Label = "מרווח פסקאות", Kind = ControlKind.Menu, Icon = "linespacing", CanExecute = HasTextOrEditing,
            Choices = _ => [.. TextTools.ParagraphSpacingChoices.Select(c => new UiChoice(c.Arg, c.Label)), new UiChoice("more", "אפשרויות מרווח נוספות...")],
            Execute = (a, arg) => { if (arg == "more") ParagraphDialog(a); else TextTools.SetParagraphSpacing(S(a), arg ?? "none"); } });
        Add(new() { Id = "ParagraphDialog", Label = "פסקה (תיבת דו-שיח)", Icon = "align", CanExecute = HasTextOrEditing,
            Description = "יישור, כיוון, כניסות, רווחים לפני ואחרי ומרווח שורות.",
            Execute = (a, _) => ParagraphDialog(a) });
        Add(new() { Id = "ParagraphStylesGallery", Label = "סגנונות", Kind = ControlKind.Gallery, Icon = "styles", CanExecute = a => EditorActions.HasText(S(a)),
            Description = "החלת סגנון על הפסקאות הנבחרות (או על כל הטקסט בתיבות הנבחרות).",
            Choices = a => StyleActions.Available(S(a).Document).Select(st => new UiChoice(st.Name, st.Name)).ToList(),
            CurrentValue = a => StyleActions.Current(S(a)),
            Execute = (a, arg) => { if (arg is not null) StyleActions.Apply(S(a), arg); } });
        Add(new() { Id = "MtpNewStyle", Label = "סגנון חדש", Icon = "styles", CanExecute = a => EditorActions.HasText(S(a)),
            Description = "יצירת סגנון מהעיצוב של הטקסט הנבחר.",
            Execute = (a, _) =>
            {
                var name = a.Host.Prompt("סגנון חדש", "שם הסגנון:", "");
                if (name is null) return;
                if (!StyleActions.NewFromSelection(S(a), name)) a.Host.ShowMessage("סגנון חדש", "יש לתת שם שאינו קיים כבר בפרסום.", isError: true);
            } });
        Add(new() { Id = "MtpUpdateStyle", Label = "עדכון סגנון לפי הבחירה", Icon = "styles", CanExecute = a => StyleActions.Current(S(a)) is not null,
            Description = "הגדרת הסגנון הנוכחי מחדש לפי עיצוב הטקסט הנבחר, ועדכון כל הפסקאות שמשתמשות בו.",
            Execute = (a, _) => StyleActions.UpdateFromSelection(S(a)) });

        // ---------------------------------------------------------------- Home/Insert: objects
        Add(new() { Id = "TextBoxInsert", Label = "תיבת טקסט", Kind = ControlKind.ToggleButton, Icon = "textbox",
            Description = "גרור על העמוד כדי לצייר תיבת טקסט.", IsChecked = a => S(a).Tool == EditorTool.TextBox,
            Execute = (a, _) => S(a).Tool = S(a).Tool == EditorTool.TextBox ? EditorTool.Select : EditorTool.TextBox });
        Add(new() { Id = "TextBoxInsertVertical", Label = "תיבת טקסט אנכית", Kind = ControlKind.ToggleButton, Icon = "textboxvertical",
            Description = "ציור תיבת טקסט שהטקסט בה מסובב ב-90° (נקרא מלמעלה למטה).",
            IsChecked = a => S(a).Tool == EditorTool.VerticalTextBox,
            Execute = (a, _) => { S(a).Tool = S(a).Tool == EditorTool.VerticalTextBox ? EditorTool.Select : EditorTool.VerticalTextBox; S(a).OnChanged(); } });
        Add(new() { Id = "MtpVerticalText", Label = "טקסט אנכי", Kind = ControlKind.ToggleButton, Icon = "textboxvertical",
            Description = "מסובב את הטקסט שבתיבה ב-90° או מחזיר אותו לכיוון רגיל.",
            CanExecute = a => S(a).SelectedShapes.OfType<TextFrame>().Any() || S(a).TextEdit is not null,
            IsChecked = a => ObjectTools.IsVertical(S(a)), Execute = (a, _) => ObjectTools.ToggleVerticalText(S(a)) });
        Add(new() { Id = "PictureInsertFromFile", Label = "תמונות", Icon = "picture", Description = "הוספת תמונה מקובץ.", Execute = (a, _) => a.InsertPictureFromFile() });
        Add(new() { Id = "InsertPictureDialog", Label = "תמונות", Icon = "picture", Execute = (a, _) => a.InsertPictureFromFile() });
        Add(new() { Id = "EmptyPictureInsert", Label = "מציין מיקום לתמונה", Kind = ControlKind.ToggleButton, Icon = "pictureplaceholder",
            IsChecked = a => S(a).Tool == EditorTool.PicturePlaceholder,
            Execute = (a, _) => S(a).Tool = S(a).Tool == EditorTool.PicturePlaceholder ? EditorTool.Select : EditorTool.PicturePlaceholder });
        Add(new() { Id = "ShapesInsertGallery", Label = "צורות", Kind = ControlKind.Gallery, Icon = "shapes",
            Choices = _ => Catalogs.ShapePresets.Select(p => new UiChoice(p.Preset, p.Label, "shape-" + p.Preset)).ToList(),
            IsChecked = a => S(a).Tool == EditorTool.Shape,
            Execute = (a, arg) => { S(a).ShapePreset = arg ?? "rect"; S(a).Tool = EditorTool.Shape; } });
        Add(new() { Id = "TableInsertGallery", Label = "טבלה", Kind = ControlKind.Gallery, Icon = "table",
            Description = "הוספת טבלה לעמוד. בחרו גודל, או \"הוספת טבלה...\" למספר שורות ועמודות אחר.",
            Choices = _ => [.. TableSizes.Select(z => new UiChoice($"{z.R}x{z.C}", $"{z.R} שורות × {z.C} עמודות", "table")), new UiChoice("custom", "הוספת טבלה...", "table")],
            Execute = (a, arg) =>
            {
                if (arg is null or "custom")
                {
                    arg = a.Host.Prompt("הוספת טבלה", "מספר שורות × עמודות (לדוגמה 3x4):", "3x3");
                    if (arg is null) return;
                }
                if (ParseTableSize(arg) is { } size) TableActions.Insert(S(a), size.Rows, size.Cols);
                else a.Host.ShowMessage("הוספת טבלה", "יש לכתוב שורות ועמודות בצורה 3x4 (עד 100 שורות ו-50 עמודות).", isError: true);
            } });
        Planned("ClipArtInsertDialog", "תמונות מקוונות", "גרסה עתידית; לא יכלול תוכן של Microsoft", icon: "online");

        // ---------------------------------------------------------------- Table tools (contextual tabs)
        static bool InTable(EditorApp a) => TableActions.Current(a.Session) is not null;
        void TableCmd(string id, string label, string icon, Func<EditorSession, bool> run, Func<EditorSession, bool>? can = null, string? description = null) =>
            Add(new() { Id = id, Label = label, Icon = icon, Description = description,
                CanExecute = a => InTable(a) && (can?.Invoke(S(a)) ?? true), Execute = (a, _) => run(S(a)) });
        TableCmd("TableRowsInsertAboveWord", "הוספה מעל", "rowabove", s => TableActions.InsertRow(s, below: false));
        TableCmd("TableRowsInsertBelowWord", "הוספה מתחת", "rowbelow", s => TableActions.InsertRow(s, below: true));
        TableCmd("TableColumnsInsertLeft", "הוספה משמאל", "colleft", s => TableActions.InsertColumn(s, left: true));
        TableCmd("TableColumnsInsertRight", "הוספה מימין", "colright", s => TableActions.InsertColumn(s, left: false));
        TableCmd("TableRowsDelete", "מחיקת שורות", "rowdelete", TableActions.DeleteRows);
        TableCmd("TableColumnsDelete", "מחיקת עמודות", "coldelete", TableActions.DeleteColumns);
        TableCmd("TableDelete", "מחיקת טבלה", "tabledelete", TableActions.DeleteTable);
        TableCmd("MergeCells", "מיזוג תאים", "mergecells", TableActions.Merge, TableActions.CanMerge,
            "מיזוג התאים הנבחרים לתא אחד. לבחירת כמה תאים: לחצו בתא אחד, ואז Shift+לחיצה בתא אחר.");
        TableCmd("SplitCells", "פיצול תאים", "splitcells", TableActions.Split, TableActions.CanSplit);
        foreach (var (v, vk, vl) in new[] { (VerticalTextAlignment.Top, 't', "למעלה"), (VerticalTextAlignment.Middle, 'm', "באמצע"), (VerticalTextAlignment.Bottom, 'b', "למטה") })
            foreach (var (h, hk, hl, hid) in new[] { (EditorActions.PhysicalAlignment.Right, 'r', "מימין", "Right"), (EditorActions.PhysicalAlignment.Center, 'c', "במרכז", "Center"), (EditorActions.PhysicalAlignment.Left, 'l', "משמאל", "Left") })
                Add(new() { Id = $"TableCellAlign{v}{hid}", Label = $"יישור {vl} {hl}", Icon = $"cell-{vk}{hk}", CanExecute = InTable,
                    IsChecked = a => TableActions.IsAligned(S(a), v, h), Execute = (a, _) => TableActions.AlignCells(S(a), v, h) });
        Add(new() { Id = "TableFillColorPicker", Label = "מילוי תאים", Kind = ControlKind.Gallery, Icon = "fill", CanExecute = InTable,
            Choices = _ => Catalogs.Colors(includeNone: true),
            Execute = (a, arg) => TableActions.FillCells(S(a), Catalogs.ParseColor(arg) is { } c ? Fill.Solid(c) : Fill.None) });

        // ---------------------------------------------------------------- Arrange
        Add(new() { Id = "TextWrappingGallery", Label = "גלישת טקסט", Kind = ControlKind.Gallery, Icon = "wrap", CanExecute = HasSelection,
            Description = "איך טקסט בתיבות טקסט שמאחורי האובייקט זורם סביבו. (\"צמוד\", \"דרך\" ועריכת נקודות גלישה עדיין לא מומשו.)",
            Choices = _ => [new("None", "ללא"), new("Square", "ריבוע"), new("TopAndBottom", "למעלה ולמטה")],
            CurrentValue = a => EditorActions.CurrentWrap(S(a))?.ToString(),
            Execute = (a, arg) => EditorActions.SetWrap(S(a), Enum.TryParse<TextWrap>(arg, out var w) ? w : TextWrap.None) });
        Add(new() { Id = "ObjectBringForwardMenu", Label = "הבאה קדימה", Kind = ControlKind.Menu, Icon = "bringforward", CanExecute = HasSelection,
            Choices = _ => [new("forward", "הבאה קדימה"), new("front", "הבאה לחזית")],
            Execute = (a, arg) => ChangeZOrder(S(a), arg == "front" ? ZOrderChange.BringToFront : ZOrderChange.BringForward) });
        Add(new() { Id = "ObjectSendBackwardMenu", Label = "שליחה אחורה", Kind = ControlKind.Menu, Icon = "sendbackward", CanExecute = HasSelection,
            Choices = _ => [new("backward", "שליחה אחורה"), new("back", "שליחה לרקע")],
            Execute = (a, arg) => ChangeZOrder(S(a), arg == "back" ? ZOrderChange.SendToBack : ZOrderChange.SendBackward) });
        Add(new() { Id = "ObjectAlignMenu", Label = "יישור", Kind = ControlKind.Menu, Icon = "align", CanExecute = HasSelection,
            Description = "אובייקט אחד מיושר לשולי העמוד; כמה אובייקטים מיושרים זה לזה.",
            Choices = _ =>
            [
                new("Right", "יישור לימין"), new("Center", "מרכוז אופקי"), new("Left", "יישור לשמאל"),
                new("Top", "יישור למעלה"), new("Middle", "מרכוז אנכי"), new("Bottom", "יישור למטה"),
                new("DistributeHorizontally", "פיזור אופקי"), new("DistributeVertically", "פיזור אנכי"),
            ],
            Execute = (a, arg) => Align(S(a), Enum.Parse<ObjectAlignment>(arg ?? "Left")) });
        Add(new() { Id = "ObjectsGroup", Label = "קיבוץ", Shortcut = "Ctrl+Shift+G", Icon = "group",
            CanExecute = a => S(a).SelectedShapes.Count >= 2, Execute = (a, _) => Group(S(a)) });
        Add(new() { Id = "ObjectsUngroup", Label = "פירוק קבוצה", Shortcut = "Ctrl+Shift+H", Icon = "ungroup",
            CanExecute = a => S(a).SelectedShapes.Any(x => x is GroupShape), Execute = (a, _) => Ungroup(S(a)) });
        Add(new() { Id = "ObjectRotateGallery", Label = "סיבוב", Kind = ControlKind.Gallery, Icon = "rotate", CanExecute = HasSelection,
            Choices = _ => [new("right90", "סיבוב ימינה ב-90°"), new("left90", "סיבוב שמאלה ב-90°"), new("fliph", "היפוך אופקי"), new("flipv", "היפוך אנכי")],
            Execute = (a, arg) =>
            {
                switch (arg)
                {
                    case "left90": Rotate(S(a), -90); break;
                    case "fliph": Flip(S(a), true); break;
                    case "flipv": Flip(S(a), false); break;
                    default: Rotate(S(a), 90); break;
                }
            } });
        Add(new() { Id = "MtpFind", Label = "חיפוש", Icon = "find", Shortcut = "Ctrl+F",
            Description = "חיפוש טקסט בכל תיבות הטקסט, הצורות והטבלאות בעמודים. אפשר להתעלם מניקוד. החיפוש ממשיך מהסמן ועובר לעמוד שבו נמצא הטקסט.",
            Execute = (a, _) => FindReplace.ShowDialog(a, replace: false) });
        Add(new() { Id = "ReplaceDialog", Label = "החלפה", Icon = "replace", Shortcut = "Ctrl+H",
            Description = "החלפת טקסט: החלפה אחת בכל פעם, או החלפת הכול כצעד ביטול אחד. הטקסט החדש מקבל את העיצוב של הטקסט שהוחלף.",
            Execute = (a, _) => FindReplace.ShowDialog(a, replace: true) });
        Add(new() { Id = "MtpFindNext", Label = "חיפוש הבא", Icon = "find", Shortcut = "F3",
            Description = "חוזר על החיפוש האחרון בלי לפתוח את תיבת הדו-שיח.",
            Execute = (a, _) =>
            {
                if (S(a).LastFind is not { } o) FindReplace.ShowDialog(a, replace: false);
                else if (!FindReplace.Next(S(a), o)) a.Host.ShowMessage("חיפוש", "הטקסט לא נמצא.");
            } });
        Add(new() { Id = "SelectMenu", Label = "בחירת הכול", Shortcut = "Ctrl+A", Icon = "selectall",
            Description = "בעת עריכת טקסט: כל הטקסט של התיבה; אחרת כל האובייקטים בעמוד.",
            Execute = (a, _) => { if (S(a).TextEdit is not null) TextEditor.SelectAll(S(a)); else SelectAll(S(a)); } });

        // ---------------------------------------------------------------- Insert
        Add(new() { Id = "PageInsertMenu", Label = "עמוד", Kind = ControlKind.Menu, Shortcut = "Ctrl+Shift+N", Icon = "page",
            Choices = _ => [new("after", "הוספת עמוד אחרי העמוד הנוכחי"), new("before", "הוספת עמוד לפני העמוד הנוכחי")],
            Execute = (a, arg) => InsertPage(S(a), arg != "before") });
        foreach (var (id, label) in new[] { ("PagePartsGallery", "חלקי עמוד"), ("CalendarsGallery", "לוחות שנה"),
                     ("DesignAccentsGallery", "גבולות והדגשות"), ("AdvertisementGallery", "פרסומות") })
            Planned(id, label, "גרסה עתידית (תבניות ואבני בניין)", ControlKind.Gallery);
        Add(new() { Id = "BusinessInfoGallery", Label = "פרטי עסק", Kind = ControlKind.Gallery, Icon = "business",
            Description = "פרטי העסק נשמרים בפרסום. בחירת פרט מוסיפה אותו במקום הסמן, או בתיבת טקסט חדשה כשלא עורכים טקסט.",
            Choices = a => InsertTools.BusinessChoices(S(a).Document),
            Execute = (a, arg) => InsertTools.InsertBusinessInfo(a, arg) });
        Add(new() { Id = "WordArtInsertGallery", Label = "WordArt", Kind = ControlKind.Gallery, Icon = "wordart",
            Description = "טקסט מעוצב: מילוי, קו מתאר וצל. כשטקסט נבחר הסגנון חל עליו; אחרת נוספת תיבת טקסט חדשה. עיוותים ותלת-ממד של WordArt ב-Publisher אינם זמינים.",
            Choices = _ => InsertTools.WordArtStyles.Select(w => new UiChoice(w.Id, w.Label)).ToList(),
            Execute = (a, arg) => InsertTools.WordArt(S(a), arg) });
        Add(new() { Id = "TextFromFileInsert", Label = "הוספת קובץ", Icon = "textfile",
            Description = "הוספת טקסט מקובץ טקסט (UTF-8, UTF-16 או Windows-1255) במקום הסמן, או בתיבת טקסט חדשה בשולי העמוד. קובצי Word עדיין לא נתמכים.",
            Execute = (a, _) => InsertTools.InsertTextFile(a) });
        Add(new() { Id = "SymbolInsertGallery", Label = "סמל", Kind = ControlKind.Gallery, Icon = "symbol",
            Description = "הוספת סמל במקום הסמן. \"סמלים נוספים\" מקבל קוד יוניקוד (למשל U+20AA) או את התו עצמו.",
            CanExecute = a => S(a).TextEdit is not null,
            Choices = _ => [.. InsertTools.Symbols.Select(x => new UiChoice(x.Text, x.Text.Trim().Length > 0 && !char.IsControl(x.Text[0]) && x.Text[0] is not ('\u200E' or '\u200F') ? $"{x.Text}  {x.Label}" : x.Label)), new UiChoice("more", "סמלים נוספים...")],
            Execute = (a, arg) =>
            {
                var text = arg;
                if (arg is null or "more")
                {
                    var fields = new[] { FormField.Text("code", "קוד יוניקוד או תו:", "") };
                    if (a.Host.ShowForm("סמל", fields) is not { } r) return;
                    text = InsertTools.ParseSymbol(r.Get("code"));
                    if (text is null) { a.Host.ShowMessage("סמל", "הקוד אינו תקין. לדוגמה: U+20AA לסימן השקל.", true); return; }
                }
                TextEditor.Paste(S(a), text!);
            } });
        Add(new() { Id = "DateAndTimeInsert", Label = "תאריך ושעה", Icon = "datetime", Shortcut = "Alt+Shift+D",
            Description = "הוספת התאריך או השעה הנוכחיים כטקסט, כולל תאריך עברי. התאריך אינו מתעדכן לבד (שדה תאריך מתעדכן עדיין לא קיים).",
            Execute = (a, _) =>
            {
                var formats = InsertTools.DateFormats(DateTime.Now);
                var fields = new[] { FormField.Choice("format", "תבנית:", formats[0].Arg, formats) };
                if (a.Host.ShowForm("תאריך ושעה", fields) is { } r && r.Get("format").Length > 0) InsertTools.InsertText(S(a), r.Get("format"));
            } });
        Add(new() { Id = "HyperlinkInsert", Label = "קישור", Icon = "hyperlink", Shortcut = "Ctrl+K", CanExecute = HasTextOrEditing,
            Description = "קישור לאתר, לכתובת דואר אלקטרוני או לסימניה בפרסום. הקישורים פעילים בקובץ PDF.",
            Execute = (a, _) => InsertTools.HyperlinkDialog(a) });
        Add(new() { Id = "BookmarkInsertPublisher", Label = "סימניה", Icon = "bookmark",
            Description = "סימניה על טקסט: יעד לקישורים (גם ב-PDF). אפשר גם לעבור לסימניה או למחוק אותה. ב-Publisher סימניה היא אובייקט בעמוד; כאן היא על הטקסט, כמו ב-Word.",
            Execute = (a, _) => InsertTools.BookmarkDialog(a) });
        Add(new() { Id = "HeaderInsertPublisher", Label = "כותרת עליונה", Icon = "header",
            Description = "עובר לעמוד המאסטר ועורך את תיבת הכותרת העליונה שבשוליים העליונים. היא מופיעה בכל העמודים שמשתמשים במאסטר.",
            Execute = (a, _) => PageTools.HeaderFooter(S(a), header: true) });
        Add(new() { Id = "FooterInsertPublisher", Label = "כותרת תחתונה", Icon = "footer",
            Description = "עובר לעמוד המאסטר ועורך את תיבת הכותרת התחתונה שבשוליים התחתונים. אפשר להוסיף בה מספר עמוד (הוספה ← מספרי עמודים).",
            Execute = (a, _) => PageTools.HeaderFooter(S(a), header: false) });

        // Page numbers: in the text box being edited, or in the master's footer or header (on every page).
        Add(new() { Id = "PageNumbersGalleryPublisher", Label = "מספרי עמודים", Kind = ControlKind.Menu, Icon = "pagenumber", Shortcut = "Alt+Shift+P",
            Description = "שדה מספר עמוד שמתעדכן לבד: בכותרת התחתונה או העליונה של עמוד המאסטר (בכל העמודים), או במקום הסמן בתיבת הטקסט שבעריכה.",
            Choices = a => S(a).TextEdit is not null
                ? [new("page", "מספר העמוד במקום הסמן"), new("count", "מספר העמודים בפרסום במקום הסמן"), new("footer", "בכותרת התחתונה"), new("header", "בכותרת העליונה")]
                : [new("footer", "בכותרת התחתונה"), new("header", "בכותרת העליונה")],
            Execute = (a, arg) =>
            {
                if (arg is "footer" or "header")
                {
                    PageTools.HeaderFooter(S(a), header: arg == "header");
                    if (!S(a).Document.Stories[S(a).TextEdit!.StoryId].PlainText.Contains(StoryText.PageNumberField))
                        EditorActions.InsertField(S(a), StoryText.PageNumberField);
                }
                else if (S(a).TextEdit is null) a.Host.ShowMessage("מספרי עמודים", "כדי להוסיף מספר עמוד במקום הסמן, יש ללחוץ קודם בתוך תיבת טקסט.");
                else EditorActions.InsertField(S(a), arg == "count" ? StoryText.PageCountField : StoryText.PageNumberField);
            } });

        // ---------------------------------------------------------------- Page Design
        Planned("TemplateChange", "שינוי תבנית", "גרסה עתידית (תבניות ואבני בניין)");
        Add(new() { Id = "PageMarginsGallery", Label = "שוליים", Kind = ControlKind.Gallery, Icon = "margins",
            Choices = _ => Catalogs.MarginPresets.Select(m => new UiChoice(m.Id, m.Label)).ToList(),
            Execute = (a, arg) =>
            {
                var m = Emu.FromInches(Catalogs.MarginPresets.First(x => x.Id == (arg ?? "Moderate")).Inches);
                SetMargins(S(a), new Margins(m, m, m, m));
            } });
        Add(new() { Id = "PageOrientationGallery", Label = "כיוון הדף", Kind = ControlKind.Gallery, Icon = "orientation",
            Choices = _ => [new("portrait", "לאורך"), new("landscape", "לרוחב")],
            IsChecked = a => S(a).Document.PageSetup.Landscape, Execute = (a, arg) => SetOrientation(S(a), arg == "landscape") });
        Add(new() { Id = "PageSizeGallery", Label = "גודל", Kind = ControlKind.Gallery, Icon = "pagesize",
            Choices = _ => Catalogs.PageSizes.Select(p => new UiChoice(p.Id, p.Label)).ToList(),
            Execute = (a, arg) =>
            {
                var p = Catalogs.PageSizes.First(x => x.Id == (arg ?? "A4"));
                SetPageSize(S(a), Emu.FromCentimeters(p.WidthCm), Emu.FromCentimeters(p.HeightCm));
            } });
        Add(new() { Id = "PageSetupDialog", Label = "הגדרת עמוד", Icon = "pagesize",
            Description = "גודל הדף (מהרשימה או מותאם), כיוון, שוליים לכל העמודים וצד הכריכה, כצעד ביטול אחד.",
            Execute = (a, _) =>
            {
                var fields = PageTools.PageSetupFields(S(a));
                if (a.Host.ShowForm("הגדרת עמוד", fields) is { } r) PageTools.ApplyPageSetup(S(a), fields, r);
            } });
        Add(new() { Id = "LayoutGuidesGallery", Label = "קווים מנחים", Kind = ControlKind.Gallery, Icon = "guides",
            Description = "רשת של עמודות ושורות בתוך השוליים, להצמדת אובייקטים. חלה על כל העמודים.",
            Choices = _ => [.. PageTools.GridPresets.Select(p => new UiChoice(p.Id, p.Label)), new UiChoice("dialog", "קווים מנחים של רשת ובסיס...")],
            Execute = (a, arg) =>
            {
                if (PageTools.GridPresets.FirstOrDefault(p => p.Id == arg) is { Id: not null } p)
                    PageTools.SetGuides(S(a), S(a).Document.Guides with { Columns = p.Columns, Rows = p.Rows });
                else PageTools.GridAndBaselineDialog(a);
            } });
        Add(new() { Id = "SnapToGuides", Label = "הצמדה לקווים מנחים", Kind = ControlKind.CheckBox, IsChecked = a => S(a).View.SnapToGuides,
            Execute = (a, _) => S(a).View.SnapToGuides = !S(a).View.SnapToGuides });
        Add(new() { Id = "SnapToObjects", Label = "הצמדה לאובייקטים", Kind = ControlKind.CheckBox, IsChecked = a => S(a).View.SnapToObjects,
            Execute = (a, _) => S(a).View.SnapToObjects = !S(a).View.SnapToObjects });
        Add(new() { Id = "PageDelete", Label = "מחיקת עמוד", Icon = "pagedelete", CanExecute = a => S(a).Document.Pages.Count > 1,
            Execute = (a, _) => DeletePage(S(a)) });
        Add(new() { Id = "MovePage", Label = "העברת עמוד", Icon = "pagemove", CanExecute = a => S(a).Document.Pages.Count > 1,
            Execute = (a, _) =>
            {
                var answer = a.Host.Prompt("העברת עמוד", $"להעביר את העמוד למיקום (1–{S(a).Document.Pages.Count}):", (S(a).ActivePageIndex + 1).ToString());
                if (Catalogs.TryParseNumber(answer, out var n)) MovePage(S(a), (int)n - 1);
            } });
        Add(new() { Id = "RenamePagePublisher", Label = "שינוי שם עמוד", Icon = "pagerename",
            Execute = (a, _) =>
            {
                var page = S(a).ActivePage;
                var name = a.Host.Prompt("שינוי שם עמוד", "שם העמוד:", page.Name ?? "");
                if (name is not null) S(a).Execute(new RenamePageCommand(page.Id, string.IsNullOrWhiteSpace(name) ? null : name.Trim()));
            } });
        Add(new() { Id = "SchemeColorsGallery", Label = "ערכות צבעים", Kind = ControlKind.Gallery, Icon = "scheme",
            Choices = _ => Catalogs.Schemes.Select(c => new UiChoice(c.Name, c.Name)).ToList(),
            IsChecked = _ => false,
            Execute = (a, arg) => S(a).Execute(new SetColorSchemeCommand(Catalogs.Schemes.First(c => c.Name == arg))) });
        Add(new() { Id = "SchemeFontsGallery", Label = "ערכות גופנים", Kind = ControlKind.Gallery, Icon = "schemefonts",
            Description = "גופן לכותרות וגופן לגוף הטקסט, בעברית ובלטינית. טקסט בגופני הערכה הקודמת מקבל את הגופנים החדשים; גופנים שנבחרו ידנית נשארים.",
            Choices = _ => PageTools.FontSchemes.Select(f => new UiChoice(f.Name, $"{f.Name} ({f.MajorComplexScript} / {f.MinorComplexScript})")).ToList(),
            Execute = (a, arg) => PageTools.ApplyFontScheme(S(a), PageTools.FontSchemes.FirstOrDefault(f => f.Name == arg) ?? PageTools.FontSchemes[0]) });
        Add(new() { Id = "FormatBackground", Label = "רקע", Kind = ControlKind.Gallery, Icon = "background",
            Choices = _ => Catalogs.Colors(includeNone: true),
            Execute = (a, arg) =>
            {
                var c = Catalogs.ParseColor(arg);
                S(a).Execute(new SetPageBackgroundCommand([S(a).ActivePage.Id], c is null ? Fill.None : Fill.Solid(c)));
            } });
        Add(new() { Id = "ApplyImageToBackgroundMenu", Label = "תמונה כרקע", Kind = ControlKind.Menu, Icon = "picture",
            Description = "תמונה מקובץ כרקע של העמוד הנוכחי (או של עמוד המאסטר בתצוגת מאסטר), מתוחה על כל הדף או בפריסת אריחים.",
            Choices = a => S(a).ActiveSurface.Background.Kind == FillKind.Picture
                ? [new("fill", "תמונה מתוחה על הדף..."), new("tile", "תמונה באריחים..."), new("remove", "הסרת תמונת הרקע")]
                : [new("fill", "תמונה מתוחה על הדף..."), new("tile", "תמונה באריחים...")],
            Execute = (a, arg) => PageTools.BackgroundPicture(a, arg) });
        Add(new() { Id = "MasterPageGallery", Label = "עמודי מאסטר", Kind = ControlKind.Gallery, Icon = "masterview",
            Description = "בחירת עמוד המאסטר של העמוד הנוכחי, עמוד ללא מאסטר, הוספת מאסטר ועריכת עמודי המאסטר.",
            Choices = a => PageTools.MasterChoices(S(a)),
            IsChecked = a => S(a).EditingMaster,
            Execute = (a, arg) => PageTools.MasterCommand(S(a), arg) });

        // ---------------------------------------------------------------- Mailings and Review
        foreach (var (id, label) in new[] { ("MailMergeStartMailMergeMenu", "מיזוג דואר"), ("MailMergeStartEmailMergeMenu", "מיזוג דואר אלקטרוני"),
                     ("MailMergeSelectRecipients", "בחירת נמענים"), ("MailMergeFieldInsertGallery", "הוספת שדה מיזוג"),
                     ("MailMergeResultsPreview", "תצוגה מקדימה של התוצאות"), ("MailMergeFinishAndMergeMenu", "סיום ומיזוג") })
            Planned(id, label, Later);
        Planned("Spelling", "בדיקת איות", Later, icon: "spelling");
        Planned("Thesaurus", "אוצר מילים", Later);
        Add(new() { Id = "SetLanguage", Label = "שפה", Icon = "spelling", CanExecute = HasTextOrEditing,
            Description = "השפה של הטקסט הנבחר. היא קובעת את כללי העיצוב של הכתב (HarfBuzz). בדיקת איות עדיין לא קיימת.",
            Execute = (a, _) =>
            {
                var current = EditorActions.SelectedRunFormatsOf(S(a)).Select(f => f.Language ?? "").Distinct().ToList();
                var fields = new[] { FormField.Choice("lang", "שפה", current.Count == 1 ? current[0] : "", TextTools.Languages.Select(l => new UiChoice(l.Tag, l.Label)).ToList()) };
                if (a.Host.ShowForm("שפה", fields) is { } r && r.Get("lang").Length > 0) TextTools.SetLanguage(S(a), r.Get("lang"));
            } });

        // ---------------------------------------------------------------- View
        Add(new() { Id = "ViewNormalView", Label = "רגילה", Kind = ControlKind.ToggleButton, Icon = "normalview", IsChecked = a => !S(a).EditingMaster,
            Execute = (a, _) => PageTools.SetMasterView(S(a), false) });
        Add(new() { Id = "ViewMasterView", Label = "עמוד מאסטר", Kind = ControlKind.ToggleButton, Icon = "masterview", Shortcut = "Ctrl+M",
            Description = "עריכת עמוד המאסטר של העמוד הנוכחי: מה שמונח עליו מופיע מאחורי התוכן של כל עמוד שמשתמש בו. אם אין מאסטר, נוצר מאסטר A.",
            IsChecked = a => S(a).EditingMaster, Execute = (a, _) => PageTools.SetMasterView(S(a), !S(a).EditingMaster) });
        Add(new() { Id = "ViewSinglePage", Label = "עמוד בודד", Kind = ControlKind.ToggleButton, Icon = "singlepage", IsChecked = a => !S(a).View.TwoPageSpread,
            Execute = (a, _) => S(a).View.TwoPageSpread = false });
        Add(new() { Id = "ViewTwoPages", Label = "שני עמודים", Kind = ControlKind.ToggleButton, Icon = "twopages", IsChecked = a => S(a).View.TwoPageSpread,
            Execute = (a, _) => S(a).View.TwoPageSpread = true });
        void ViewToggle(string id, string label, Func<ViewOptions, bool> get, Action<ViewOptions, bool> set) =>
            Add(new() { Id = id, Label = label, Kind = ControlKind.CheckBox, IsChecked = a => get(S(a).View), Execute = (a, _) => set(S(a).View, !get(S(a).View)) });
        ViewToggle("BoundariesShowHide", "גבולות", v => v.ShowBoundaries, (v, x) => v.ShowBoundaries = x);
        ViewToggle("GuidesShowHide", "קווים מנחים", v => v.ShowGuides, (v, x) => v.ShowGuides = x);
        ViewToggle("ViewRulerPowerPoint", "סרגלים", v => v.ShowRulers, (v, x) => v.ShowRulers = x);
        ViewToggle("PageNavigationShowHide", "ניווט בעמודים", v => v.ShowPageNavigation, (v, x) => v.ShowPageNavigation = x);
        ViewToggle("ScratchAreaShowHide", "אזור עבודה", v => v.ShowScratchArea, (v, x) => v.ShowScratchArea = x);
        Planned("FieldsShowHidePublisher", "שדות", Later, ControlKind.CheckBox);
        ViewToggle("BaselineGuidesShowHide", "קווי בסיס", v => v.ShowBaselineGuides, (v, x) => v.ShowBaselineGuides = x);
        Add(new() { Id = "ZoomCurrent100", Label = "100%", Icon = "zoom100", Execute = (a, _) => SetZoom(S(a), 1) });
        Add(new() { Id = "ZoomOnePage", Label = "עמוד שלם", Shortcut = "Ctrl+Shift+L", Icon = "zoompage",
            Execute = (a, _) => { S(a).View.ZoomMode = ZoomMode.WholePage; } });
        Add(new() { Id = "ZoomPageWidth", Label = "רוחב עמוד", Icon = "zoomwidth", Execute = (a, _) => { S(a).View.ZoomMode = ZoomMode.PageWidth; } });
        Add(new() { Id = "ZoomToSelectionPublisher", Label = "אובייקטים נבחרים", Icon = "zoomselection", CanExecute = HasSelection,
            Execute = (a, _) => ZoomToSelection(S(a)) });
        Add(new() { Id = "ZoomClassic", Label = "מרחק מתצוגה", Kind = ControlKind.ComboBox,
            Choices = _ => Catalogs.ZoomChoices.Select(z => new UiChoice(z.Arg, z.Label)).ToList(),
            CurrentValue = a => $"{Math.Round(S(a).View.Zoom * 100)}%",
            Execute = (a, arg) =>
            {
                if (arg == "page") S(a).View.ZoomMode = ZoomMode.WholePage;
                else if (arg == "width") S(a).View.ZoomMode = ZoomMode.PageWidth;
                else if (Catalogs.TryParseNumber(arg, out var v)) SetZoom(S(a), arg!.Contains('%') || v > 10 ? v / 100 : v);
            } });

        // ---------------------------------------------------------------- Contextual: text box, drawing, picture
        Add(new() { Id = "MtpTextBoxMargins", Label = "שולי תיבת טקסט", Kind = ControlKind.Gallery, Icon = "margins", CanExecute = Single<TextFrame>,
            Choices = _ => Catalogs.TextBoxMarginPresets.Select(m => new UiChoice(m.Id, m.Label)).ToList(),
            Execute = (a, arg) =>
            {
                var m = Emu.FromInches(Catalogs.TextBoxMarginPresets.First(x => x.Id == arg).Inches);
                S(a).Execute(new SetShapePropertyCommand<(Emu, Emu, Emu, Emu)>([S(a).Selection[0]], "שולי תיבת טקסט",
                    x => (((TextFrame)x).MarginLeft, ((TextFrame)x).MarginTop, ((TextFrame)x).MarginRight, ((TextFrame)x).MarginBottom),
                    (x, v) => { var t = (TextFrame)x; (t.MarginLeft, t.MarginTop, t.MarginRight, t.MarginBottom) = v; }, _ => (m, m, m, m)));
            } });
        Add(new() { Id = "MtpTextVerticalAlignment", Label = "יישור אנכי", Kind = ControlKind.Gallery, Icon = "valign", CanExecute = Single<TextFrame>,
            Choices = _ => [new("Top", "למעלה"), new("Middle", "באמצע"), new("Bottom", "למטה")],
            Execute = (a, arg) => S(a).Execute(new SetShapePropertyCommand<VerticalTextAlignment>([S(a).Selection[0]], "יישור אנכי",
                x => ((TextFrame)x).VerticalAlignment, (x, v) => ((TextFrame)x).VerticalAlignment = v, _ => Enum.Parse<VerticalTextAlignment>(arg ?? "Top"))) });
        Add(new() { Id = "TextBoxLinkCreate", Label = "יצירת קישור", Kind = ControlKind.ToggleButton, Icon = "link",
            Description = "הטקסט שלא נכנס בתיבה ממשיך בתיבה הבאה: לחצו אחר כך על תיבת טקסט ריקה, או על מקום ריק בעמוד ליצירת תיבה חדשה. Esc לביטול.",
            CanExecute = a => ObjectTools.CanLink(S(a)) || S(a).Tool == EditorTool.LinkText,
            IsChecked = a => S(a).Tool == EditorTool.LinkText, Execute = (a, _) => ObjectTools.StartLink(S(a)) });
        Add(new() { Id = "MtpTextBoxLinkBreak", Label = "ניתוק קישור", Icon = "linkbreak",
            Description = "מנתק את התיבה מהתיבה שאחריה: הטקסט נשאר בתיבות עד כאן (והשאר גולש), והתיבות שאחריה מתרוקנות.",
            CanExecute = a => ObjectTools.CanBreakLink(S(a)), Execute = (a, _) => ObjectTools.BreakLink(S(a)) });
        Add(new() { Id = "TextFitMenu", Label = "התאמת טקסט", Kind = ControlKind.Menu, Icon = "textfit",
            CanExecute = a => S(a).SelectedShapes.Any(x => x is TextFrame),
            Description = "התאמה מיטבית: הגופן גדל או קטן כך שהטקסט ימלא את התיבה. כיווץ בגלישה: הגופן קטן רק כשהטקסט חורג. הגדלת התיבה: גובה התיבה גדל עם הטקסט.",
            Choices = _ => [new("BestFit", "התאמה מיטבית"), new("ShrinkOnOverflow", "כיווץ טקסט בגלישה"), new("GrowBox", "הגדלת תיבת הטקסט כדי להתאים"), new("None", "ללא התאמה אוטומטית")],
            CurrentValue = a => EditorActions.CurrentAutoFit(S(a))?.ToString(),
            Execute = (a, arg) => EditorActions.SetAutoFit(S(a), Enum.TryParse<AutoFit>(arg, out var f) ? f : AutoFit.None) });
        Add(new() { Id = "ShapeFillColorPicker", Label = "מילוי צורה", Kind = ControlKind.Gallery, Icon = "fill", CanExecute = HasSelection,
            Choices = _ => Catalogs.Colors(includeNone: true),
            Execute = (a, arg) => SetFill(S(a), Catalogs.ParseColor(arg) is { } c ? Fill.Solid(c) : Fill.None) });
        Add(new() { Id = "OutlineColorPicker", Label = "קו מתאר", Kind = ControlKind.Gallery, Icon = "outline", CanExecute = HasSelection,
            Choices = _ => Catalogs.Colors(includeNone: true),
            Execute = (a, arg) =>
            {
                var c = Catalogs.ParseColor(arg);
                var width = S(a).SelectedShapes.Select(x => x.Line.Width).FirstOrDefault(w => w > Emu.Zero, Emu.FromPoints(1));
                SetLine(S(a), c is null ? LineStyle.None : new LineStyle(c, width));
            } });
        Add(new() { Id = "OutlineWeightGallery", Label = "עובי קו", Kind = ControlKind.Gallery, Icon = "lineweight", CanExecute = HasSelection,
            Choices = _ => new[] { 0.25, 0.5, 0.75, 1, 1.5, 2.25, 3, 4.5, 6 }.Select(v => new UiChoice(Catalogs.Format(v), $"{Catalogs.Format(v)} נק'")).ToList(),
            Execute = (a, arg) =>
            {
                if (!Catalogs.TryParseNumber(arg, out var pt)) return;
                var color = S(a).SelectedShapes.Select(x => x.Line.Color).FirstOrDefault(c => c is not null) ?? ColorRef.Black;
                SetLine(S(a), new LineStyle(color, Emu.FromPoints(pt)));
            } });
        Add(new() { Id = "ShapeChangeShapeGallery", Label = "שינוי צורה", Kind = ControlKind.Gallery, Icon = "changeshape",
            CanExecute = a => S(a).SelectedShapes.Count > 0 && S(a).SelectedShapes.All(x => x is AutoShape),
            Choices = _ => Catalogs.ShapePresets.Select(p => new UiChoice(p.Preset, p.Label, "shape-" + p.Preset)).ToList(),
            Execute = (a, arg) => S(a).Execute(new SetShapePropertyCommand<string>(S(a).Selection.ToList(), "שינוי צורה",
                x => ((AutoShape)x).Preset, (x, v) => ((AutoShape)x).Preset = v, _ => arg ?? "rect")) });
        Add(new() { Id = "ShapeEffectsGallery", Label = "אפקטים לצורה", Kind = ControlKind.Gallery, Icon = "effects", CanExecute = HasSelection,
            Description = "צל וזוהר סביב האובייקט כולו. השתקפות, שיפוע ותלת-ממד אינם זמינים.",
            Choices = _ => ObjectTools.EffectPresets.Select(x => new UiChoice(x.Id, x.Label)).ToList(),
            Execute = (a, arg) => ObjectTools.SetEffects(S(a), ObjectTools.EffectPresets.FirstOrDefault(x => x.Id == arg).Effects) });
        Add(new() { Id = "MtpObjectWidth", Label = "רוחב", Kind = ControlKind.ComboBox, CanExecute = a => S(a).SelectedShapes.Count == 1,
            CurrentValue = a => S(a).SelectedShapes is [var x] ? $"{x.Bounds.Width.ToCentimeters():0.##} ס\"מ" : null,
            Execute = (a, arg) => { if (Catalogs.TryParseNumber(arg, out var v) && v > 0) SetSize(S(a), width: Emu.FromCentimeters(v)); } });
        Add(new() { Id = "MtpObjectHeight", Label = "גובה", Kind = ControlKind.ComboBox, CanExecute = a => S(a).SelectedShapes.Count == 1,
            CurrentValue = a => S(a).SelectedShapes is [var x] ? $"{x.Bounds.Height.ToCentimeters():0.##} ס\"מ" : null,
            Execute = (a, arg) => { if (Catalogs.TryParseNumber(arg, out var v) && v > 0) SetSize(S(a), height: Emu.FromCentimeters(v)); } });
        Add(new() { Id = "PictureChange", Label = "שינוי תמונה", Icon = "picture", CanExecute = Single<PictureFrame>,
            Execute = (a, _) => a.ChangePicture() });
        Add(new() { Id = "PictureCrop", Label = "חיתוך", Kind = ControlKind.Menu, Icon = "crop", CanExecute = a => ObjectTools.CanCrop(S(a)),
            Description = "חיתוך בגרירת הידיות (וגרירת התמונה בתוך המסגרת), מילוי המסגרת, התאמת התמונה כולה, חיתוך באחוזים או ביטול החיתוך.",
            IsChecked = a => S(a).CroppingPicture is not null,
            Choices = _ => [new("crop", "חיתוך"), new("fill", "מילוי"), new("fit", "התאמה"), new("dialog", "חיתוך באחוזים..."), new("clear", "ביטול החיתוך")],
            Execute = (a, arg) =>
            {
                switch (arg)
                {
                    case "fill": ObjectTools.CropToFill(a); break;
                    case "fit": ObjectTools.CropToFit(a); break;
                    case "dialog": ObjectTools.CropDialog(a); break;
                    case "clear": ObjectTools.ClearCrop(S(a)); break;
                    default: ObjectTools.ToggleCropMode(S(a)); break;
                }
            } });
        Add(new() { Id = "PictureRecolorGallery", Label = "צביעה מחדש", Kind = ControlKind.Gallery, Icon = "recolor",
            CanExecute = a => S(a).SelectedShapes.OfType<PictureFrame>().Any(),
            Description = "גווני אפור, ספיה, דהוי, שחור-לבן, או גוון של צבע מערכת הצבעים. התמונה המקורית נשמרת כמו שהיא.",
            Choices = _ => ObjectTools.RecolorChoices.Select(x => new UiChoice(x.Id, x.Label)).ToList(),
            Execute = (a, arg) => ObjectTools.SetRecolor(S(a), arg) });
        Add(new() { Id = "PictureStylesGallery", Label = "סגנונות תמונה", Kind = ControlKind.Gallery, Icon = "picturestyles",
            CanExecute = a => S(a).SelectedShapes.OfType<PictureFrame>().Any(),
            Description = "מסגרת, פינות מעוגלות וצל לתמונה.",
            Choices = _ => ObjectTools.PictureStyles.Select(x => new UiChoice(x.Id, x.Label)).ToList(),
            Execute = (a, arg) => ObjectTools.SetPictureStyle(S(a), arg) });
        Add(new() { Id = "MtpEditText", Label = "עריכת טקסט", Shortcut = "F2", Icon = "edittext",
            Description = "הקלדה בתוך התיבה הנבחרת (אפשר גם ללחוץ בתוך התיבה).",
            CanExecute = a => S(a).TextEdit is null && S(a).SelectedShapes is [TextFrame] or [AutoShape { StoryId: not null }],
            Execute = (a, _) => a.BeginTextEdit() });
        return r;
    }

    static void SetSize(EditorSession s, Emu? width = null, Emu? height = null)
    {
        var x = s.SelectedShapes[0];
        var b = x.Bounds;
        s.Execute(new SetBoundsCommand(s.Document, new Dictionary<ObjectId, EmuRect> { [x.Id] = b with { Width = width ?? b.Width, Height = height ?? b.Height } }, "שינוי גודל"));
    }

    public static void SetZoom(EditorSession s, double zoom)
    {
        s.View.Zoom = Math.Clamp(zoom, ViewOptions.MinZoom, ViewOptions.MaxZoom);
        s.View.ZoomMode = ZoomMode.Custom;
    }

    public static void ZoomToSelection(EditorSession s)
    {
        var b = EmuRect.Union(s.SelectedShapes.Select(x => x.Bounds));
        if (b.Width.Value <= 0 || b.Height.Value <= 0) return;
        double per = ViewTransform.ScaleFor(1);
        double z = Math.Min((s.View.ViewportWidth - 48) / (b.Width.Value * per), (s.View.ViewportHeight - 48) / (b.Height.Value * per));
        SetZoom(s, z);
        s.View.CenterOn = (b.CenterX, b.CenterY);
    }
}
