# Ribbon commands: implemented and planned

Generated from `StandardCommands` and `RibbonLayout` by `CommandListDoc` (tests). Do not edit by hand.
A command marked *planned* is shown disabled in the ribbon, with a tooltip saying it is not implemented yet.

**105 of 158 commands implemented.**

## File tab (backstage) and quick access

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `FileNewDefault` | חדש | implemented | Ctrl+N |
| `MtpNewFromSize` | פרסום ריק | implemented |  |
| `FileOpenUsingBackstage` | פתיחה | implemented | Ctrl+O |
| `FileSave` | שמירה | implemented | Ctrl+S |
| `FileSaveAs` | שמירה בשם | implemented | F12 |
| `MtpExportPdf` | ייצוא ל-PDF (טיוטה) | implemented |  |
| `FilePrint` | הדפסה | planned (שלב 6 (שילוב ב-Windows)) |  |
| `MtpImportReport` | דוח תאימות | implemented |  |
| `Undo` | ביטול | implemented | Ctrl+Z |
| `Redo` | ביצוע חוזר | implemented | Ctrl+Y |

## בית

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `PasteMenu` | הדבקה | implemented | Ctrl+V |
| `Cut` | גזירה | implemented | Ctrl+X |
| `Copy` | העתקה | implemented | Ctrl+C |
| `FormatPainter` | מברשת עיצוב | planned (שלב 4 (מנוע המסמך)) |  |
| `Font` | גופן | implemented |  |
| `FontSize` | גודל גופן | implemented |  |
| `FontSizeIncrease` | הגדלת גופן | implemented | Ctrl+Shift+> |
| `FontSizeDecrease` | הקטנת גופן | implemented | Ctrl+Shift+< |
| `ClearFormatting` | ניקוי כל העיצוב | implemented |  |
| `Bold` | מודגש | implemented | Ctrl+B |
| `Italic` | נטוי | implemented | Ctrl+I |
| `Underline` | קו תחתון | implemented | Ctrl+U |
| `Subscript` | כתב תחתי | implemented | Ctrl+= |
| `Superscript` | כתב עילי | implemented | Ctrl+Shift+= |
| `ChangeCaseGalleryPublisher` | שינוי רישיות | planned (שלב 4 (מנוע המסמך)) |  |
| `CharacterSpacingGallery` | מרווח תווים | planned (שלב 4 (מנוע המסמך)) |  |
| `FontColorPicker` | צבע גופן | implemented |  |
| `FontDialog` | גופן (תיבת דו-שיח) | planned (שלב 4 (מנוע המסמך)) |  |
| `BulletsGallery` | תבליטים | planned (שלב 4 (מנוע המסמך)) |  |
| `NumberingGallery` | מספור | planned (שלב 4 (מנוע המסמך)) |  |
| `OutdentClassic` | הקטנת כניסה | implemented |  |
| `IndentClassic` | הגדלת כניסה | implemented |  |
| `TextDirectionRightToLeft` | טקסט מימין לשמאל | implemented |  |
| `TextDirectionLeftToRight` | טקסט משמאל לימין | implemented |  |
| `TableColumnsGallery` | עמודות | implemented |  |
| `ParagraphMarks` | סימני עיצוב | planned (שלב 4 (מנוע המסמך)) |  |
| `AlignRight` | יישור לימין | implemented | Ctrl+R |
| `AlignCenter` | מרכוז | implemented | Ctrl+E |
| `AlignLeft` | יישור לשמאל | implemented | Ctrl+L |
| `AlignJustify` | יישור לשני הצדדים | implemented | Ctrl+J |
| `DistributeAllLinesParagraph` | פיזור | implemented | Ctrl+Shift+J |
| `LineSpacingGalleryPowerPoint` | מרווח שורות | implemented |  |
| `ParagraphSpacing` | מרווח פסקאות | planned (שלב 4 (מנוע המסמך)) |  |
| `ParagraphDialog` | פסקה (תיבת דו-שיח) | planned (שלב 4 (מנוע המסמך)) |  |
| `ParagraphStylesGallery` | סגנונות | implemented |  |
| `MtpNewStyle` | סגנון חדש | implemented |  |
| `MtpUpdateStyle` | עדכון סגנון לפי הבחירה | implemented |  |
| `TextBoxInsert` | תיבת טקסט | implemented |  |
| `InsertPictureDialog` | תמונות | implemented |  |
| `TableInsertGallery` | טבלה | implemented |  |
| `ShapesInsertGallery` | צורות | implemented |  |
| `TextWrappingGallery` | גלישת טקסט | planned (שלב 4 (מנוע המסמך)) |  |
| `ObjectBringForwardMenu` | הבאה קדימה | implemented |  |
| `ObjectSendBackwardMenu` | שליחה אחורה | implemented |  |
| `ObjectAlignMenu` | יישור | implemented |  |
| `ObjectsGroup` | קיבוץ | implemented | Ctrl+Shift+G |
| `ObjectsUngroup` | פירוק קבוצה | implemented | Ctrl+Shift+H |
| `ObjectRotateGallery` | סיבוב | implemented |  |
| `MtpFind` | חיפוש | planned (שלב 4 (מנוע המסמך)) |  |
| `ReplaceDialog` | החלפה | planned (שלב 4 (מנוע המסמך)) |  |
| `SelectMenu` | בחירת הכול | implemented | Ctrl+A |

