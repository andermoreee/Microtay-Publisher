using Microtay.Document;

namespace Microtay.Tests;

public class DocumentModelTests
{
    [Fact]
    public void EmuConversionsAreExact()
    {
        Assert.Equal(914_400, Emu.FromInches(1).Value);
        Assert.Equal(12_700, Emu.FromPoints(1).Value);
        Assert.Equal(360_000, Emu.FromCentimeters(1).Value);
        Assert.Equal(72, Emu.FromInches(1).ToPoints(), 9);
        Assert.Equal(21.0, PageSetup.A4Portrait.Width.ToCentimeters(), 9);
    }

    [Fact]
    public void SchemeColorsResolveWithTint()
    {
        var scheme = Publication.DefaultScheme;
        Assert.Equal(new RgbColor(0, 0, 0), scheme.Resolve(new SchemeColor(SchemeSlot.Text)));
        Assert.Equal(new RgbColor(128, 128, 128), scheme.Resolve(new SchemeColor(SchemeSlot.Text, 0.5)));
        Assert.Equal(new RgbColor(128, 128, 128), scheme.Resolve(new SchemeColor(SchemeSlot.Background, -0.5)));
    }

    [Fact]
    public void FindShapeSearchesPagesMastersScratchAndGroups()
    {
        var doc = new Publication();
        var page = doc.AddPage();
        var group = new GroupShape(doc.Ids.Next(), default);
        var inner = new AutoShape(doc.Ids.Next(), default, "rect");
        group.Children.Add(inner);
        page.Shapes.Add(group);
        var parked = new AutoShape(doc.Ids.Next(), default, "ellipse");
        doc.ScratchArea.Add(parked);

        Assert.Same(inner, doc.FindShape(inner.Id)!.Value.Shape);
        Assert.Same(group.Children, doc.FindShape(inner.Id)!.Value.Owner);
        Assert.Same(doc.ScratchArea, doc.FindShape(parked.Id)!.Value.Owner);
        Assert.Null(doc.FindShape(new ObjectId(9999)));
    }

    [Fact]
    public void NewPublicationDefaultsAreHebrewFirst()
    {
        var doc = new Publication();
        Assert.Equal(TextDirection.RightToLeft, doc.DefaultDirection);
        Assert.Equal(Binding.RightToLeft, doc.Binding);
        Assert.Equal(PageSetup.A4Portrait, doc.PageSetup);
    }
}
