# Architecture

```
Revit ribbon "DIM Aérau" ── OpenCommand ──► MainWindow (WPF, owner = Revit)
                                               │ hosts
                                               ▼
                                   WebView2  ◄──── ui.html (embedded resource)
                                               │  window.chrome.webview.postMessage(JSON)
                                               ▼
                                   MainWindow.OnMessage(Request)
                       ┌───────────────────────┴────────────────────────┐
             file commands (UI thread)                     Revit commands (ExternalEvent)
             state / save / open                          Dispatcher.Run → InRevit(...)
                                                          init, systems, load, show,
                                                          link, sizes, apply
```

* **App** (`IExternalApplication`) creates the ribbon tab, resolves the WebView2 DLLs from
  the add-in folder (`AssemblyResolve`), and forwards `ViewActivated` so the UI knows when
  the user switched to another model.
* **MainWindow** is modeless. Every message has an `id`; the C# side answers
  `{"id":…, "data":…}` or `{"id":…, "error":"…"}`. A cancelled pick answers an empty error.
* **Dispatcher** queues actions and raises one `ExternalEvent`, because the Revit API may
  only be called from Revit's own thread.
* JSON uses `DataContractJsonSerializer` (no NuGet dependency, works on .NET 4.8 and 8).
  DTOs: `Request`, `Row`, `Size`, `DocInfo`, `SystemInfo`, `LoadResult`, `PathInfo`,
  `LinkInfo`, `ApplyResult`, `Problem`, `Part`. **Field names are the JSON contract with
  `ui.html` — rename on both sides or not at all.**

## Message protocol (`Request.cmd`)

| cmd | Thread | Arguments | Returns |
|---|---|---|---|
| `state` | UI | `key`, `text` | writes `%APPDATA%\DimAerau\<sha1(model path)>.json` (autosave) |
| `save` / `open` | UI | `text` | `.dimaerau` file via Save/Open dialog |
| `init` | Revit | — | `DocInfo`: Revit version, title, project name, duct types in use, market sizes (round/rect from *Duct Sizes*), saved state |
| `systems` | Revit | — | `SystemInfo[]`: supply / return / exhaust systems with flow & length |
| `load` | Revit | `sys`, `path` | `LoadResult` = one `PathInfo` (rows) per terminal. `path` 0 = every terminal of the system, 1 = pick one terminal, 2 = current selection. The UI computes each path and keeps the **critical path** (largest total DP, then longest); for “Réseau complet” (UI path 3, sent as 0) `whole()` appends the other branches without repeating a duct |
| `show` | Revit | `ids` | selects + zooms on the ducts |
| `link` | Revit | — | links the current selection to a table row |
| `sizes` | Revit | `ids` | current sizes (to resync after edits in Revit) |
| `apply` | Revit | `items: Size[]` | `ApplyResult`: resizes, rebuilds fittings, reports problems / warnings |

## C# modules

* **Reseau.cs** — walks a `MechanicalSystem` from the equipment as a tree (`Tree`), builds
  one path per terminal (`Build`; the critical one is chosen in the UI), cuts each duct into rows at every tap
  (`Cut`: flow decreases after each tap), and collects fittings per row: joints → *t1*,
  accessories (dampers, terminals…) → *t2*, elbows → *t3* (`Slot` aggregates “2 × Coude 90°”).
* **Sections.cs** — `Apply` runs one `Transaction` and tries three modes in turn until one
  succeeds: split ducts + rebuild fittings → rebuild fittings only → resize only. A failure preprocessor (`IFailuresPreprocessor`) turns
  Revit errors into `Problem`s naming the guilty elements.
* **Raccords.cs** — plans each duct's new pieces (split where flow changes when
  “réduction” is allowed), deletes and recreates elbows / tees / crosses / transitions
  with the same family type (`KeepType`), and reconnects taps.
* **Adaptation/Ajuste.cs** (1.2) — after resizing, adapts accessory families whose
  connectors are driven by parameters, removes useless reducers, and builds tees robustly
  (`Tee`: tries straight, then sliding, then compact placement).

## UI (`Resources/ui.html`)

Single file, vanilla JS, no framework or build step. Sections:

* `<script id="calc">` — the **calculation engine** (port of the Excel sheet), see
  [CALCULATIONS.md](CALCULATIONS.md). Tested by `tests/calc.test.mjs`.
* State `S`, persisted keys in `KEEP` (autosave per model + `.dimaerau` files).
* `KSI` — default singular-loss coefficients (literature values, *to be validated by the
  design office*); user overrides live in `S.ksi`.
* Screens: `net()` (Réseau Revit), `dim()`, `sim()` (simple sizing), `applyView()`,
  `report()` (note de calcul), `hyp()`, `help()`. Actions are in `ACT`.
* `live = !!window.chrome?.webview` — false in a normal browser → demo data.

## Versions / targets

One project, `RevitVersion` property (2022–2026). `< 2025` → `net48`, `≥ 2025` →
`net8.0-windows`. Compile constants: `REVIT<year>`, `REVIT2024_OR_GREATER`,
`REVIT2025_OR_GREATER`. Example: `ElementId.IntegerValue` was removed in the Revit 2026
API, so `Ajuste.IdValue()` uses `ElementId.Value` from 2024 on.

The bundle (`packaging/PackageContents.xml`) maps each Revit year to
`Contents/<year>/DimAerau.addin`; the add-in is loaded at Revit startup.
