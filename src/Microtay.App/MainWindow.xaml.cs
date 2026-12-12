using System.Windows;
using Microtay.Document;

namespace Microtay.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Proves the shell is wired to the document model: a new publication's real defaults.
        var doc = new Publication();
        doc.AddPage();
        ModelInfo.Text =
            $"פרסום חדש: {doc.Pages.Count} עמוד, {doc.PageSetup.Width.ToCentimeters():0.#}×{doc.PageSetup.Height.ToCentimeters():0.#} ס\"מ, " +
            $"כיוון ברירת מחדל: {(doc.DefaultDirection == TextDirection.RightToLeft ? "מימין לשמאל" : "משמאל לימין")}, " +
            $"כריכה: {(doc.Binding == Binding.RightToLeft ? "מימין" : "משמאל")}.";
    }

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
