"""Extract the values saved in the reference workbook (ETD AER LOG 0230 v6)
into tests/excel-reference.json, so the JS engine can be checked against Excel.

Run:  python3 tests/extract_excel_reference.py   (needs: pip install openpyxl)
Re-run it whenever reference/ETD_AER_LOG_0230_v6.xlsm changes.
"""
import json
import pathlib

import openpyxl

ROOT = pathlib.Path(__file__).resolve().parent.parent
BOOK = ROOT / "reference" / "ETD_AER_LOG_0230_v6.xlsm"
OUT = ROOT / "tests" / "excel-reference.json"

# Column letters of the "Feuille" sheets (row 11 holds the headers).
INPUTS = {"rep": "A", "ty": "B", "q": "C", "a": "E", "b": "F", "l": "I",
          "n1": "Q", "k1": "R", "n2": "T", "p2": "U", "n3": "W", "e3": "X", "di": "Y"}
OUTPUTS = {"G": "G", "H": "H", "V": "J", "level": "K", "lin": "L", "sec": "M",
           "cl": "N", "dyn": "O", "sing": "AC", "cs": "AD", "ct": "AE"}


def main():
    wb = openpyxl.load_workbook(BOOK, data_only=True)
    sheets = []
    for name in ("Feuille 1", "Feuille 2"):
        ws = wb[name]
        rows = []
        for r in range(12, ws.max_row + 1):
            if not ws[f"C{r}"].value:
                continue
            rows.append({
                "row": r,
                "in": {k: ws[f"{c}{r}"].value for k, c in INPUTS.items()},
                "out": {k: ws[f"{c}{r}"].value for k, c in OUTPUTS.items()},
            })
        sheets.append({
            "sheet": name,
            "h": {"temp": ws["R8"].value, "m1": ws["F7"].value, "m2": ws["F8"].value},
            "rho": ws["U8"].value,
            "rows": rows,
        })
    OUT.write_text(json.dumps(sheets, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"{sum(len(s['rows']) for s in sheets)} rows -> {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