## הוספה

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `PageInsertMenu` | עמוד | implemented | Ctrl+Shift+N |
| `TableInsertGallery` | טבלה | implemented |  |
| `PictureInsertFromFile` | תמונות | implemented |  |
| `ClipArtInsertDialog` | תמונות מקוונות | planned (גרסה עתידית; לא יכלול תוכן של Microsoft) |  |
| `ShapesInsertGallery` | צורות | implemented |  |
| `EmptyPictureInsert` | מציין מיקום לתמונה | implemented |  |
| `PagePartsGallery` | חלקי עמוד | planned (שלב 6 (תבניות ואבני בניין)) |  |
| `CalendarsGallery` | לוחות שנה | planned (שלב 6 (תבניות ואבני בניין)) |  |
| `DesignAccentsGallery` | גבולות והדגשות | planned (שלב 6 (תבניות ואבני בניין)) |  |
| `AdvertisementGallery` | פרסומות | planned (שלב 6 (תבניות ואבני בניין)) |  |
| `TextBoxInsert` | תיבת טקסט | implemented |  |
| `BusinessInfoGallery` | פרטי עסק | planned (שלב 4 (מנוע המסמך)) |  |
| `WordArtInsertGallery` | WordArt | planned (שלב 4 (מנוע המסמך)) |  |
| `TextFromFileInsert` | הוספת קובץ | planned (שלב 4 (מנוע המסמך)) |  |
| `SymbolInsertGallery` | סמל | planned (שלב 4 (מנוע המסמך)) |  |
| `DateAndTimeInsert` | תאריך ושעה | planned (שלב 4 (מנוע המסמך)) |  |
| `HyperlinkInsert` | קישור | planned (שלב 4 (מנוע המסמך)) |  |
| `BookmarkInsertPublisher` | סימניה | planned (שלב 4 (מנוע המסמך)) |  |
| `HeaderInsertPublisher` | כותרת עליונה | planned (שלב 4 (מנוע המסמך)) |  |
| `FooterInsertPublisher` | כותרת תחתונה | planned (שלב 4 (מנוע המסמך)) |  |
| `PageNumbersGalleryPublisher` | מספרי עמודים | planned (שלב 4 (מנוע המסמך)) |  |

## עיצוב עמוד

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `TemplateChange` | שינוי תבנית | planned (שלב 6 (תבניות ואבני בניין)) |  |
| `PageMarginsGallery` | שוליים | implemented |  |
| `PageOrientationGallery` | כיוון הדף | implemented |  |
| `PageSizeGallery` | גודל | implemented |  |
| `PageSetupDialog` | הגדרת עמוד | planned (שלב 4 (מנוע המסמך)) |  |
| `LayoutGuidesGallery` | קווים מנחים | planned (שלב 4 (מנוע המסמך)) |  |
| `SnapToGuides` | הצמדה לקווים מנחים | implemented |  |
| `SnapToObjects` | הצמדה לאובייקטים | implemented |  |
| `PageDelete` | מחיקת עמוד | implemented |  |
| `MovePage` | העברת עמוד | implemented |  |
| `RenamePagePublisher` | שינוי שם עמוד | implemented |  |
| `SchemeColorsGallery` | ערכות צבעים | implemented |  |
| `SchemeFontsGallery` | ערכות גופנים | planned (שלב 4 (מנוע המסמך)) |  |
| `ApplyImageToBackgroundMenu` | תמונה כרקע | planned (שלב 4 (מנוע המסמך)) |  |
| `FormatBackground` | רקע | implemented |  |
| `MasterPageGallery` | עמודי מאסטר | planned (שלב 5 (תאימות Publisher)) |  |

