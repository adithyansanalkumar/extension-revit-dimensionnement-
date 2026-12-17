# Calculations — mapping to ETD AER LOG 0230 v6

The engine is `<script id="calc">` in `src/DimAerau/Resources/ui.html`. It reproduces the
"Feuille" sheets of `reference/ETD_AER_LOG_0230_v6.xlsm` (author of the VBA: Benoît
Poussin, AXIMA). `tests/calc.test.mjs` checks it against the values saved in the workbook
and against JS ports of the VBA macros.

Units: Q in m³/h, sizes in mm, V in m/s, pressure in **daPa** (1 daPa = 10 Pa).

## Inputs per section (one table row)

| Excel col | JS field | Meaning |
|---|---|---|
| A | `rep` | Repère tronçon |
| B | `ty` | Duct type: `A` steel/alu, `M1` / `M2` other material with roughness ε₁ / ε₂ |
| C | `q` | Flow Q (m³/h) |
| E / F | `a` / `b` | Side a (or Ø D) / side b (empty → round) |
| I | `l` | Duct length (m) |
| P Q R | `t1 n1 k1` | Accessory 1: name, count, ksi |
| S T U | `t2 n2 p2` | Accessory 2: name, count, ΔP (daPa, manufacturer value) |
| V W X | `t3 n3 e3` | Accessory 3: name, count, equivalent length (m) — or `k3` = ksi in *ksi* mode |
| Y | `di` | ΔP diaphragme (daPa) |

Global (Hypothèses): air temperature `R8` (°C, default 20), roughness `F7` = ε M1 (mm,
default 3, *béton brut*), `F8` = ε M2 (default 1, *béton lisse*).

## Formulas

| Quantity | Excel | Formula |
|---|---|---|
| Air density ρ | U8 | ρ = 0.029 / 8.314 × 1.01325·10⁵ / (273 + T) |
| Hydraulic Ø Dh (`G`) | G | rect: 2ab/(a+b), round: a |
| Velocity V | J | rect: Q/3600/(a·b)·10⁶, round: Q/3600·4/π/(Dh/1000)² |
| Linear DP, steel (`lin`) | L | 5.32 ρ V^1.85 / Dh^1.25 (daPa/m) |
| Linear DP, M1/M2 | L | 1000 ρ V²/20 / Dh / (1.14 − 2 log₁₀(ε/Dh))² |
| Equivalent Ø at same Q & DP (`H`) | H | (5.32 ρ / lin × (10⁶ Q/900/π)^1.85)^(1/4.95) |
| Noise class | K | `ns(H, V_H)` with V_H = Q/3600/π/(H/1000)²·4 — steel only |
| Section DP (`sec`) | M | l × lin |
| Dynamic pressure (`dyn`) | O | ρ V²/20 |
| Singular DP (`sing`) | AC | n1·k1·dyn + n2·p2 + n3·(e3·lin  *or*  k3·dyn) + di |
| Totals `cl` / `cs` / `ct` | N / AD / AE | running sums of sec, sing, sec+sing |
| Diaphragm Ø (`dd`) | Z, AB | z = √(0.0001598·di·Dh⁴/ρ/Q²); d = √(3+4z+√(1+8(1+z)z))/2/(1+z)·Dh |

Running totals reset on a blank row (the add-in uses blank rows to separate branches).
Excel resets them on any row whose own DP is 0 — the only intentional difference.

## Noise class `ns(D, v)` (VBA Module1)

Strictest class whose velocity curve holds, D in mm:

| Class | D ≤ … | then | then | above |
|---|---|---|---|---|
| ≤ ISO 30 | 165: v ≤ 3 | ≤ 400: 5.2 lg D − 8.53 | ≤ 710: 8.03 lg D − 15.88 | 6.86 lg D − 12.56 |
| ≤ ISO 40 | 180: v ≤ 3.6 | ≤ 405: 6.82 lg D − 11.81 | ≤ 760: 10.98 lg D − 22.62 | 9.67 lg D − 18.85 |
| ≤ indus | 170: v ≤ 4.3 | ≤ 360: 8.29 lg D − 14.18 | ≤ 710: 13.56 lg D − 27.67 | 13.17 lg D − 26.75 |
| > indus | otherwise | | | |

## Target size `objectif(Q, b, goal)` (VBA Module3 `Calc_Objectif_NS`)

* Round: smallest integer D meeting the goal, rounded up to the DN series
  80 … 1000 with a 1.5 % tolerance (D ≤ 1.015·DN).
* Rectangular with b fixed: smallest a whose equivalent Ø
  ((2ab/(a+b))^1.22 (4ab/π)^1.82)^(1/4.86) meets the goal, rounded up to 50 mm
  (bounded at 20 000 mm in the add-in to avoid an endless loop).

## Not ported (yet)

* `dpd()` — *ΔP mesurée entre faces du diaphragme* (Excel column AA).
* `ns_r()` — noise level in dB from Q and v (unused by the sheet formulas).
