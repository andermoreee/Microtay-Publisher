# Microtay's Publisher

<div dir="rtl">

**Microtay's Publisher** היא תוכנת הוצאה לאור שולחנית עברית, שנועדה לפתוח, לערוך וליצור פרסומים שנוצרו ב-Microsoft Publisher, שהתמיכה בה הסתיימה באוקטובר 2026.

מצב הפרויקט: **שלב 2, ארכיטקטורה**. עדיין אין גרסה שמישה.

</div>

A Hebrew-first, RTL-native desktop publishing application for Windows. It aims to open, edit and create Microsoft Publisher (.pub) documents.

| Path | Contents |
|---|---|
| `docs/` | Phase 1 research (UI/menu inventory, UX behaviour, .PUB format, compatibility matrix) and Phase 2 architecture |
| `docs/adr/` | Architecture decision records |
| `src/` | Application source (.NET) |
| `native/` | C/C++ bridge to libmspub |
| `spikes/` | Phase 2 technical experiments and their results |
| `tests/` | Automated tests and the .pub test corpus |
| `tools/research/` | Format-inspection scripts |

## Build

```bash
native/build-native.sh        # pinned + patched libmspub and the pubbridge library
dotnet test Microtay.slnx      # libraries and tests (Linux or Windows)
```

The WPF application (`src/Microtay.App`) runs on Windows only. See `docs/technical_architecture.md` and `.github/workflows/ci.yml`.

Licence: **not yet chosen** (open decision for the project owner). Third-party components keep their own licences.
