using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microtay.Document;
using Microtay.Editor;
using Microtay.Rendering;

namespace Microtay.App;

/// <summary>
/// File → Print: the Windows print dialog (printer, page range, copies), then each page rendered by the same
/// renderer as the screen and PDF, at <see cref="PrintLayout.Dpi"/>, placed at actual size (or reduced to fit) on the paper.
/// Pages are printed as pictures: crisp at 300 DPI, but not vector text (see docs).
/// </summary>
static class Printing
{
    public static bool Print(EditorApp app, Window owner)
    {
        var doc = app.Session.Document;
        var dialog = new PrintDialog
        {
            UserPageRangeEnabled = true,
            MinPage = 1,
            MaxPage = (uint)doc.Pages.Count,
            PageRange = new PageRange(1, doc.Pages.Count),
        };
        // The paper's orientation follows the publication's.
        dialog.PrintTicket.PageOrientation = doc.PageSetup.Width > doc.PageSetup.Height ? PageOrientation.Landscape : PageOrientation.Portrait;
        if (dialog.ShowDialog() != true) return false;

        (int, int)? range = dialog.PageRangeSelection == PageRangeSelection.UserPages ? (dialog.PageRange.PageFrom, dialog.PageRange.PageTo) : null;
        var pages = PrintLayout.Pages(range, doc.Pages.Count);
        var area = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
        using var paginator = new Paginator(doc, pages, area);
        dialog.PrintDocument(paginator, app.Session.DisplayName);
        if (paginator.Reduced > 0)
            app.Host.ShowMessage("הדפסה", $"{paginator.Reduced} עמודים גדולים מהשטח שניתן להדפיס עליו, ולכן הוקטנו כדי להיכנס בנייר.");
        return true;
    }

    sealed class Paginator(Publication doc, IReadOnlyList<int> pages, Size area) : DocumentPaginator, IDisposable
    {
        public void Dispose() => renderer.Dispose();
        readonly PageRenderer renderer = new(doc);
        public int Reduced { get; private set; }

        public override bool IsPageCountValid => true;
        public override int PageCount => pages.Count;
        public override Size PageSize { get => area; set { } }
        public override IDocumentPaginatorSource? Source => null;

        public override DocumentPage GetPage(int pageNumber)
        {
            var page = doc.Pages[pages[pageNumber]];
            // Page size in WPF units (1/96 inch).
            double w = doc.PageSetup.Width.ToInches() * 96, h = doc.PageSetup.Height.ToInches() * 96;
            var fit = PrintLayout.Fit(w, h, area.Width, area.Height);
            if (fit.Reduced) Reduced++;
            int px = (int)Math.Round(doc.PageSetup.Width.ToInches() * PrintLayout.Dpi);
            using var bmp = renderer.RenderPage(page, px);
            var image = IconSource.ToBitmapSource(bmp);
            image.Freeze();
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawImage(image, new Rect(fit.X, fit.Y, fit.Width, fit.Height));
            return new DocumentPage(visual, area, new Rect(area), new Rect(fit.X, fit.Y, fit.Width, fit.Height));
        }
    }
}
