namespace Microtay.Document;

public enum FillKind { None, Solid, Gradient, Picture, Pattern, Texture }

public sealed record Fill(FillKind Kind, ColorRef? Color = null, double Opacity = 1.0)
{
    public static Fill None { get; } = new(FillKind.None);
    public static Fill Solid(ColorRef c, double opacity = 1.0) => new(FillKind.Solid, c, opacity);
    /// <summary>A picture fill: stretched over the area, or tiled at the picture's own size.</summary>
    public static Fill Picture(string assetId, bool tile = false) => new(FillKind.Picture) { AssetId = assetId, Tile = tile };
    /// <summary>The picture of a picture fill (an asset id).</summary>
    public string? AssetId { get; init; }
    public bool Tile { get; init; }
}

public sealed record LineStyle(ColorRef? Color, Emu Width, string Dash = "solid")
{
    public static LineStyle None { get; } = new(null, Emu.Zero);
}

/// <summary>Base of every object on a page, master page or the scratch area.</summary>
public abstract class Shape
{
    protected Shape(ObjectId id, EmuRect bounds) { Id = id; Bounds = bounds; }
    public ObjectId Id { get; }
    public EmuRect Bounds { get; set; }
    /// <summary>Clockwise rotation in degrees about the centre of Bounds.</summary>
    public double Rotation { get; set; }
    public bool FlipHorizontal { get; set; }
    public bool FlipVertical { get; set; }
    public string? Name { get; set; }
    public string? AlternativeText { get; set; }
    public Fill Fill { get; set; } = Fill.None;
    public LineStyle Line { get; set; } = LineStyle.None;
    /// <summary>How text in text boxes behind this object flows around it.</summary>
    public TextWrap Wrap { get; set; }
    /// <summary>Space kept between the object and wrapped text, on every side.</summary>
    public Emu WrapDistance { get; set; } = Emu.FromInches(0.04);
}

/// <summary>
/// Text wrapping. Publisher also has Tight and Through (around the object's outline) and edited wrap points;
/// those are not implemented yet and are not offered.
/// </summary>
public enum TextWrap { None, Square, TopAndBottom }

public enum VerticalTextAlignment { Top, Middle, Bottom }
public enum AutoFit { None, ShrinkOnOverflow, BestFit, GrowBox }

/// <summary>A text box. Its text comes from a story; several frames can show consecutive parts of one story.</summary>
public sealed class TextFrame : Shape
{
    public TextFrame(ObjectId id, EmuRect bounds, ObjectId storyId) : base(id, bounds) => StoryId = storyId;
    public ObjectId StoryId { get; set; }
    public int Columns { get; set; } = 1;
    public Emu ColumnGap { get; set; } = Emu.FromInches(0.08);
    public Emu MarginLeft { get; set; } = Emu.FromInches(0.04);
    public Emu MarginTop { get; set; } = Emu.FromInches(0.04);
    public Emu MarginRight { get; set; } = Emu.FromInches(0.04);
    public Emu MarginBottom { get; set; } = Emu.FromInches(0.04);
    public VerticalTextAlignment VerticalAlignment { get; set; }
    public AutoFit AutoFit { get; set; }
}

/// <summary>Picture frame. AssetId refers to the original image bytes kept in the publication's asset store.</summary>
public sealed class PictureFrame : Shape
{
    public PictureFrame(ObjectId id, EmuRect bounds, string? assetId) : base(id, bounds) => AssetId = assetId;
    /// <summary>Null for an empty picture placeholder.</summary>
    public string? AssetId { get; set; }
    /// <summary>Crop as fractions of the image size removed from each edge (0..1).</summary>
    public (double Left, double Top, double Right, double Bottom) Crop { get; set; }
}

/// <summary>Preset geometry, using the shared Office/OOXML preset names (e.g. "rect", "ellipse", "rightArrow").</summary>
public sealed class AutoShape : Shape
{
    public AutoShape(ObjectId id, EmuRect bounds, string preset) : base(id, bounds) => Preset = preset;
    public string Preset { get; set; }
    public Dictionary<string, long> Adjustments { get; init; } = new();
    /// <summary>Optional text inside the shape.</summary>
    public ObjectId? StoryId { get; set; }
}

public sealed class GroupShape : Shape
{
    public GroupShape(ObjectId id, EmuRect bounds) : base(id, bounds) { }
    public List<Shape> Children { get; init; } = new();
}

public sealed class TableCell
{
    public TableCell(ObjectId storyId) => StoryId = storyId;
    public ObjectId StoryId { get; }
    public int RowSpan { get; set; } = 1;
    public int ColumnSpan { get; set; } = 1;
    /// <summary>True for a cell covered by a merged neighbour.</summary>
    public bool Covered { get; set; }
    public Fill Fill { get; set; } = Fill.None;
    public VerticalTextAlignment VerticalAlignment { get; set; } = VerticalTextAlignment.Top;
}

public sealed class TableShape : Shape
{
    public TableShape(ObjectId id, EmuRect bounds) : base(id, bounds) { }
    public List<Emu> ColumnWidths { get; init; } = new();
    public List<Emu> RowHeights { get; init; } = new();
    /// <summary>Row-major cells: Cells[row][column].</summary>
    public List<List<TableCell>> Cells { get; init; } = new();
    /// <summary>Right-to-left table: column 0 is drawn at the right.</summary>
    public bool RightToLeft { get; set; }
}
