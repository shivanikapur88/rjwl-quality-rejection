#!/usr/bin/env python3
"""R84: the worked shift for the plant, on SYNTHETIC figures only.

Reads shift.synthetic.json (one S1 shift, one wheel per punch) and writes a workbook that traces the punches to the
Machine Shop MR sheet in the plant's layout (Month / Shift header, Model Name, Cavity No., one column per defect with
SETTING among them, Total = SUM including SETTING), then to the plant's machining formula:

    A total production, B total rejection (SETTING included), C setting,
    D = A - C, E = B - C, final rejection % = E / D x 100

and to the DPR day the register exports. Every figure in the workbook is a formula over the Punches and Production
sheets, so the plant can change a punch and watch the totals move.

    python3 -I worked_shift.py <out.xlsx>
    python3 -I worked_shift.py <out.xlsx> --check [--register worked_shift_register.json]

--check recalculates the workbook with LibreOffice (soffice, headless) and compares every computed cell with the
fixture's expected figures and, when given, with the register's own figures written by the unit test
RegisterWorkedShiftTests (REGISTER_WORKED_SHIFT_DIR). It prints only synthetic figures.
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile

import openpyxl
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter

HERE = os.path.dirname(os.path.abspath(__file__))
FIXTURE = os.path.join(HERE, "shift.synthetic.json")
BOLD = Font(bold=True)
HEAD = PatternFill("solid", fgColor="DDE7F0")
NOTE = Font(italic=True, color="555555")
THIN = Side(style="thin", color="999999")
BOX = Border(left=THIN, right=THIN, top=THIN, bottom=THIN)
STATION = {"GDC": "GDC", "MC": "Machine Shop", "PT": "PT", "FI": "FI"}
CATEGORY = {"WarmUp": "Warm-Up", "Casting": "Casting", "Setting": "Setting", "MR": "MR", "CRAM": "CRAM"}


def load():
    with open(FIXTURE, encoding="utf-8") as f:
        fx = json.load(f)
    if fx.get("synthetic") is not True:
        sys.exit("The fixture must be marked synthetic.")
    return fx


def header(ws, row, values):
    for i, v in enumerate(values, 1):
        c = ws.cell(row=row, column=i, value=v)
        c.font = BOLD
        c.fill = HEAD
        c.border = BOX
        c.alignment = Alignment(wrap_text=True, vertical="center")


def widths(ws, w):
    for i, x in enumerate(w, 1):
        ws.column_dimensions[get_column_letter(i)].width = x


def build(fx, path):
    models = {m["id"]: m for m in fx["models"]}
    cavity = {d["id"]: d["cavity"] for m in fx["models"] for d in m["dies"]}
    wb = openpyxl.Workbook()

    # ---- Read me ----
    ws = wb.active
    ws.title = "Read me"
    lines = [
        ("Worked shift: synthetic example", BOLD),
        (fx["note"], NOTE),
        (f"Production day {fx['date']}, shift {fx['shift']} ({fx['shiftHours']}). One wheel per punch.", None),
        ("", None),
        ("Sheets", BOLD),
        ("Punches: every reject punched in the shift, one wheel each, with the station, machine, model, cavity and casting date.", None),
        ("Production: the production count punched for each machine at the end of the shift.", None),
        ("Machine shop MR: the plant's cavity-wise layout. Each cell counts the punches; Total = SUM of all columns, SETTING included.", None),
        ("Machining formula: A, B, C, D, E and the final rejection % per model, by customer, and for the shift.", None),
        ("Rej. Trends (day): the line the register exports to the DPR workbook for this day.", None),
        ("", None),
        ("Machining formula (plant, 14 Dec 2026)", BOLD),
        ("A = total production; B = total rejection, the MR sheet's Total (SETTING included); C = setting rejection (inside B).", None),
        ("D = final production = A - C;  E = final rejection = B - C;  final rejection % = E / D x 100.", None),
        ("", None),
        ("How the register books it", BOLD),
        ("Setting is usage that adds 0 to rejection (plant rule, 7 Dec), so the register's MR count is E. SETTING keeps its own column.", None),
        ("The register divides MR by the Machine Shop production as punched. That equals D only if the punched count leaves out the setting wheels.", None),
        ("Question for the plant: is the Machine Shop production that will be punched gross (setting wheels included, like A) or net (like D)?", BOLD),
        ("The 'Machining formula' sheet shows both readings. Nothing in the register's calculation changes until the plant answers.", None),
        ("", None),
        ("A cavity labelled S1 is the die's cavity, not shift S1.", NOTE),
    ]
    for i, (t, f) in enumerate(lines, 1):
        c = ws.cell(row=i, column=1, value=t)
        if f:
            c.font = f
    ws.column_dimensions["A"].width = 130

    # ---- Punches ----
    pu = wb.create_sheet("Punches")
    header(pu, 1, ["No.", "Time", "Station", "Machine", "Model", "Cavity", "Casting date", "Casting shift", "Category", "Defect"])
    for i, p in enumerate(sorted(fx["punches"], key=lambda x: (x["time"], x["station"])), 1):
        defect = "SETTING" if p["category"] == "Setting" else ("Warm-Up" if p["category"] == "WarmUp" else p["defect"])
        row = [i, p["time"], STATION[p["station"]], p["machine"], models[p["model"]]["name"], cavity[p["die"]],
               p["castingDate"] or "", p["castingShift"] or "", CATEGORY[p["category"]], defect]
        for j, v in enumerate(row, 1):
            pu.cell(row=i + 1, column=j, value=v).border = BOX
    npu = len(fx["punches"]) + 1
    widths(pu, [5, 7, 13, 13, 15, 8, 12, 12, 10, 20])
    pu.freeze_panes = "A2"

    # ---- Production ----
    pr = wb.create_sheet("Production")
    header(pr, 1, ["Time", "Station", "Machine", "Model", "Produced", "", "Cavity"])
    for i, p in enumerate(fx["production"], 2):
        for j, v in enumerate([p["time"], STATION[p["station"]], p["machine"], models[p["model"]]["name"], p["produced"], None, cavity.get(p.get("die"))], 1):
            pr.cell(row=i, column=j, value=v).border = BOX
    npr = len(fx["production"]) + 1
    widths(pr, [7, 13, 13, 15, 10, 12, 12])

    rng = lambda col: f"Punches!${col}$2:${col}${npu}"
    prg = lambda col: f"Production!${col}$2:${col}${npr}"

    # ---- Machine shop MR (plant layout) ----
    mr = wb.create_sheet("Machine shop MR")
    cols = fx["mrColumns"]
    first, last = 3, 2 + len(cols)
    total_col = last + 1
    L = get_column_letter
    mr["A1"], mr["B1"], mr["C1"] = "Month", fx["date"][:7], "Consolidated Sheet Cavity wise For Rejection"
    mr["A2"], mr["B2"] = "Shift", fx["shift"]
    mr["A3"], mr["B3"], mr["C3"] = "Model Name", "Cavity No.", "Machining Rejection"
    for c in ("A1", "A2", "A3", "B3", "C1", "C3"):
        mr[c].font = BOLD
    for j, name in enumerate(cols, first):
        c = mr.cell(row=4, column=j, value=name)
        c.font, c.fill, c.border = BOLD, HEAD, BOX
        c.alignment = Alignment(wrap_text=True, text_rotation=90, horizontal="center")
    t = mr.cell(row=4, column=total_col, value="Total")
    t.font, t.fill, t.border = BOLD, HEAD, BOX
    r = 5
    mr_rows = []
    for m in fx["models"]:
        for d in m["dies"]:
            mr.cell(row=r, column=1, value=m["name"]).border = BOX
            mr.cell(row=r, column=2, value=d["cavity"]).border = BOX
            for j, name in enumerate(cols, first):
                f = (f'=COUNTIFS({rng("C")},"Machine Shop",{rng("E")},$A{r},{rng("F")},$B{r},{rng("J")},{L(j)}$4,'
                     f'{rng("I")},"<>CRAM")')
                mr.cell(row=r, column=j, value=f).border = BOX
            mr.cell(row=r, column=total_col, value=f"=SUM({L(first)}{r}:{L(last)}{r})").border = BOX
            mr_rows.append((m["name"], d["cavity"], r))
            r += 1
    mr.cell(row=r, column=1, value="Total").font = BOLD
    for j in range(first, total_col + 1):
        c = mr.cell(row=r, column=j, value=f"=SUM({L(j)}5:{L(j)}{r - 1})")
        c.font, c.border = BOLD, BOX
    mr_total_row = r
    setting_col = L(first + cols.index("SETTING"))
    widths(mr, [15, 9] + [5.5] * len(cols) + [7])
    mr.row_dimensions[4].height = 120
    mr.freeze_panes = "C5"
    mr.cell(row=r + 2, column=1, value="Each cell counts Machine Shop MR and SETTING punches of that model, cavity and defect. "
            "Total = SUM of every column, SETTING included (B in the formula).").font = NOTE

    # ---- Machining formula ----
    fm = wb.create_sheet("Machining formula")
    header(fm, 1, ["Model", "Customer", "A Total production", "B Total rejection", "C Setting", "D Final production = A - C",
                   "E Final rejection = B - C", "Final rejection % = E / D x 100", "Register MR (setting adds 0)",
                   "MR ÷ (gross production − setting) %", "MR ÷ gross production % (unadjusted)"])
    mrA = f"'Machine shop MR'!$A$5:$A${mr_total_row - 1}"
    mrT = f"'Machine shop MR'!${L(total_col)}$5:${L(total_col)}${mr_total_row - 1}"
    mrS = f"'Machine shop MR'!${setting_col}$5:${setting_col}${mr_total_row - 1}"
    fr = {}
    r = 2
    for m in fx["models"]:
        fm.cell(row=r, column=1, value=m["name"])
        fm.cell(row=r, column=2, value=m["customer"])
        fm.cell(row=r, column=3, value=f'=SUMIFS({prg("E")},{prg("B")},"Machine Shop",{prg("D")},$A{r})')
        fm.cell(row=r, column=4, value=f"=SUMIFS({mrT},{mrA},$A{r})")
        fm.cell(row=r, column=5, value=f"=SUMIFS({mrS},{mrA},$A{r})")
        fr[m["name"]] = r
        r += 1
    model_rows = (2, r - 1)
    # customer summary (the plant's model summary is grouped by customer)
    r += 1
    fm.cell(row=r, column=1, value="By customer").font = BOLD
    r += 1
    for cust in sorted({m["customer"] for m in fx["models"]}):
        fm.cell(row=r, column=1, value=cust)
        for j, col in ((3, "C"), (4, "D"), (5, "E")):
            fm.cell(row=r, column=j, value=f"=SUMIFS({col}${model_rows[0]}:{col}${model_rows[1]},$B${model_rows[0]}:$B${model_rows[1]},$A{r})")
        fr[cust] = r
        r += 1
    r += 1
    fm.cell(row=r, column=1, value="Shift").font = BOLD
    for j, col in ((3, "C"), (4, "D"), (5, "E")):
        fm.cell(row=r, column=j, value=f"=SUM({col}{model_rows[0]}:{col}{model_rows[1]})").font = BOLD
    fr["Shift"] = r
    for rr in fr.values():
        fm.cell(row=rr, column=6, value=f"=C{rr}-E{rr}")
        fm.cell(row=rr, column=7, value=f"=D{rr}-E{rr}")
        fm.cell(row=rr, column=8, value=f'=IF(F{rr}>0,ROUND(G{rr}/F{rr}*100,2),"")')
        fm.cell(row=rr, column=9, value=f"=G{rr}")
        fm.cell(row=rr, column=10, value=f'=IF(F{rr}>0,ROUND(I{rr}/F{rr}*100,2),"")')
        fm.cell(row=rr, column=11, value=f'=IF(C{rr}>0,ROUND(I{rr}/C{rr}*100,2),"")')
        for j in range(1, 12):
            fm.cell(row=rr, column=j).border = BOX
        for j in (8, 10, 11):
            fm.cell(row=rr, column=j).number_format = "0.00"
    r += 2
    for t in ["Columns C to H follow the plant's formula. Column I is the register's MR: setting adds 0, so it equals E.",
              "Column J is what the register shows if the Machine Shop punches net production (setting wheels left out): it equals H.",
              "Column K is what the register would show if the punched count is gross (setting wheels included, like A): it is lower than H,",
              "so the register would then have to deduct the setting usage from production before dividing. The plant is asked which it is."]:
        fm.cell(row=r, column=1, value=t).font = NOTE
        r += 1
    widths(fm, [16, 17, 12, 12, 10, 14, 14, 15, 13, 18, 18])
    fm.row_dimensions[1].height = 62

    # ---- Rej. Trends (day) ----
    rt = wb.create_sheet("Rej. Trends (day)")
    header(rt, 1, ["Date", "GDC production", "Warm-Up", "Casting defects", "Machine setting (adds 0)", "CR = Warm-Up + casting + setting",
                   "Machining production", "MR", "CRAM at machining", "CRAM at PT", "CRAM at FI", "CRAM", "Setting usage (shown apart)",
                   "Total rejection"])
    cat = lambda c, st=None: (f'COUNTIFS({rng("I")},"{c}"' + (f',{rng("C")},"{st}"' if st else "") + ")")
    vals = [fx["date"], f'=SUMIFS({prg("E")},{prg("B")},"GDC")', "=" + cat("Warm-Up"), "=" + cat("Casting"), 0, "=C2+D2+E2",
            f'=SUMIFS({prg("E")},{prg("B")},"Machine Shop")', "=" + cat("MR"), "=" + cat("CRAM", "Machine Shop"), "=" + cat("CRAM", "PT"),
            "=" + cat("CRAM", "FI"), "=I2+J2+K2", "=" + cat("Setting"), "=F2+H2+L2"]
    for j, v in enumerate(vals, 1):
        rt.cell(row=2, column=j, value=v).border = BOX
    rt.cell(row=4, column=1, value="The register exports the Machine setting column as 0 (setting adds 0) and reports the usage apart, as here.").font = NOTE
    widths(rt, [12] + [13] * 13)
    rt.row_dimensions[1].height = 62

    for sh in wb.worksheets:   # print each sheet landscape, one page wide
        sh.page_setup.orientation = "landscape"
        sh.page_setup.fitToWidth, sh.page_setup.fitToHeight = 1, 0
        sh.sheet_properties.pageSetUpPr.fitToPage = True
    wb.save(path)
    return {"mr_rows": mr_rows, "mr_total_row": mr_total_row, "total_col": total_col, "setting_col": setting_col, "formula_rows": fr}


def recalc(path):
    soffice = shutil.which("soffice") or shutil.which("libreoffice")
    if not soffice:
        sys.exit("--check needs LibreOffice (soffice) to recalculate the formulas.")
    out = tempfile.mkdtemp(prefix="worked_shift_")
    profile = tempfile.mkdtemp(prefix="lo_profile_")
    subprocess.run([soffice, f"-env:UserInstallation=file://{profile}", "--headless", "--calc", "--convert-to", "xlsx", "--outdir", out, path],
                   check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=180)
    return os.path.join(out, os.path.basename(path))


def check(fx, layout, path, register=None, *, recalculated=False):
    wb = openpyxl.load_workbook(path if recalculated else recalc(path), data_only=True)
    problems, n = [], 0

    def eq(where, got, want):
        nonlocal n
        n += 1
        if got != want:
            problems.append(f"{where}: {got!r}, expected {want!r}")

    mr = wb["Machine shop MR"]
    tc = layout["total_col"]
    sc = openpyxl.utils.column_index_from_string(layout["setting_col"])
    want = {(c["model"], c["cavity"]): c for c in fx["expected"]["mrCavities"]}
    for model, cav, r in layout["mr_rows"]:
        w = want[(model, cav)]
        eq(f"MR {model} {cav} Total (B)", mr.cell(row=r, column=tc).value, w["B"])
        eq(f"MR {model} {cav} SETTING (C)", mr.cell(row=r, column=sc).value, w["C"])
    eq("MR Total row", mr.cell(row=layout["mr_total_row"], column=tc).value, fx["expected"]["machining"]["Shift"]["B"])
    fm = wb["Machining formula"]
    for name, w in fx["expected"]["machining"].items():
        r = layout["formula_rows"][name]
        got = [fm.cell(row=r, column=j).value for j in range(3, 8)]
        eq(f"{name} A..E", got, [w["A"], w["B"], w["C"], w["D"], w["E"]])
        eq(f"{name} final rejection %", f"{fm.cell(row=r, column=8).value:.2f}", w["pct"])
        eq(f"{name} register % if net", f"{fm.cell(row=r, column=10).value:.2f}", w["pct"])
        eq(f"{name} register % if gross", f"{fm.cell(row=r, column=11).value:.2f}", w["pctIfDividedByA"])
    rt = wb["Rej. Trends (day)"]
    d = fx["expected"]["dprDay"]
    keys = ["gdcProduction", "warmUp", "castingDefects", "machineSetting", "cr", "machiningProduction", "mr", "cramMachining", "cramPt", "cramFinal", "cram", "settingUsage"]
    for j, k in enumerate(keys, 2):
        eq(f"Rej. Trends {k}", rt.cell(row=2, column=j).value, d[k])
    eq("Rej. Trends total rejection", rt.cell(row=2, column=14).value, d["totalRejection"])

    if register:
        with open(register, encoding="utf-8") as f:
            reg = json.load(f)
        if reg.get("synthetic") is not True:
            sys.exit("The register figures must come from the synthetic unit test.")
        day = reg["dprDay"]
        for k, rk in [("gdcProduction", "GdcProduction"), ("warmUp", "WarmUp"), ("castingDefects", "CastingDefects"), ("machineSetting", "MachineSetting"),
                      ("cr", "Cr"), ("machiningProduction", "MachiningProduction"), ("mr", "Mr"), ("cramMachining", "CramMachining"), ("cramPt", "CramPt"),
                      ("cramFinal", "CramFinal"), ("cram", "Cram"), ("settingUsage", "SettingUsage")]:
            eq(f"register DPR {rk} vs workbook", day[rk], rt.cell(row=2, column=2 + keys.index(k)).value)
        for row in reg["mrSheet"]:
            r = next(rr for m, c, rr in layout["mr_rows"] if m == row["Model"] and c == row["Cavity"])
            eq(f"register MR {row['Model']} {row['Cavity']} E vs workbook B - C", row["total"],
               mr.cell(row=r, column=tc).value - mr.cell(row=r, column=sc).value)
            for name, q in row["cells"].items():
                j = 3 + fx["mrColumns"].index(name)
                eq(f"register MR {row['Model']} {row['Cavity']} {name}", q, mr.cell(row=r, column=j).value)
        total = next(b for b in reg["bridge"] if b["Measure"] == "Total rejection")
        eq("register total rejection vs workbook", total["HeadlineQty"], rt.cell(row=2, column=14).value)

    for p in problems:
        print("DIFFERS", p)
    print(f"worked shift check: {n - len(problems)} of {n} figures agree")
    return not problems


def main(argv):
    if not argv or argv[0].startswith("-"):
        sys.exit(__doc__)
    fx = load()
    layout = build(fx, argv[0])
    print(f"wrote {argv[0]} (synthetic)")
    if "--check" in argv:
        reg = argv[argv.index("--register") + 1] if "--register" in argv else None
        sys.exit(0 if check(fx, layout, argv[0], reg) else 1)


if __name__ == "__main__":
    main(sys.argv[1:])
