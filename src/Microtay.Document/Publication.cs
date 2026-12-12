namespace Microtay.Document;

/// <summary>One page size and orientation per publication, as in Publisher.</summary>
public sealed record PageSetup(Emu Width, Emu Height)
{
    public static PageSetup A4Portrait { get; } = new(Emu.FromCentimeters(21), Emu.FromCentimeters(29.7));
    public static PageSetup LetterPortrait { get; } = new(Emu.FromInches(8.5), Emu.FromInches(11));
    public bool Landscape => Width > Height;
}

public sealed record Margins(Emu Top, Emu Bottom, Emu Inside, Emu Outside)
{
    public static Margins Default { get; } = new(Emu.FromInches(0.5), Emu.FromInches(0.5), Emu.FromInches(0.5), Emu.FromInches(0.5));
}

public class PageBase
{
    public PageBase(ObjectId id) => Id = id;
    public ObjectId Id { get; }
    public string? Name { get; set; }
    /// <summary>Objects in z-order: index 0 is at the back.</summary>
    public List<Shape> Shapes { get; init; } = new();
    public Fill Background { get; set; } = Fill.None;
    public Margins Margins { get; set; } = Margins.Default;
}

public sealed class MasterPage : PageBase
{
    public MasterPage(ObjectId id) : base(id) { }
    public bool TwoPage { get; set; }
}

public sealed class Page : PageBase
{
    public Page(ObjectId id) : base(id) { }
    public ObjectId? MasterId { get; set; }
    public bool IgnoreMaster { get; set; }
}

/// <summary>Spread binding. Hebrew books bind on the right: the first page of a spread is the right-hand page.</summary>
public enum Binding { LeftToRight, RightToLeft }

/// <summary>
/// Data from an imported file that Microtay can't edit yet. It is carried along unchanged so that nothing is
/// silently lost (ADR-0004): for example the original .pub bytes and unparsed blocks.
/// </summary>
public sealed record ForeignData(string SourceFormat, string Key, byte[] Bytes);

public sealed class Publication
{
    public IdAllocator Ids { get; init; } = new();
    public PageSetup PageSetup { get; set; } = PageSetup.A4Portrait;
    public Binding Binding { get; set; } = Binding.RightToLeft;
    public TextDirection DefaultDirection { get; set; } = TextDirection.RightToLeft;
    public List<Page> Pages { get; init; } = new();
    public List<MasterPage> MasterPages { get; init; } = new();
    /// <summary>Objects parked off the page; shared by all pages, never printed.</summary>
    public List<Shape> ScratchArea { get; init; } = new();
    public Dictionary<ObjectId, Story> Stories { get; init; } = new();
    /// <summary>Asset id → original image or font bytes.</summary>
    public Dictionary<string, byte[]> Assets { get; init; } = new();
    public ColorScheme ColorScheme { get; set; } = DefaultScheme;
    /// <summary>Text styles defined in this publication, in gallery order.</summary>
    public List<TextStyle> Styles { get; init; } = new();
    public TextStyle? FindStyle(string name) => Styles.FirstOrDefault(s => s.Name == name);
    public Dictionary<string, string> Metadata { get; init; } = new();
    /// <summary>Business information (Insert → Business Information). Stored in the publication; Publisher also keeps sets per user in the registry, which Microtay does not.</summary>
    public BusinessInfo BusinessInfo { get; set; } = new();
    /// <summary>Layout guides (column and row grid) and baseline guides; they apply to every page.</summary>
    public GuideSettings Guides { get; set; } = new();
    /// <summary>The font scheme last applied (Page Design → Fonts).</summary>
    public FontScheme FontScheme { get; set; } = FontScheme.Default;

    /// <summary>The master page a page uses: its own, else the first master; none when the page ignores masters.</summary>
    public MasterPage? MasterFor(Page page) =>
        page.IgnoreMaster ? null : page.MasterId is { } id ? MasterPages.FirstOrDefault(m => m.Id == id) : MasterPages.FirstOrDefault();
    public List<ForeignData> Foreign { get; init; } = new();

    public Story NewStory()
    {
        var s = new Story(Ids.Next());
        Stories.Add(s.Id, s);
        return s;
    }

    public Page AddPage(int? index = null)
    {
        var p = new Page(Ids.Next());
        Pages.Insert(index ?? Pages.Count, p);
        return p;
    }

    /// <summary>Finds a shape anywhere: pages, masters, scratch area, inside groups.</summary>
    public (Shape Shape, IList<Shape> Owner)? FindShape(ObjectId id)
    {
        IEnumerable<List<Shape>> Lists() =>
            Pages.Select(p => p.Shapes).Concat(MasterPages.Select(m => m.Shapes)).Append(ScratchArea);
        foreach (var list in Lists())
            if (Find(list, id) is { } hit) return hit;
        return null;

        static (Shape, IList<Shape>)? Find(List<Shape> list, ObjectId id)
        {
            foreach (var s in list)
            {
                if (s.Id == id) return (s, list);
                if (s is GroupShape g && Find(g.Children, id) is { } inner) return inner;
            }
            return null;
        }
    }

    public static ColorScheme DefaultScheme { get; } = new("Microtay", new Dictionary<SchemeSlot, RgbColor>
    {
        [SchemeSlot.Background] = new(255, 255, 255),
        [SchemeSlot.Text] = new(0, 0, 0),
        [SchemeSlot.Accent1] = new(0x1F, 0x4E, 0x79),
        [SchemeSlot.Accent2] = new(0xC5, 0x5A, 0x11),
        [SchemeSlot.Accent3] = new(0x38, 0x76, 0x1D),
        [SchemeSlot.Accent4] = new(0x7F, 0x60, 0x00),
        [SchemeSlot.Accent5] = new(0x5B, 0x9B, 0xD5),
        [SchemeSlot.Hyperlink] = new(0x05, 0x63, 0xC1),
        [SchemeSlot.FollowedHyperlink] = new(0x95, 0x4F, 0x72),
    });
}

/// <summary>The business information set: the fields of Publisher's Business Information dialog.</summary>
public sealed record BusinessInfo
{
    public string IndividualName { get; init; } = "";
    public string JobTitle { get; init; } = "";
    public string OrganizationName { get; init; } = "";
    public string Address { get; init; } = "";
    public string Phone { get; init; } = "";
    public string Fax { get; init; } = "";
    public string Email { get; init; } = "";
    public string Website { get; init; } = "";
    public string Tagline { get; init; } = "";
}

/// <summary>
/// Grid guides (columns and rows inside the margins) and baseline guides. Paragraphs set to align to the baseline
/// guides put each line's baseline on the next guide.
/// </summary>
public sealed record GuideSettings
{
    public int Columns { get; init; } = 1;
    public int Rows { get; init; } = 1;
    public Emu ColumnGap { get; init; } = Emu.FromInches(0.2);
    public Emu RowGap { get; init; } = Emu.FromInches(0.2);
    public Emu BaselineSpacing { get; init; } = Emu.FromPoints(12);
    /// <summary>Distance of the first baseline guide below the top margin.</summary>
    public Emu BaselineOffset { get; init; } = Emu.Zero;
}

/// <summary>A font scheme: heading (major) and body (minor) fonts, each for Hebrew and for Latin text.</summary>
public sealed record FontScheme(string Name, string MajorComplexScript, string MajorLatin, string MinorComplexScript, string MinorLatin)
{
    /// <summary>Matches the default text format (David and Arial).</summary>
    public static FontScheme Default { get; } = new("ברירת מחדל", "David", "Arial", "David", "Arial");
}
