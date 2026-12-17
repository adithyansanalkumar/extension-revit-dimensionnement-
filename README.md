# DIM Aérau — extension Revit de dimensionnement des gaines

Revit add-in (2022 → 2026) that computes **aeraulic pressure losses** and **sizes ductwork**
directly on the Revit model, with the same formulas as the in-house Excel sheet
**ETD AER LOG 0230 v6 — Calculs de pertes de charge aérauliques**. It can then write the
chosen sections back to Revit and rebuild the elbows, tees and reducers at the new size.

![DIM Aérau — démonstration](docs/img/ui-demo.png)

*Author: Sanalkumar Adithyan · current version: **1.2.0** (see [CHANGELOG](CHANGELOG.md)).*

## What it does

| Screen (ruban « DIM Aérau » → *Dimensionner*) | Role |
|---|---|
| **Réseau Revit** | Lists the mechanical systems (soufflage / reprise / extraction), loads a path: critical path, path to a picked terminal, current selection, or the whole network. |
| **Dimensionnement** | Excel-style table: flow, a × b or Ø, length, velocity, ISO 30 / ISO 40 / indus noise class, linear DP, singular DP (ksi or equivalent length), cumulative DP. |
| **Dimensionnement simple** | Picks the smallest market size that respects a velocity and/or DP/m limit. |
| **Appliquer à Revit** | Writes sizes to the ducts, rebuilds fittings, adapts accessories, places reducers where the size changes (one Revit transaction → `Ctrl+Z` undoes it). |
| **Note de calcul / Hypothèses / Aide** | Printable report, air temperature & roughness (M1/M2), help. |

## Repository layout

```
src/DimAerau/                 C# add-in (one source for every Revit year)
  App.cs, OpenCommand.cs      ribbon tab + button, opens the window
  MainWindow.cs               WPF window hosting WebView2, JSON message bridge
  Dispatcher.cs               ExternalEvent queue (Revit API calls from the UI)
  Reseau.cs                   reads the duct network → calculation rows
  Sections.cs                 reads / shows / applies sections in a transaction
  Raccords.cs                 splits ducts, rebuilds elbows/tees/crosses/reducers
  Adaptation/Ajuste.cs        adapts accessories & tee geometry to the new size (v1.2 fix)
  Resources/ui.html           the whole UI + calculation engine (HTML/JS, no build step)
packaging/                    PackageContents.xml, .addin, INSTALLER.cmd, LISEZMOI.txt
scripts/build.sh              builds 2022–2026 and makes dist/DIM-Aerau-<version>.zip
tests/                        engine checked against the Excel workbook + its VBA macros
reference/                    ETD_AER_LOG_0230_v6.xlsm and its VBA (Module1/Module3.bas)
releases/DIM-Aerau-1.2.zip    the original 1.2 package, kept as a reference
docs/                         ARCHITECTURE.md, CALCULATIONS.md
```

More detail: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and
[docs/CALCULATIONS.md](docs/CALCULATIONS.md).

## Working on it (cloud or local)

Requirements: **.NET 8 SDK** and **Node 18+**. No Revit or Windows is needed to build —
the Revit API comes from the `Nice3point.Revit.Api.*` reference packages.

```bash
node --test tests/*.test.mjs        # engine vs Excel ETD AER LOG 0230 v6
```

```bash
scripts/build.sh                    # all years → dist/DIM-Aerau-1.2.0.zip
```

```bash
dotnet build src/DimAerau/DimAerau.csproj -c Release -p:RevitVersion=2025   # one year
```

| Revit | Target | Notes |
|---|---|---|
| 2022, 2023, 2024 | .NET Framework 4.8 | 2022 tested in Revit |
| 2025, 2026 | .NET 8 (`net8.0-windows`) | built from the same code, not yet tested in Revit |

**UI work without Revit:** open `src/DimAerau/Resources/ui.html` in any browser — it runs in
*Démonstration* mode with sample data (everything except the Revit calls).

**CI:** every push runs the tests and builds the ZIP (GitHub Actions → *build* → artifact
`DIM-Aerau`). Pushing a tag `v1.2.1` also publishes a GitHub Release with the ZIP.

## Releasing a new version

1. Bump `<Version>` in `src/DimAerau/DimAerau.csproj` (the package files pick it up).
2. Add an entry to `CHANGELOG.md`.
3. `node --test tests/*.test.mjs && scripts/build.sh`, test the ZIP in Revit.
4. Tag `vX.Y.Z` and push → the release appears on GitHub.

## Install (users)

Unzip, close Revit, double-click `INSTALLER.cmd` (copies the bundle to
`%APPDATA%\Autodesk\ApplicationPlugins\DimAerau.bundle`). Full instructions in
[packaging/LISEZMOI.txt](packaging/LISEZMOI.txt). Results must be checked by an HVAC
engineer, especially fan selection.

## Origin of the source

The original project sources were not in the repository (only the compiled
`DIM-Aerau-1.2.zip`). The code in `src/` was **recovered by decompiling** the 1.2
DLLs with ILSpy against the real Revit / .NET reference assemblies, then cleaned up so it
builds. The UI (`ui.html`) is byte-identical to the shipped one, and a decompile of the
rebuilt DLL matches the original logic. Local names inside methods are the decompiler's,
not the original ones.