## דברי דואר

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `MailMergeStartMailMergeMenu` | מיזוג דואר | planned (שלב 6 (שילוב ב-Windows)) |  |
| `MailMergeStartEmailMergeMenu` | מיזוג דואר אלקטרוני | planned (שלב 6 (שילוב ב-Windows)) |  |
| `MailMergeSelectRecipients` | בחירת נמענים | planned (שלב 6 (שילוב ב-Windows)) |  |
| `MailMergeFieldInsertGallery` | הוספת שדה מיזוג | planned (שלב 6 (שילוב ב-Windows)) |  |
| `MailMergeResultsPreview` | תצוגה מקדימה של התוצאות | planned (שלב 6 (שילוב ב-Windows)) |  |
| `MailMergeFinishAndMergeMenu` | סיום ומיזוג | planned (שלב 6 (שילוב ב-Windows)) |  |

## סקירה

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `Spelling` | בדיקת איות | planned (שלב 6 (שילוב ב-Windows)) |  |
| `Thesaurus` | אוצר מילים | planned (שלב 6 (שילוב ב-Windows)) |  |
| `SetLanguage` | שפה | planned (שלב 4 (מנוע המסמך)) |  |

## תצוגה

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `ViewNormalView` | רגילה | implemented |  |
| `ViewMasterView` | עמוד מאסטר | planned (שלב 5 (תאימות Publisher)) |  |
| `ViewSinglePage` | עמוד בודד | implemented |  |
| `ViewTwoPages` | שני עמודים | implemented |  |
| `BoundariesShowHide` | גבולות | implemented |  |
| `GuidesShowHide` | קווים מנחים | implemented |  |
| `FieldsShowHidePublisher` | שדות | planned (שלב 6 (שילוב ב-Windows)) |  |
| `ViewRulerPowerPoint` | סרגלים | implemented |  |
| `PageNavigationShowHide` | ניווט בעמודים | implemented |  |
| `ScratchAreaShowHide` | אזור עבודה | implemented |  |
| `BaselineGuidesShowHide` | קווי בסיס | planned (שלב 4 (מנוע המסמך)) |  |
| `ZoomCurrent100` | 100% | implemented |  |
| `ZoomOnePage` | עמוד שלם | implemented | Ctrl+Shift+L |
| `ZoomClassic` | מרחק מתצוגה | implemented |  |
| `ZoomPageWidth` | רוחב עמוד | implemented |  |
| `ZoomToSelectionPublisher` | אובייקטים נבחרים | implemented |  |

## כלי תיבת טקסט / עיצוב

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `TextFitMenu` | התאמת טקסט | planned (שלב 4 (מנוע המסמך)) |  |
| `TextDirectionRightToLeft` | טקסט מימין לשמאל | implemented |  |
| `TextDirectionLeftToRight` | טקסט משמאל לימין | implemented |  |
| `MtpEditText` | עריכת טקסט | implemented | F2 |
| `ShapeFillColorPicker` | מילוי צורה | implemented |  |
| `OutlineColorPicker` | קו מתאר | implemented |  |
| `OutlineWeightGallery` | עובי קו | implemented |  |
| `MtpTextVerticalAlignment` | יישור אנכי | implemented |  |
| `MtpTextBoxMargins` | שולי תיבת טקסט | implemented |  |
| `TableColumnsGallery` | עמודות | implemented |  |
| `TextBoxLinkCreate` | יצירת קישור בין תיבות טקסט | planned (שלב 4 (מנוע המסמך)) |  |
| `TextWrappingGallery` | גלישת טקסט | planned (שלב 4 (מנוע המסמך)) |  |
| `ObjectBringForwardMenu` | הבאה קדימה | implemented |  |
| `ObjectSendBackwardMenu` | שליחה אחורה | implemented |  |
| `ObjectAlignMenu` | יישור | implemented |  |
| `ObjectsGroup` | קיבוץ | implemented | Ctrl+Shift+G |
| `ObjectsUngroup` | פירוק קבוצה | implemented | Ctrl+Shift+H |
| `ObjectRotateGallery` | סיבוב | implemented |  |
| `MtpObjectHeight` | גובה | implemented |  |
| `MtpObjectWidth` | רוחב | implemented |  |

## כלי ציור / עיצוב

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `ShapesInsertGallery` | צורות | implemented |  |
| `ShapeChangeShapeGallery` | שינוי צורה | implemented |  |
| `ShapeFillColorPicker` | מילוי צורה | implemented |  |
| `OutlineColorPicker` | קו מתאר | implemented |  |
| `OutlineWeightGallery` | עובי קו | implemented |  |
| `ShapeEffectsGallery` | אפקטים לצורה | planned (שלב 4 (מנוע המסמך)) |  |
| `TextWrappingGallery` | גלישת טקסט | planned (שלב 4 (מנוע המסמך)) |  |
| `ObjectBringForwardMenu` | הבאה קדימה | implemented |  |
| `ObjectSendBackwardMenu` | שליחה אחורה | implemented |  |
| `ObjectAlignMenu` | יישור | implemented |  |
| `ObjectsGroup` | קיבוץ | implemented | Ctrl+Shift+G |
| `ObjectsUngroup` | פירוק קבוצה | implemented | Ctrl+Shift+H |
| `ObjectRotateGallery` | סיבוב | implemented |  |
| `MtpObjectHeight` | גובה | implemented |  |
| `MtpObjectWidth` | רוחב | implemented |  |

