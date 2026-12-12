using Microtay.Document;

namespace Microtay.Editor.Commands;

public enum ItemSize { Large, Middle, Small }

public sealed record RibbonItem(string CommandId, ItemSize Size = ItemSize.Middle);
public sealed record RibbonGroup(string Id, string Label, IReadOnlyList<RibbonItem> Items);

/// <summary>A ribbon tab. Contextual tabs (non-null Visible) appear only when the selection needs them.</summary>
public sealed record RibbonTabDef(string Id, string Label, string KeyTip, IReadOnlyList<RibbonGroup> Groups,
    string? ContextGroup = null, Func<EditorSession, bool>? Visible = null);

/// <summary>
/// The ribbon, tab by tab, in Publisher's order and grouping (docs/publisher_ribbon_controls_full.md).
/// Ids are Publisher's tab and group ids. The UI builds its controls from this list and the command registry.
/// </summary>
public static class RibbonLayout
{
    static RibbonItem L(string id) => new(id, ItemSize.Large);
    static RibbonItem M(string id) => new(id, ItemSize.Middle);
    static RibbonItem Sm(string id) => new(id, ItemSize.Small);
    static RibbonGroup G(string id, string label, params RibbonItem[] items) => new(id, label, items);

    static readonly RibbonGroup Arrange = G("GroupArrange", "סידור",
        L("TextWrappingGallery"), M("ObjectBringForwardMenu"), M("ObjectSendBackwardMenu"), M("ObjectAlignMenu"),
        Sm("ObjectsGroup"), Sm("ObjectsUngroup"), M("ObjectRotateGallery"));
    static readonly RibbonGroup Size = G("GroupSize", "גודל", M("MtpObjectHeight"), M("MtpObjectWidth"));

