# Microtay's Publisher

<div dir="rtl">

**Microtay's Publisher** היא תוכנת הוצאה לאור שולחנית עברית, שנועדה לפתוח, לערוך וליצור פרסומים שנוצרו ב-Microsoft Publisher, שהתמיכה בה הסתיימה באוקטובר 2026.

מצב הפרויקט: **גרסה 0.6.0, תצוגה מקדימה** (כל שמונת השלבים). יש פתיחת קובצי Publisher, עריכה, שמירה, ייצוא והדפסה, תוכנית התקנה וגרסה ניידת. הכול נבדק ב-324 בדיקות אוטומטיות. **החלון עצמו עדיין לא הופעל על Windows, והייבוא עוד לא הושווה ל-Publisher עצמה**, ולכן זו גרסה לבדיקה ולא לעבודה שוטפת.

- [מדריך למשתמש](docs/user_guide_he.md)
- [הערות גרסה](docs/RELEASE_NOTES.md)
- [דוח בדיקות](docs/test_report.md)
- [טבלת תאימות](docs/compatibility_matrix.md)
- [הוראות בנייה](docs/BUILDING.md)

</div>

A Hebrew-first, RTL-native desktop publishing application for Windows. It aims to open, edit and create Microsoft Publisher (.pub) documents.

| Path | Contents |
|---|---|
| `docs/` | Phase 1 research, Phase 2 architecture, Phase 3 UI status ([`phase3_ui_status.md`](docs/phase3_ui_status.md), [`ui_commands.md`](docs/ui_commands.md)), Phase 4 status ([`phase4_document_engine_status.md`](docs/phase4_document_engine_status.md)), Phase 5 status ([`phase5_pub_compatibility_status.md`](docs/phase5_pub_compatibility_status.md)), Phase 6 status ([`phase6_windows_integration_status.md`](docs/phase6_windows_integration_status.md)), Phase 7 QA ([`phase7_qa_status.md`](docs/phase7_qa_status.md)), compatibility matrix, progress report |
| `docs/adr/` | Architecture decision records |
| `src/` | Application source (.NET) |
| `installer/` | Inno Setup script for the Windows installer |
| `native/` | C/C++ bridge to libmspub |
| `spikes/` | Phase 2 technical experiments and their results |
| `tests/` | Automated tests and the .pub test corpus |
| `tools/research/` | Format-inspection scripts |

## Build

Full instructions, including the installer, the portable zip and the smoke test: [`docs/BUILDING.md`](docs/BUILDING.md).

```bash
native/build-native.sh        # pinned + patched libmspub and the pubbridge library
dotnet test Microtay.slnx      # libraries and tests (Linux or Windows)
```

The WPF application (`src/Microtay.App`) runs on Windows only; on Linux it compiles but cannot start. To run it on Windows (10 1809 or later, .NET 10 SDK):

```bash
dotnet run --project src/Microtay.App
```

Opening `.pub` files also needs the native `pubbridge.dll` built by the Windows CI job. Renderer test images are written to `artifacts/screenshots/` and test PDFs to `artifacts/pdf/` (the PDF tests use poppler's `pdftotext`/`pdffonts` when installed). After changing commands, regenerate `docs/ui_commands.md` with `MICROTAY_UPDATE_DOCS=1 dotnet test`. See `docs/technical_architecture.md` and `.github/workflows/ci.yml`.

Licence: **not yet chosen** (open decision for the project owner). Third-party components keep their own licences.
