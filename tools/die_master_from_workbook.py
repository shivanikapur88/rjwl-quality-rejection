#!/usr/bin/env python3
"""Model and die master from the die-wise rejection workbook, for the shop-floor register.

Reads the "Model Name" / "Cavity No." columns of the die-wise layout (headings in one row, one row per die below, a "Total"
row at the end; a blank model cell continues the model above, as merged cells do) and writes the JSON body of
POST /api/register/admin/dies: [{"model": "...", "cavity": "S1"}, ...].

The output is PLANT DATA: it is refused inside this repository and only counts are printed. Nothing else in the workbook
(production or reject figures) is read.

    python3 -I tools/die_master_from_workbook.py <die-wise.xlsx> <output.json>
"""
import json, os, re, sys

CAVITY = re.compile(r"^[A-Z0-9-]{1,10}$")


def norm(v):
    return re.sub(r"\s+", " ", str(v)).strip() if v is not None else ""


def read(path):
    import openpyxl
    wb = openpyxl.load_workbook(path, read_only=True, data_only=True)
    for ws in wb.worksheets:
        rows = list(ws.iter_rows(values_only=True))
        for i, row in enumerate(rows[:10]):
            heads = [norm(v).lower().rstrip(".") for v in row]
            if "model name" in heads and "cavity no" in heads:
                return extract(ws.title, rows, i, heads.index("model name"), heads.index("cavity no"))
    raise SystemExit('No sheet has the die-wise headings "Model Name" and "Cavity No." in its first 10 rows.')


def extract(sheet, rows, head, mcol, ccol):
    out, seen, model, carried = [], set(), "", 0
    for n, row in enumerate(rows[head + 1:], start=head + 2):
        m = norm(row[mcol]) if mcol < len(row) else ""
        c = norm(row[ccol]).upper() if ccol < len(row) else ""
        if m.lower() == "total":
            break
        if not c:
            if m:  # a model line without a cavity (e.g. a sub-heading row below the headings) is not a die
                model = m
            continue
        if m:
            model = m
        elif model:
            carried += 1
        else:
            raise SystemExit(f"{sheet}!row {n}: cavity {c} has no model above it.")
        if not CAVITY.match(c):
            raise SystemExit(f"{sheet}!row {n}: '{c}' is not a cavity number (e.g. S1).")
        key = (model.upper(), c)
        if key in seen:
            raise SystemExit(f"{sheet}!row {n}: the same model and cavity appear twice.")
        seen.add(key)
        out.append({"model": model, "cavity": c})
    if not out:
        raise SystemExit("No dies found below the headings.")
    return out, carried


def main(argv):
    if len(argv) != 3:
        raise SystemExit(__doc__)
    src, dst = argv[1], os.path.abspath(argv[2])
    repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    if os.path.commonpath([repo, dst]) == repo:
        raise SystemExit("Refusing to write plant data inside the repository; choose a path outside it.")
    dies, carried = read(src)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(dies, f, ensure_ascii=False, indent=1)
    print(f"{len({d['model'].upper() for d in dies})} models, {len(dies)} dies written"
          + (f" ({carried} rows took the model from the row above)" if carried else ""))


if __name__ == "__main__":
    main(sys.argv)
