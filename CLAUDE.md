# CLAUDE.md — DIM Aérau

Revit add-in (C#, Revit 2022–2026) for duct pressure-loss calculation and sizing, with a
WebView2 HTML/JS UI. French product (UI FR/EN, user messages in French). Read `README.md`,
`docs/ARCHITECTURE.md` and `docs/CALCULATIONS.md` first.

## Commands

```bash
node --test tests/*.test.mjs                     # engine vs Excel — run after any change to ui.html calc
scripts/build.sh                                 # build 2022–2026 + dist/DIM-Aerau-<ver>.zip
dotnet build src/DimAerau/DimAerau.csproj -c Release -p:RevitVersion=2025
python3 tests/extract_excel_reference.py         # regenerate tests/excel-reference.json from the .xlsm
```

The .NET 8 SDK may not be installed in a fresh cloud container. Install it with the
official script (only `builds.dotnet.microsoft.com` is reachable):

```bash
curl -sSL https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.sh | bash -s -- --channel 8.0
export PATH="$HOME/.dotnet:$PATH"
```

UI changes can be checked in a browser: `src/DimAerau/Resources/ui.html` runs in demo mode
outside Revit (Playwright/Chromium is available for screenshots).

## Rules

- **Formulas must stay identical to ETD AER LOG 0230 v6** (`reference/`). Any change to
  `<script id="calc">` must keep `tests/calc.test.mjs` green; add a test case when changing
  behaviour. The `check()` self-test inside ui.html must also stay consistent.
- DTO field names (`Row`, `Size`, `Request`, `DocInfo`…) are the JSON contract with
  `ui.html`: change both sides together.
- One source for all Revit years. API differences go behind `#if REVIT2024_OR_GREATER` /
  `REVIT2025_OR_GREATER` (e.g. `ElementId.IntegerValue` → `.Value`). Build every year
  (`scripts/build.sh`) before committing C# changes.
- Revit API calls only through `Dispatcher` (ExternalEvent) — never from the WebView2
  message handler directly.
- Model changes go in a single transaction so `Ctrl+Z` undoes the whole apply.
- The version lives in `src/DimAerau/DimAerau.csproj` `<Version>` only; packaging files
  use `{{VERSION}}`. Update `CHANGELOG.md` with each change.
- Keep user-facing text in French (with the English variant via `T('fr', 'en')` in the UI).
- Nothing can be tested inside Revit from the cloud: say so, and list what the user should
  check in Revit (2022 is the tested version).

## Context

- Source was recovered by decompiling the shipped 1.2 DLLs (no original sources); local
  variable names come from the decompiler and may be renamed freely for clarity.
- `releases/DIM-Aerau-1.2.zip` is the original shipped package — keep for comparison.
