// Checks the calculation engine embedded in the add-in UI (src/DimAerau/Resources/ui.html,
// <script id="calc">) against:
//   1. the values saved in the reference workbook ETD AER LOG 0230 v6 (tests/excel-reference.json);
//   2. line-by-line ports of the workbook's VBA macros ns() and Calc_Objectif_NS (reference/vba/).
//
// Run:  node --test tests/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const root = new URL('..', import.meta.url);
const html = readFileSync(new URL('src/DimAerau/Resources/ui.html', root), 'utf8');
const excel = JSON.parse(readFileSync(new URL('tests/excel-reference.json', root), 'utf8'));

// ---- load the engine exactly as shipped -------------------------------------------------
const src = /<script id="calc">([\s\S]*?)<\/script>/.exec(html)?.[1];
assert.ok(src, 'ui.html must contain <script id="calc">');
const failures = [];
const ctx = vm.createContext({ console: { assert: (ok, ...m) => { if (!ok) failures.push(m.join(' ')); } } });
vm.runInContext(`${src}\n;globalThis.E = { calc, ns, objectif, rhoAir, LEVELS, DN };`, ctx);
const { calc, ns, objectif, rhoAir, LEVELS } = ctx.E;

const close = (got, want, what, rel = 1e-9) => {
  const tol = Math.max(rel * Math.abs(want), 1e-12);
  assert.ok(Math.abs(got - want) <= tol, `${what}: got ${got}, Excel ${want}`);
};

test('built-in self-check of ui.html passes', () => {
  assert.deepEqual(failures, []);
});

// ---- 1. Excel saved values -----------------------------------------------------------------
for (const sheet of excel) {
  test(`air density matches ${sheet.sheet}!U8`, () => close(rhoAir(sheet.h.temp), sheet.rho, 'rho'));

  test(`rows of ${sheet.sheet} match Excel`, () => {
    const rows = sheet.rows.map(r => ({ ...r.in }));
    const out = calc(rows, sheet.h, 'leq'); // Excel's 3rd accessory column is "DP L. eq. m"
    sheet.rows.forEach((r, i) => {
      const o = out[i], x = r.out, at = `${sheet.sheet} row ${r.row}`;
      for (const k of ['G', 'H', 'V', 'lin', 'sec', 'dyn', 'sing']) close(o[k], x[k] ?? 0, `${at} ${k}`);
      // Excel only grades steel ducts (type A); it prints 0 otherwise, the add-in prints ''.
      assert.equal(o.level || 0, x.level, `${at} level`);
      // Excel resets its running totals on a row whose own DP is 0; the add-in only on a blank row.
      if (x.ct) close(o.ct, x.ct, `${at} cumulative DP`);
    });
  });
}

// ---- 2. VBA ports --------------------------------------------------------------------------
const lg10 = x => Math.log(x) / Math.log(10);
// Module1.bas  Function ns(D, v): later lines overwrite earlier ones (strictest wins).
function nsVBA(D, v) {
  let r = '> indus';
  if (D <= 170 && v <= 4.3) r = '<= indus';
  if (D > 170 && D <= 360 && v <= 8.29 * lg10(D) - 14.18) r = '<= indus';
  if (D > 360 && D <= 710 && v <= 13.56 * lg10(D) - 27.67) r = '<= indus';
  if (D > 710 && v <= 13.17 * lg10(D) - 26.75) r = '<= indus';
  if (D <= 180 && v <= 3.6) r = '<= ISO 40';
  if (D > 180 && D <= 405 && v <= 6.82 * lg10(D) - 11.81) r = '<= ISO 40';
  if (D > 405 && D <= 760 && v <= 10.98 * lg10(D) - 22.62) r = '<= ISO 40';
  if (D > 760 && v <= 9.67 * lg10(D) - 18.85) r = '<= ISO 40';
  if (D <= 165 && v <= 3) r = '<= ISO 30';
  if (D > 165 && D <= 400 && v <= 5.2 * lg10(D) - 8.53) r = '<= ISO 30';
  if (D > 400 && D <= 710 && v <= 8.03 * lg10(D) - 15.88) r = '<= ISO 30';
  if (D > 710 && v <= 6.86 * lg10(D) - 12.56) r = '<= ISO 30';
  return r;
}

test('ns() matches the VBA macro on a D × v grid', () => {
  let n = 0;
  for (let D = 50; D <= 2500; D += 5) {
    for (let v = 0.25; v <= 20; v += 0.05) {
      if (ns(D, v) !== nsVBA(D, v)) n++;
    }
  }
  assert.equal(n, 0, `${n} points differ from the VBA`);
});

// Module3.bas  Sub Calc_Objectif_NS (Pi = 3.1415926, tolerance 1.015 on the DN series)
function objectifVBA(Q, b, goal) {
  const Pi = 3.1415926;
  if (!b) {
    let D = 1, v = 1000;
    while (nsVBA(D, v) !== goal) { D++; v = Q / 3600 / (Pi * (D / 1000) ** 2 / 4); }
    let Dc = D;
    for (const dn of [1000, 900, 800, 710, 630, 560, 500, 450, 400, 355, 315, 250, 200, 160, 125, 100, 80]) if (D <= dn * 1.015) Dc = dn;
    return Dc;
  }
  let a = 1, v = 1000;
  const eq = a => ((2 * a * b / (a + b)) ** 1.22 * (4 * a * b / Pi) ** 1.82) ** (1 / 4.86);
  while (nsVBA(eq(a), v) !== goal) { a++; v = Q / 3600 / (Pi * (eq(a) / 1000) ** 2 / 4); }
  return Math.floor(a / 50 + 0.999) * 50;
}

test('objectif() matches Calc_Objectif_NS for round and rectangular ducts', () => {
  // Note: the VBA stops on the first size whose class EQUALS the goal; the add-in on the first
  // whose class is AT LEAST as good. They agree whenever the class only improves with size.
  for (const goal of LEVELS.slice(0, 3)) {
    for (const Q of [200, 500, 1200, 2060, 3300, 6000, 12000]) {
      assert.equal(objectif(Q, null, goal), objectifVBA(Q, null, goal), `round Q=${Q} ${goal}`);
      for (const b of [200, 300, 500]) {
        assert.equal(objectif(Q, b, goal), objectifVBA(Q, b, goal), `rect Q=${Q} b=${b} ${goal}`);
      }
    }
  }
});
