namespace Microtay.Document;

/// <summary>A length in English Metric Units (914,400 per inch), the unit .pub and OOXML use internally (ADR-0005).</summary>
public readonly record struct Emu(long Value) : IComparable<Emu>
{
    public const long PerInch = 914_400;
    public const long PerPoint = 12_700;
    public const long PerCentimeter = 360_000;

    public static Emu FromInches(double v) => new((long)Math.Round(v * PerInch));
    public static Emu FromPoints(double v) => new((long)Math.Round(v * PerPoint));
    public static Emu FromCentimeters(double v) => new((long)Math.Round(v * PerCentimeter));
    public double ToPoints() => Value / (double)PerPoint;
    public double ToInches() => Value / (double)PerInch;
    public double ToCentimeters() => Value / (double)PerCentimeter;

    public static Emu Zero => default;
    public static Emu operator +(Emu a, Emu b) => new(a.Value + b.Value);
    public static Emu operator -(Emu a, Emu b) => new(a.Value - b.Value);
    public static Emu operator -(Emu a) => new(-a.Value);
    public static bool operator <(Emu a, Emu b) => a.Value < b.Value;
    public static bool operator >(Emu a, Emu b) => a.Value > b.Value;
    public static bool operator <=(Emu a, Emu b) => a.Value <= b.Value;
    public static bool operator >=(Emu a, Emu b) => a.Value >= b.Value;
    public int CompareTo(Emu other) => Value.CompareTo(other.Value);
    public override string ToString() => $"{ToPoints():0.###}pt";
}

/// <summary>Axis-aligned rectangle in page coordinates: origin at the page's top-left, y downward (ADR-0005).</summary>
public readonly record struct EmuRect(Emu X, Emu Y, Emu Width, Emu Height)
{
    public Emu Right => X + Width;
    public Emu Bottom => Y + Height;
    public EmuRect Offset(Emu dx, Emu dy) => this with { X = X + dx, Y = Y + dy };
    public Emu CenterX => new(X.Value + Width.Value / 2);
    public Emu CenterY => new(Y.Value + Height.Value / 2);
    public bool Contains(Emu x, Emu y) => x >= X && x <= Right && y >= Y && y <= Bottom;
    public bool IntersectsWith(EmuRect o) => o.X <= Right && o.Right >= X && o.Y <= Bottom && o.Bottom >= Y;
    /// <summary>Rectangle through two corner points in any order.</summary>
    public static EmuRect FromPoints(Emu x1, Emu y1, Emu x2, Emu y2) =>
        new(x1 < x2 ? x1 : x2, y1 < y2 ? y1 : y2, new(Math.Abs(x2.Value - x1.Value)), new(Math.Abs(y2.Value - y1.Value)));
    public static EmuRect Union(IEnumerable<EmuRect> rects)
    {
        long l = long.MaxValue, t = long.MaxValue, r = long.MinValue, b = long.MinValue;
        foreach (var x in rects) { l = Math.Min(l, x.X.Value); t = Math.Min(t, x.Y.Value); r = Math.Max(r, x.Right.Value); b = Math.Max(b, x.Bottom.Value); }
        return l == long.MaxValue ? default : new(new(l), new(t), new(r - l), new(b - t));
    }
    public bool Contains(EmuRect other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;
}
