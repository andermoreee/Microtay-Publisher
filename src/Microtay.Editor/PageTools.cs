using Microtay.Document;
using Microtay.Editor.Commands;
using Microtay.History;

namespace Microtay.Editor;

/// <summary>Page Design and View tab items: master pages, header and footer, page setup, guides, font schemes and the background picture.</summary>
public static class PageTools
{
    // ---------------------------------------------------------------- master pages

    /// <summary>The master of the active page, creating master "A" (used by every page that has none) when the publication has no master.</summary>
    public static MasterPage EnsureMaster(EditorSession s)
    {
        if (s.ActiveMaster is { } m) return m;
        if (s.Document.MasterPages.Count == 0)
        {
            var master = new MasterPage(s.Document.Ids.Next()) { Name = "A", Margins = s.ActivePage.Margins };
            s.Execute(new AddMasterPageCommand(master));
            return master;
        }
        // The page was set to ignore masters: give it the first master back.
        s.Execute(new SetPageMasterCommand([s.ActivePage.Id], null, ignore: false));
        return s.ActiveMaster!;
    }

    public static void SetMasterView(EditorSession s, bool on)
    {
        if (on) { using (s.History.BeginTransaction("עמוד מאסטר")) EnsureMaster(s); s.History.SealLast(); }
        s.EditingMaster = on;
        s.OnChanged();
    }

    static string NextMasterName(Publication doc)
    {
        for (char c = 'A'; c <= 'Z'; c++) if (doc.MasterPages.All(m => m.Name != c.ToString())) return c.ToString();
        return (doc.MasterPages.Count + 1).ToString();
    }

    public static IReadOnlyList<UiChoice> MasterChoices(EditorSession s)
    {
        var list = s.Document.MasterPages.Select(m => new UiChoice(m.Id.Value.ToString(), $"עמוד מאסטר {m.Name}")).ToList();
        list.Add(new("none", "ללא עמוד מאסטר"));
        list.Add(new("new", "עמוד מאסטר חדש..."));
        list.Add(new("edit", "עריכת עמודי מאסטר"));
        return list;
    }

    /// <summary>The master-page gallery: apply a master (or none) to the active page, add a master, or edit masters.</summary>
    public static bool MasterCommand(EditorSession s, string? arg)
    {
        switch (arg)
        {
            case null or "edit": SetMasterView(s, true); return true;
            case "none":
                s.Execute(new SetPageMasterCommand([s.ActivePage.Id], null, ignore: true));
                s.EditingMaster = false;
                return true;
            case "new":
            {
                var master = new MasterPage(s.Document.Ids.Next()) { Name = NextMasterName(s.Document), Margins = s.ActivePage.Margins };
                using (s.History.BeginTransaction("עמוד מאסטר חדש"))
                {
                    s.Execute(new AddMasterPageCommand(master));
                    s.Execute(new SetPageMasterCommand([s.ActivePage.Id], master.Id, ignore: false));
                }
                s.History.SealLast();
                s.EditingMaster = true;
                s.OnChanged();
                return true;
            }
            default:
                if (!long.TryParse(arg, out var v) || s.Document.MasterPages.FirstOrDefault(m => m.Id.Value == v) is not { } chosen) return false;
                // The first master is the default: pages that use it keep no explicit master id.
                var id = s.Document.MasterPages[0] == chosen ? (ObjectId?)null : chosen.Id;
                s.Execute(new SetPageMasterCommand([s.ActivePage.Id], id, ignore: false));
                return true;
        }
    }

    // ---------------------------------------------------------------- header and footer

    public const string HeaderName = "כותרת עליונה", FooterName = "כותרת תחתונה";

