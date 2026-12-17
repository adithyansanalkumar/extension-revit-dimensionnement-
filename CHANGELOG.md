# Changelog

## Unreleased

- Source code recovered from the 1.2 DLLs and put under version control (`src/`).
- Single project for every Revit year (`-p:RevitVersion=2022…2026`), buildable on Linux /
  in the cloud; `scripts/build.sh` produces the installable ZIP; GitHub Actions CI.
- `DimAerau.Ajuste.dll` merged into `DimAerau.dll` (folder `Adaptation/`).
- Revit 2025 / 2026 now get the 1.2 code (tee fix, accessory adaptation, “Réseau complet”)
  instead of 1.0 — `ElementId.IntegerValue` (removed in the 2026 API) replaced by
  `ElementId.Value` from 2024 on. **Not yet tested in Revit 2025/2026.**
- Tests: calculation engine checked against the Excel workbook and its VBA macros.

## 1.2.0 — 2026-12-17

- Tee correction: tees rebuilt with straight / sliding / compact placement (`Ajuste.Tee`).
- Accessories adapted to the new section; useless reducers removed.
- “Réseau complet” path: critical path first, then every other branch.
- Message when fittings touch each other at the chosen size.
- Revit 2022 tested; 2023 / 2024 built, not tested; 2025 / 2026 still shipped 1.0.

## 1.0.0

- First version: network loading, Excel-equivalent sizing table, simple sizing, apply to
  Revit with elbow / tee / reducer rebuild, calculation note, FR / EN.