## כלי תמונה / עיצוב

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `PictureChange` | שינוי תמונה | implemented |  |
| `PictureRecolorGallery` | צביעה מחדש | planned (שלב 4 (מנוע המסמך)) |  |
| `PictureStylesGallery` | סגנונות תמונה | planned (שלב 4 (מנוע המסמך)) |  |
| `OutlineColorPicker` | קו מתאר | implemented |  |
| `OutlineWeightGallery` | עובי קו | implemented |  |
| `TextWrappingGallery` | גלישת טקסט | planned (שלב 4 (מנוע המסמך)) |  |
| `ObjectBringForwardMenu` | הבאה קדימה | implemented |  |
| `ObjectSendBackwardMenu` | שליחה אחורה | implemented |  |
| `ObjectAlignMenu` | יישור | implemented |  |
| `ObjectsGroup` | קיבוץ | implemented | Ctrl+Shift+G |
| `ObjectsUngroup` | פירוק קבוצה | implemented | Ctrl+Shift+H |
| `ObjectRotateGallery` | סיבוב | implemented |  |
| `PictureCrop` | חיתוך | planned (שלב 4 (מנוע המסמך)) |  |
| `MtpObjectHeight` | גובה | implemented |  |
| `MtpObjectWidth` | רוחב | implemented |  |

## כלי טבלה / עיצוב

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `TableFillColorPicker` | מילוי תאים | implemented |  |
| `OutlineColorPicker` | קו מתאר | implemented |  |
| `OutlineWeightGallery` | עובי קו | implemented |  |
| `TextWrappingGallery` | גלישת טקסט | planned (שלב 4 (מנוע המסמך)) |  |
| `ObjectBringForwardMenu` | הבאה קדימה | implemented |  |
| `ObjectSendBackwardMenu` | שליחה אחורה | implemented |  |
| `ObjectAlignMenu` | יישור | implemented |  |
| `ObjectsGroup` | קיבוץ | implemented | Ctrl+Shift+G |
| `ObjectsUngroup` | פירוק קבוצה | implemented | Ctrl+Shift+H |
| `ObjectRotateGallery` | סיבוב | implemented |  |
| `MtpObjectHeight` | גובה | implemented |  |
| `MtpObjectWidth` | רוחב | implemented |  |

## כלי טבלה / פריסה

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `TableDelete` | מחיקת טבלה | implemented |  |
| `TableRowsInsertAboveWord` | הוספה מעל | implemented |  |
| `TableRowsInsertBelowWord` | הוספה מתחת | implemented |  |
| `TableColumnsInsertLeft` | הוספה משמאל | implemented |  |
| `TableColumnsInsertRight` | הוספה מימין | implemented |  |
| `TableRowsDelete` | מחיקת שורות | implemented |  |
| `TableColumnsDelete` | מחיקת עמודות | implemented |  |
| `MergeCells` | מיזוג תאים | implemented |  |
| `SplitCells` | פיצול תאים | implemented |  |
| `TableCellAlignTopRight` | יישור למעלה מימין | implemented |  |
| `TableCellAlignTopCenter` | יישור למעלה במרכז | implemented |  |
| `TableCellAlignTopLeft` | יישור למעלה משמאל | implemented |  |
| `TableCellAlignMiddleRight` | יישור באמצע מימין | implemented |  |
| `TableCellAlignMiddleCenter` | יישור באמצע במרכז | implemented |  |
| `TableCellAlignMiddleLeft` | יישור באמצע משמאל | implemented |  |
| `TableCellAlignBottomRight` | יישור למטה מימין | implemented |  |
| `TableCellAlignBottomCenter` | יישור למטה במרכז | implemented |  |
| `TableCellAlignBottomLeft` | יישור למטה משמאל | implemented |  |

## Other commands (shortcuts, menus)

| Id | Label | Status | Shortcut |
|---|---|---|---|
| `MtpDelete` | מחיקה | implemented | Delete |
| `MtpDuplicate` | שכפול | implemented | Ctrl+D |
| `TextBoxInsertVertical` | תיבת טקסט אנכית | planned (שלב 4 (מנוע המסמך)) |  |