    /// <summary>
    /// Insert Header / Footer: goes to master view and edits the header (footer) text box of the master, creating it
    /// in the top (bottom) margin, full width between the side margins, centred. As in Publisher, it then appears on
    /// every page that uses the master.
    /// </summary>
    public static TextFrame HeaderFooter(EditorSession s, bool header)
    {
        TextEditor.End(s);
        TextFrame frame;
        using (s.History.BeginTransaction(header ? "כותרת עליונה" : "כותרת תחתונה"))
        {
            var master = EnsureMaster(s);
            s.EditingMaster = true;
            var name = header ? HeaderName : FooterName;
            if (master.Shapes.OfType<TextFrame>().FirstOrDefault(f => f.Name == name) is { } existing) frame = existing;
            else
            {
                var setup = s.Document.PageSetup; var m = master.Margins;
                // The box fills the margin band less a little room at the paper edge: at most 1 cm, at least 0.6 cm.
                var band = header ? m.Top : m.Bottom;
                var h = new Emu(Math.Clamp(band.Value - Emu.FromCentimeters(0.3).Value, Emu.FromCentimeters(0.6).Value, Emu.FromCentimeters(1).Value));
                long inset = Math.Max(0, (band.Value - h.Value) / 2);
                long y = header ? inset : setup.Height.Value - inset - h.Value;
                var left = Math.Min(m.Inside.Value, m.Outside.Value);
                frame = EditorActions.InsertTextBox(s, new EmuRect(new(left), new(y), new(setup.Width.Value - 2 * left), h));
                s.Execute(new SetShapePropertyCommand<string?>([frame.Id], name, x => x.Name, (x, v) => x.Name = v, _ => name));
                var para = s.Document.Stories[frame.StoryId].Paragraphs[0];
                s.Execute(new SetParagraphFormatsCommand(new Dictionary<Paragraph, ParagraphFormat> { [para] = para.Format with { Alignment = ParagraphAlignment.Center } }, name));
            }
        }
        s.History.SealLast();
        TextEditor.Begin(s, frame);
        return frame;
    }

    // ---------------------------------------------------------------- page setup

    public static IReadOnlyList<FormField> PageSetupFields(EditorSession s)
    {
        var setup = s.Document.PageSetup;
        var m = s.ActivePage.Margins;
        static string Cm(Emu e) => FormField.Fmt(e.ToCentimeters());
        var preset = Catalogs.PageSizes.FirstOrDefault(p => Same(p, setup.Width, setup.Height) || Same(p, setup.Height, setup.Width)).Id ?? "custom";
        return
        [
            FormField.Choice("size", "גודל הדף", preset, [.. Catalogs.PageSizes.Select(p => new UiChoice(p.Id, p.Label)), new UiChoice("custom", "מותאם אישית")]),
            new FormField("width", "רוחב (ס\"מ)", FieldKind.Number, Cm(setup.Width)) { Min = 1, Max = 600 },
            new FormField("height", "גובה (ס\"מ)", FieldKind.Number, Cm(setup.Height)) { Min = 1, Max = 600 },
            FormField.Choice("orientation", "כיוון", setup.Landscape ? "landscape" : "portrait", [new("portrait", "לאורך"), new("landscape", "לרוחב")]),
            new FormField("top", "שוליים עליונים (ס\"מ)", FieldKind.Number, Cm(m.Top)) { Min = 0, Max = 100 },
            new FormField("bottom", "שוליים תחתונים (ס\"מ)", FieldKind.Number, Cm(m.Bottom)) { Min = 0, Max = 100 },
            new FormField("inside", "שוליים פנימיים (ס\"מ)", FieldKind.Number, Cm(m.Inside)) { Min = 0, Max = 100 },
            new FormField("outside", "שוליים חיצוניים (ס\"מ)", FieldKind.Number, Cm(m.Outside)) { Min = 0, Max = 100 },
            FormField.Choice("binding", "כריכה", s.Document.Binding == Binding.RightToLeft ? "rtl" : "ltr", [new("rtl", "מימין (עברית)"), new("ltr", "משמאל")]),
            FormField.Note("השוליים חלים על כל העמודים."),
        ];

        static bool Same((string Id, string Label, double WidthCm, double HeightCm) p, Emu w, Emu h) =>
            Math.Abs(p.WidthCm - w.ToCentimeters()) < 0.05 && Math.Abs(p.HeightCm - h.ToCentimeters()) < 0.05;
    }

