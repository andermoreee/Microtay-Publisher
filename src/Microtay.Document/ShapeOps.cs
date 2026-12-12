namespace Microtay.Document;

/// <summary>Geometry and copy operations shared by commands, the editor and importers.</summary>
public static class ShapeOps
{
    /// <summary>The rotation of a shape's text: its own rotation, plus 90° for vertical text.</summary>
    public static double TextRotation(Shape s) => s.Rotation + (s is TextFrame { VerticalText: true } ? 90 : 0);

    /// <summary>
    /// The box text is laid out in, before <see cref="TextRotation"/>: the bounds, or for vertical text the bounds
    /// turned a quarter about their centre (width and height swapped).
    /// </summary>
    public static EmuRect TextBounds(Shape s)
    {
        var b = s.Bounds;
        if (s is not TextFrame { VerticalText: true }) return b;
        return new EmuRect(new(b.CenterX.Value - b.Height.Value / 2), new(b.CenterY.Value - b.Width.Value / 2), b.Height, b.Width);
    }

    /// <summary>Axis-aligned box around a shape as drawn (its bounds turned by its rotation about the centre).</summary>
    public static EmuRect RotatedBounds(Shape s)
    {
        var b = s.Bounds;
        if (s.Rotation % 180 == 0) return b;
        double a = s.Rotation * Math.PI / 180, c = Math.Abs(Math.Cos(a)), sn = Math.Abs(Math.Sin(a));
        double w = b.Width.Value * c + b.Height.Value * sn, h = b.Width.Value * sn + b.Height.Value * c;
        return new EmuRect(new((long)(b.CenterX.Value - w / 2)), new((long)(b.CenterY.Value - h / 2)), new((long)w), new((long)h));
    }

    /// <summary>
    /// Sets a shape's bounds. Group children are stored in page coordinates, so they are moved and scaled
    /// with the group.
    /// </summary>
    public static void SetBounds(Shape shape, EmuRect target)
    {
        if (shape is GroupShape g)
        {
            var from = g.Bounds;
            double sx = from.Width.Value == 0 ? 1 : target.Width.Value / (double)from.Width.Value;
            double sy = from.Height.Value == 0 ? 1 : target.Height.Value / (double)from.Height.Value;
            foreach (var c in g.Children)
            {
                var b = c.Bounds;
                SetBounds(c, new EmuRect(
                    new(target.X.Value + (long)Math.Round((b.X.Value - from.X.Value) * sx)),
                    new(target.Y.Value + (long)Math.Round((b.Y.Value - from.Y.Value) * sy)),
                    new((long)Math.Round(b.Width.Value * sx)), new((long)Math.Round(b.Height.Value * sy))));
            }
        }
        shape.Bounds = target;
    }

    /// <summary>The shape and, for groups, every shape inside it.</summary>
    public static IEnumerable<Shape> SelfAndDescendants(Shape s)
    {
        yield return s;
        if (s is GroupShape g)
            foreach (var c in g.Children)
                foreach (var d in SelfAndDescendants(c)) yield return d;
    }

    /// <summary>
    /// Deep copy with new ids. Text frames and shapes with text get a copy of their story, so the copy can be
    /// edited independently (Publisher's behaviour for copy/paste of one frame of a chain: the copy is unlinked).
    /// The new stories are returned and must be added to the publication together with the shape.
    /// </summary>
    public static Shape Clone(Shape s, Publication doc, List<Story> newStories) => Clone(s, doc, doc, newStories);

    /// <summary>Deep copy from one publication into another (clipboard). New ids come from <paramref name="doc"/>.</summary>
    public static Shape Clone(Shape s, Publication source, Publication doc, List<Story> newStories)
    {
        Shape copy = s switch
        {
            TextFrame t => new TextFrame(doc.Ids.Next(), t.Bounds, CloneStory(source, doc, t.StoryId, newStories))
            {
                Columns = t.Columns, ColumnGap = t.ColumnGap, MarginLeft = t.MarginLeft, MarginTop = t.MarginTop,
                MarginRight = t.MarginRight, MarginBottom = t.MarginBottom, VerticalAlignment = t.VerticalAlignment, AutoFit = t.AutoFit,
                VerticalText = t.VerticalText,
            },
            PictureFrame p => new PictureFrame(doc.Ids.Next(), p.Bounds, p.AssetId) { Crop = p.Crop, Recolor = p.Recolor, CornerRadius = p.CornerRadius },
            AutoShape a => CloneAuto(a),
            GroupShape g => CloneGroup(g),
            TableShape tb => CloneTable(tb),
            _ => throw new NotSupportedException(s.GetType().Name),
        };
        copy.Rotation = s.Rotation; copy.FlipHorizontal = s.FlipHorizontal; copy.FlipVertical = s.FlipVertical;
        copy.Name = s.Name; copy.AlternativeText = s.AlternativeText; copy.Fill = s.Fill; copy.Line = s.Line; copy.Wrap = s.Wrap; copy.WrapDistance = s.WrapDistance; copy.Effects = s.Effects;
        if (copy is TextFrame tf) newStories.Single(x => x.Id == tf.StoryId).FrameChain.Add(tf.Id);
        return copy;

        AutoShape CloneAuto(AutoShape a)
        {
            var c = new AutoShape(doc.Ids.Next(), a.Bounds, a.Preset)
            { StoryId = a.StoryId is { } sid ? CloneStory(source, doc, sid, newStories) : null };
            foreach (var kv in a.Adjustments) c.Adjustments[kv.Key] = kv.Value;
            c.CustomPath = a.CustomPath?.Select(cmd => cmd with { Points = (double[])cmd.Points.Clone() }).ToList();
            return c;
        }
        GroupShape CloneGroup(GroupShape g)
        {
            var c = new GroupShape(doc.Ids.Next(), g.Bounds);
            foreach (var ch in g.Children) c.Children.Add(Clone(ch, source, doc, newStories));
            return c;
        }
        TableShape CloneTable(TableShape t)
        {
            var c = new TableShape(doc.Ids.Next(), t.Bounds) { RightToLeft = t.RightToLeft };
            c.ColumnWidths.AddRange(t.ColumnWidths); c.RowHeights.AddRange(t.RowHeights);
            foreach (var row in t.Cells)
                c.Cells.Add(row.Select(cell => new TableCell(CloneStory(source, doc, cell.StoryId, newStories))
                { RowSpan = cell.RowSpan, ColumnSpan = cell.ColumnSpan, Covered = cell.Covered, Fill = cell.Fill, VerticalAlignment = cell.VerticalAlignment }).ToList());
            return c;
        }
    }

    static ObjectId CloneStory(Publication source, Publication doc, ObjectId storyId, List<Story> newStories)
    {
        var s = new Story(doc.Ids.Next());
        if (source.Stories.TryGetValue(storyId, out var src))
            foreach (var p in src.Paragraphs) s.Paragraphs.Add(CloneParagraph(p));
        newStories.Add(s);
        return s.Id;
    }

    public static Paragraph CloneParagraph(Paragraph p)
    {
        var c = new Paragraph(p.Format);
        foreach (var r in p.Runs) c.Runs.Add(new TextRun(r.Text, r.Format));
        return c;
    }

    /// <summary>Stories referenced by a shape and its descendants.</summary>
    public static IEnumerable<ObjectId> StoryIds(Shape s) => SelfAndDescendants(s).SelectMany(x => x switch
    {
        TextFrame t => [t.StoryId],
        AutoShape { StoryId: { } id } => [id],
        TableShape tb => tb.Cells.SelectMany(r => r).Select(c => c.StoryId),
        _ => Array.Empty<ObjectId>(),
    });
}