    public static IReadOnlyList<RibbonTabDef> Tabs { get; } =
    [
        new("TabHome", "בית", "ב",
        [
            G("GroupClipboard", "לוח", L("PasteMenu"), Sm("Cut"), Sm("Copy"), Sm("FormatPainter")),
            G("GroupFont", "גופן", M("Font"), M("FontSize"), Sm("FontSizeIncrease"), Sm("FontSizeDecrease"), Sm("ClearFormatting"),
                Sm("Bold"), Sm("Italic"), Sm("Underline"), Sm("Subscript"), Sm("Superscript"), Sm("ChangeCaseGalleryPublisher"),
                Sm("CharacterSpacingGallery"), Sm("FontColorPicker"), Sm("FontDialog")),
            G("GroupParagraph", "פסקה", Sm("BulletsGallery"), Sm("NumberingGallery"), Sm("OutdentClassic"), Sm("IndentClassic"),
                Sm("TextDirectionRightToLeft"), Sm("TextDirectionLeftToRight"), Sm("TableColumnsGallery"), Sm("ParagraphMarks"),
                Sm("AlignRight"), Sm("AlignCenter"), Sm("AlignLeft"), Sm("AlignJustify"), Sm("DistributeAllLinesParagraph"),
                Sm("LineSpacingGalleryPowerPoint"), Sm("ParagraphSpacing"), Sm("ParagraphDialog")),
            G("GroupStyles", "סגנונות", L("ParagraphStylesGallery"), Sm("MtpNewStyle"), Sm("MtpUpdateStyle")),
            G("GroupObjects", "אובייקטים", L("TextBoxInsert"), L("InsertPictureDialog"), L("TableInsertGallery"), L("ShapesInsertGallery")),
            Arrange,
            G("GroupEditing", "עריכה", M("MtpFind"), M("ReplaceDialog"), M("SelectMenu")),
        ]),
        new("TabInsert", "הוספה", "ו",
        [
            G("GroupInsertPages", "עמודים", L("PageInsertMenu")),
            G("GroupInsertTables", "טבלאות", L("TableInsertGallery")),
            G("GroupInsertIllustrations", "איורים", L("PictureInsertFromFile"), L("ClipArtInsertDialog"), L("ShapesInsertGallery"), L("EmptyPictureInsert")),
            G("GroupBuildingBlocks", "אבני בניין", L("PagePartsGallery"), L("CalendarsGallery"), L("DesignAccentsGallery"), L("AdvertisementGallery")),
            G("GroupInsertText", "טקסט", L("TextBoxInsert"), M("BusinessInfoGallery"), M("WordArtInsertGallery"), M("TextFromFileInsert"),
                M("SymbolInsertGallery"), M("DateAndTimeInsert")),
            G("GroupInsertLinks", "קישורים", L("HyperlinkInsert"), L("BookmarkInsertPublisher")),
            G("GroupHeaderFooter", "כותרת עליונה ותחתונה", M("HeaderInsertPublisher"), M("FooterInsertPublisher"), M("PageNumbersGalleryPublisher")),
        ]),
        new("TabPageDesign", "עיצוב עמוד", "ע",
        [
            G("GroupTemplate", "תבנית", L("TemplateChange")),
            G("GroupPageSetup", "הגדרת עמוד", L("PageMarginsGallery"), L("PageOrientationGallery"), L("PageSizeGallery"), Sm("PageSetupDialog")),
            G("GroupPageLayout", "פריסה", L("LayoutGuidesGallery"), Sm("SnapToGuides"), Sm("SnapToObjects")),
            G("GroupPages", "עמודים", M("PageDelete"), M("MovePage"), M("RenamePagePublisher")),
            G("GroupSchemes", "ערכות", L("SchemeColorsGallery"), L("SchemeFontsGallery")),
            G("GroupPageBackground", "רקע עמוד", L("ApplyImageToBackgroundMenu"), L("FormatBackground"), L("MasterPageGallery")),
        ]),
        new("TabMailings", "דברי דואר", "ד",
        [
            G("GroupMailMergeStartPublisher", "התחלה", L("MailMergeStartMailMergeMenu"), L("MailMergeStartEmailMergeMenu"), M("MailMergeSelectRecipients")),
            G("GroupMailMergeWriteInsertFields", "כתיבה והוספת שדות", L("MailMergeFieldInsertGallery")),
            G("GroupMailMergePreviewResults", "תצוגה מקדימה", L("MailMergeResultsPreview")),
            G("GroupMailMergeFinish", "סיום", L("MailMergeFinishAndMergeMenu")),
        ]),
        new("TabReview", "סקירה", "ס",
        [
            G("GroupProofing", "הגהה", L("Spelling"), M("Thesaurus")),
            G("GroupLanguage", "שפה", L("SetLanguage")),
        ]),
        new("TabView", "תצוגה", "ת",
        [
            G("GroupViewsPublisher", "תצוגות", L("ViewNormalView"), L("ViewMasterView")),
            G("GroupPublicationViews", "פריסה", L("ViewSinglePage"), L("ViewTwoPages")),
            G("GroupViewShowHide", "הצגה", Sm("BoundariesShowHide"), Sm("GuidesShowHide"), Sm("FieldsShowHidePublisher"), Sm("ViewRulerPowerPoint"),
                Sm("PageNavigationShowHide"), Sm("ScratchAreaShowHide"), Sm("BaselineGuidesShowHide")),
            G("GroupZoom", "מרחק מתצוגה", L("ZoomCurrent100"), L("ZoomOnePage"), M("ZoomClassic"), M("ZoomPageWidth"), M("ZoomToSelectionPublisher")),
        ]),
        new("TabTextBoxToolsFormat", "עיצוב", "ט",
        [
            G("GroupTextBoxText", "טקסט", L("TextFitMenu"), M("TextDirectionRightToLeft"), M("TextDirectionLeftToRight"), M("MtpVerticalText"), M("MtpEditText")),
            G("GroupTextBoxStyles", "סגנונות תיבת טקסט", M("ShapeFillColorPicker"), M("OutlineColorPicker"), M("OutlineWeightGallery")),
            G("GroupTextBoxAlignment", "יישור", M("MtpTextVerticalAlignment"), M("MtpTextBoxMargins"), M("TableColumnsGallery")),
            G("GroupTextBoxLinking", "קישור", L("TextBoxLinkCreate"), M("MtpTextBoxLinkBreak")),
            Arrange, Size,
        ], "כלי תיבת טקסט", s => s.SelectedShapes.Count > 0 && s.SelectedShapes.All(x => x is TextFrame)),
        new("TabDrawingToolsFormat", "עיצוב", "ר",
        [
            G("GroupInsertShapes", "הוספת צורות", L("ShapesInsertGallery"), M("ShapeChangeShapeGallery")),
            G("GroupShapeStyles", "סגנונות צורה", M("ShapeFillColorPicker"), M("OutlineColorPicker"), M("OutlineWeightGallery"), M("ShapeEffectsGallery")),
            Arrange, Size,
        ], "כלי ציור", s => s.SelectedShapes.Count > 0 && s.SelectedShapes.All(x => x is AutoShape or GroupShape)),
        new("TabPictureToolsFormat", "עיצוב", "צ",
        [
            G("GroupPictureAdjust", "התאמה", L("PictureChange"), M("PictureRecolorGallery")),
            G("GroupPictureStyles", "סגנונות תמונה", L("PictureStylesGallery"), M("OutlineColorPicker"), M("OutlineWeightGallery")),
            Arrange,
            G("GroupPictureCrop", "חיתוך", L("PictureCrop")),
            Size,
        ], "כלי תמונה", s => s.SelectedShapes.Count > 0 && s.SelectedShapes.All(x => x is PictureFrame)),
        new("TabTableToolsDesign", "עיצוב", "ע",
        [
            G("GroupTableFormatsPublisher", "עיצוב תאים", L("TableFillColorPicker"), M("OutlineColorPicker"), M("OutlineWeightGallery")),
            Arrange, Size,
        ], "כלי טבלה", s => s.SelectedShapes is [TableShape]),
        new("TabTableToolsLayout", "פריסה", "פ",
        [
            G("GroupTable", "טבלה", L("TableDelete")),
            G("GroupTableRowsAndColumns", "שורות ועמודות", L("TableRowsInsertAboveWord"), L("TableRowsInsertBelowWord"),
                L("TableColumnsInsertLeft"), L("TableColumnsInsertRight"), M("TableRowsDelete"), M("TableColumnsDelete")),
            G("GroupTableMerge", "מיזוג", L("MergeCells"), L("SplitCells")),
            G("GroupTableAlignment", "יישור",
                Sm("TableCellAlignTopRight"), Sm("TableCellAlignTopCenter"), Sm("TableCellAlignTopLeft"),
                Sm("TableCellAlignMiddleRight"), Sm("TableCellAlignMiddleCenter"), Sm("TableCellAlignMiddleLeft"),
                Sm("TableCellAlignBottomRight"), Sm("TableCellAlignBottomCenter"), Sm("TableCellAlignBottomLeft")),
        ], "כלי טבלה", s => s.SelectedShapes is [TableShape]),
    ];

    /// <summary>Commands on the File tab (backstage) and the quick access toolbar.</summary>
    public static IReadOnlyList<string> Backstage { get; } =
        ["FileNewDefault", "MtpNewFromSize", "FileOpenUsingBackstage", "FileSave", "FileSaveAs", "MtpExportPdf", "MtpExportImage", "FilePrint", "MtpImportReport"];
    public static IReadOnlyList<string> QuickAccess { get; } = ["FileSave", "Undo", "Redo"];
}