    /// <summary>Applies the changed fields of the Page Setup dialog as one undo step.</summary>
    public static bool ApplyPageSetup(EditorSession s, IReadOnlyList<FormField> fields, FormResult r)
    {
        var changed = r.Changed(fields);
        if (changed.Count == 0) return false;
        var setup = s.Document.PageSetup;
        double w = setup.Width.ToCentimeters(), h = setup.Height.ToCentimeters();
        if (changed.Contains("width") && r.Number("width") is { } nw) w = nw;
        if (changed.Contains("height") && r.Number("height") is { } nh) h = nh;
        if (changed.Contains("size") && Catalogs.PageSizes.FirstOrDefault(p => p.Id == r.Get("size")) is { Id: not null } preset)
        {
            bool landscape = w > h;
            (w, h) = landscape ? (preset.HeightCm, preset.WidthCm) : (preset.WidthCm, preset.HeightCm);
        }
        if (r.Get("orientation") is var o && (o == "landscape") != (w > h) && changed.Contains("orientation")) (w, h) = (h, w);
        var m = s.ActivePage.Margins;
        Emu M(string key, Emu old) => changed.Contains(key) && r.Number(key) is { } v ? Emu.FromCentimeters(v) : old;
        var margins = new Margins(M("top", m.Top), M("bottom", m.Bottom), M("inside", m.Inside), M("outside", m.Outside));
        using (s.History.BeginTransaction("הגדרת עמוד"))
        {
            var ns = new PageSetup(Emu.FromCentimeters(w), Emu.FromCentimeters(h));
            if (ns != setup) s.Execute(new SetPageSetupCommand(ns));
            if (margins != m || s.Document.Pages.Any(p => p.Margins != margins)) EditorActions.SetMargins(s, margins);
            if (changed.Contains("binding"))
            {
                var b = r.Get("binding") == "ltr" ? Binding.LeftToRight : Binding.RightToLeft;
                s.Execute(new SetDocumentValueCommand<Binding>("כריכה", d => d.Binding, (d, v) => d.Binding = v, b));
            }
        }
        s.History.SealLast();
        return true;
    }

    // ---------------------------------------------------------------- guides

    public static readonly (string Id, string Label, int Columns, int Rows)[] GridPresets =
    [
        ("none", "ללא רשת", 1, 1), ("c2", "2 עמודות", 2, 1), ("c3", "3 עמודות", 3, 1), ("c4", "4 עמודות", 4, 1),
        ("r2", "2 שורות", 1, 2), ("g2", "רשת 2×2", 2, 2), ("g3", "רשת 3×3", 3, 3), ("g4", "רשת 4×4", 4, 4),
    ];

    public static void SetGuides(EditorSession s, GuideSettings g)
    {
        if (g == s.Document.Guides) return;
        s.Execute(new SetDocumentValueCommand<GuideSettings>("קווים מנחים", d => d.Guides, (d, v) => d.Guides = v, g));
        s.History.SealLast();
    }

    public static bool GridAndBaselineDialog(EditorApp a)
    {
        var s = a.Session;
        var g = s.Document.Guides;
        static string Cm(Emu e) => FormField.Fmt(e.ToCentimeters());
        var fields = new List<FormField>
        {
            FormField.Number("columns", "עמודות", g.Columns, 1, 63),
            new FormField("colGap", "רווח בין עמודות (ס\"מ)", FieldKind.Number, Cm(g.ColumnGap)) { Min = 0, Max = 50 },
            FormField.Number("rows", "שורות", g.Rows, 1, 63),
            new FormField("rowGap", "רווח בין שורות (ס\"מ)", FieldKind.Number, Cm(g.RowGap)) { Min = 0, Max = 50 },
            FormField.Number("baseline", "מרווח קווי בסיס (נק')", g.BaselineSpacing.ToPoints(), 1, 500),
            FormField.Number("offset", "היסט קו הבסיס הראשון (נק')", g.BaselineOffset.ToPoints(), 0, 500),
            FormField.Note("הקווים המנחים חלים על כל העמודים. פסקה שמוגדרת \"יישור לקווי הבסיס\" (בתיבת הדו-שיח פסקה) מניחה כל שורה על קו בסיס."),
        };
        if (a.Host.ShowForm("קווים מנחים של רשת ובסיס", fields) is not { } r || r.Changed(fields).Count == 0) return false;
        int I(string k, int old) => r.Number(k) is { } v ? (int)Math.Clamp(Math.Round(v), 1, 63) : old;
        Emu C(string k, Emu old) => r.Number(k) is { } v && v >= 0 ? Emu.FromCentimeters(v) : old;
        Emu P(string k, Emu old, double min) => r.Number(k) is { } v && v >= min ? Emu.FromPoints(v) : old;
        SetGuides(s, g with
        {
            Columns = I("columns", g.Columns), Rows = I("rows", g.Rows), ColumnGap = C("colGap", g.ColumnGap), RowGap = C("rowGap", g.RowGap),
            BaselineSpacing = P("baseline", g.BaselineSpacing, 1), BaselineOffset = P("offset", g.BaselineOffset, 0),
        });
        return true;
    }

    /// <summary>Positions of the inner grid lines: for n cells with gaps, the two edges of each gap.</summary>
    public static IEnumerable<Emu> GridLines(Emu start, Emu length, int count, Emu gap)
    {
        if (count <= 1) yield break;
        double cell = (length.Value - gap.Value * (count - 1.0)) / count;
        for (int i = 1; i < count; i++)
        {
            long end = start.Value + (long)Math.Round(cell * i + gap.Value * (i - 1.0));
            yield return new Emu(end);
            if (gap.Value > 0) yield return new Emu(end + gap.Value);
        }
    }

    // ---------------------------------------------------------------- font schemes

    /// <summary>Microtay's own font schemes, built from fonts that come with Hebrew Windows. (Publisher's scheme list is not copied.)</summary>
    public static readonly FontScheme[] FontSchemes =
    [
        FontScheme.Default,
        new("קלאסי", "FrankRuehl", "Times New Roman", "David", "Times New Roman"),
        new("מודרני", "Aharoni", "Arial", "Gisha", "Segoe UI"),
        new("עיתון", "Narkisim", "Tahoma", "FrankRuehl", "Times New Roman"),
        new("פשוט", "Miriam", "Arial", "Miriam", "Arial"),
        new("רשמי", "Levenim MT", "Calibri", "David", "Calibri"),
    ];

    static readonly string[] HeadingStyles = ["כותרת ראשית", "כותרת 1", "כותרת 2", "כותרת 3"];
    public static bool IsHeading(string? style) => style is not null && HeadingStyles.Contains(style);

    /// <summary>
    /// Applies a font scheme: text in the old scheme's fonts takes the new scheme's fonts, heading fonts for
    /// paragraphs in heading styles and body fonts for the rest. Fonts the user chose outside the scheme are kept.
    /// The styles are changed the same way.
    /// </summary>
    public static bool ApplyFontScheme(EditorSession s, FontScheme scheme)
    {
        var old = s.Document.FontScheme;
        if (old == scheme) return false;
        CharacterFormat Map(CharacterFormat f, bool heading)
        {
            string cs = f.ComplexScriptFont == old.MajorComplexScript || f.ComplexScriptFont == old.MinorComplexScript
                ? (heading ? scheme.MajorComplexScript : scheme.MinorComplexScript) : f.ComplexScriptFont;
            string lt = f.LatinFont == old.MajorLatin || f.LatinFont == old.MinorLatin ? (heading ? scheme.MajorLatin : scheme.MinorLatin) : f.LatinFont;
            return f with { ComplexScriptFont = cs, LatinFont = lt };
        }
        using (s.History.BeginTransaction("ערכת גופנים"))
        {
            foreach (var id in s.Document.Stories.Keys.ToList())
                s.Execute(new StoryEditCommand(id, "ערכת גופנים", st =>
                {
                    foreach (var p in st.Paragraphs)
                        foreach (var run in p.Runs) run.Format = Map(run.Format, IsHeading(p.Format.StyleName));
                }));
            foreach (var style in s.Document.Styles.ToList())
                s.Execute(new SetStyleCommand(new TextStyle { Name = style.Name, Paragraph = style.Paragraph, Character = Map(style.Character, IsHeading(style.Name)) }, "ערכת גופנים"));
            s.Execute(new SetDocumentValueCommand<FontScheme>("ערכת גופנים", d => d.FontScheme, (d, v) => d.FontScheme = v, scheme));
        }
        s.History.SealLast();
        return true;
    }

    // ---------------------------------------------------------------- background picture

    /// <summary>Picture as background of the active page (or of the master in master view): stretched or tiled; "remove" clears it.</summary>
    public static bool BackgroundPicture(EditorApp a, string? arg)
    {
        var s = a.Session;
        var surface = s.ActiveSurface;
        if (arg == "remove")
        {
            if (surface.Background.Kind != FillKind.Picture) return false;
            s.Execute(new SetPageBackgroundCommand([surface.Id], Fill.None));
            return true;
        }
        var path = a.Host.PickFileToOpen("תמונה כרקע", EditorApp.PictureFilter);
        if (path is null) return false;
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            a.Host.ShowMessage("תמונה כרקע", "לא ניתן לקרוא את הקובץ: " + e.Message, isError: true);
            return false;
        }
        if (a.Host.ProbeImage(bytes) is null) { a.Host.ShowMessage("תמונה כרקע", "תבנית התמונה אינה נתמכת.", isError: true); return false; }
        var assetId = "img-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..16].ToLowerInvariant();
        using (s.History.BeginTransaction("תמונה כרקע"))
        {
            if (!s.Document.Assets.ContainsKey(assetId)) s.Execute(new AddAssetCommand(assetId, bytes));
            s.Execute(new SetPageBackgroundCommand([surface.Id], Fill.Picture(assetId, tile: arg == "tile")));
        }
        s.History.SealLast();
        return true;
    }
}
