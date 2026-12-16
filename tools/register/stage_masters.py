"""Prepare a private review workbook. No database or catalogue writes."""
from pathlib import Path
from argparse import ArgumentParser
import os
import re
from datetime import date
from openpyxl import Workbook, load_workbook
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter


def key(text):
    return " ".join(str(text or "").upper().split())


def displayed(cell):
    v = cell.value
    if v is None:
        return None
    if cell.data_type == 's':
        return v
    if cell.data_type == 'n' and isinstance(v, int) and 0 <= v < 10**15:
        fmt = cell.number_format
        if fmt in ('General', '@'):
            return str(v)
        if re.fullmatch('0+', fmt):
            return str(v).zfill(len(fmt))
    raise ValueError(f"Use a literal text identifier at {cell.coordinate}")


def sections(ws):
    # Accept a header in row 1 followed immediately by data, or the standard row 2 header.
    first = 2 if 'MODEL' in key(ws['A1'].value) and 'CAVITY' in key(ws['B1'].value) and 'MODEL' not in key(ws['A2'].value) else 3
    rows = []
    for row in ws.iter_rows(min_row=first):
        if any(c.value is not None for c in row[2:]):
            raise ValueError(f"Unmapped field at row {row[0].row}")
        left, right = map(displayed, row[:2])
        if left is not None or right is not None:
            rows.append((row[0].row, left, right))
    ends = [i for i, (_, a, b) in enumerate(rows) if key(a) == 'TOTAL' or key(b) == 'TOTAL']
    if ends:
        if len(ends) != 2 or ends[1] != len(rows)-1 or key(rows[ends[0]][1]) != 'TOTAL' or key(rows[-1][2]) != 'TOTAL':
            raise ValueError("Check both section totals and any additional rows")
        pairs, clients = rows[:ends[0]], rows[ends[0]+1:-1]
        for value, count in [(rows[ends[0]][2], len(pairs)), (rows[-1][1], len(clients))]:
            if value is not None and value != str(count):
                raise ValueError("Check section count")
    else:
        # Compact export without totals must have one unambiguous split.
        cuts = [i for i in range(1,len(rows)) if
                {key(a) for _,a,_ in rows[:i]} == {key(b) for _,_,b in rows[i:]}]
        if len(cuts) != 1:
            raise ValueError("Cannot identify the two sections")
        pairs, clients = rows[:cuts[0]], rows[cuts[0]:]
    if not pairs or not clients:
        raise ValueError("Empty section")
    return pairs, clients


def stage(source, equipment, destination):
    path = Path(destination).resolve()
    if any((parent / ".git" / "HEAD").exists() or (parent / ".git").is_file() for parent in path.parents):
        raise ValueError("Choose a private destination outside version control")
    if path.suffix.lower() != ".xlsx":
        raise ValueError("Use an .xlsx destination")
    # Only parse the mapped cells. Never evaluate links, macros or formulas.
    models = load_workbook(source, data_only=False, keep_links=False)["Consolidate"]
    shops = load_workbook(equipment, data_only=False, keep_links=False)
    customers, cavities, machines = {}, {}, []
    pairs, clients = sections(models)
    for row, customer, name in clients:
        if key(name) == "---":
            continue
        if not key(customer) or not key(name) or key(name) in customers:
            raise ValueError(f"Check customer at row {row}")
        customers[key(name)] = customer
    for row, name, die in pairs:
        if name is None and die is None:
            continue
        pair = key(name), key(die)
        if pair in cavities or not pair[1] or pair[0] not in customers:
            raise ValueError(f"Check model and cavity at row {row}")
        cavities[pair] = (customers[pair[0]], name, str(die), row)
    if set(customers) != {p[0] for p in cavities}:
        raise ValueError("Check customer coverage")
    seen = set()
    for code, tab in [('GDC', 'Machine master for GDC'), ('MC', 'Machine master for Machine shop')]:
        ws = shops[tab]
        # Preserve optional columns by heading, even if the order changes.
        aliases = {
            'STATION': 'Station', 'STATION / LINE': 'Station', 'LINE': 'Station', 'BOOKING STATION': 'Station',
            'MODELS': 'Models', 'APPLICABLE MODELS': 'Models', 'MODEL': 'Models',
            'ACTIVE': 'Active', 'STATUS': 'Active', 'ACTIVE STATUS': 'Active',
            'FROM': 'From', 'COMMISSIONING DATE': 'From', 'IN SERVICE FROM': 'From',
            'UNTIL': 'Until', 'DISCONTINUATION DATE': 'Until', 'IN SERVICE THROUGH (OPTIONAL)': 'Until',
            'MACHINE NAME': 'Name', 'NOTES': 'Notes', 'SHIFT RESTRICTION IF ANY': 'Restriction'}
        extra = {}
        for c in ws[1][3:]:
            field = aliases.get(key(c.value))
            if field is None and all(ws.cell(i,c.column).value is None for i in range(2,ws.max_row+1)):
                continue
            if field is None or field in extra:
                raise ValueError(f"Unmapped or repeated heading at {c.coordinate}")
            extra[field] = c.column
        if key(ws.cell(1,2).value) in ('STATION','LINE','STATION / LINE','BOOKING STATION'):
            if 'Station' in extra:
                raise ValueError('Two station columns')
            extra['Station'] = 2
        merged = {(i,r.min_col): ws.cell(r.min_row,r.min_col) for r in ws.merged_cells.ranges
                  if r.min_col == r.max_col and r.min_col != 3 for i in range(r.min_row,r.max_row+1)}
        def read(i,j):
            cell = merged.get((i,j),ws.cell(i,j))
            if j in (extra.get('From'),extra.get('Until')) and isinstance(cell.value,date):
                return cell.value.strftime('%Y-%m-%d')
            if j == extra.get('Active') and isinstance(cell.value,bool):
                return 'Active' if cell.value else 'Inactive'
            return displayed(cell)
        for i in range(2, ws.max_row + 1):
            if all(c.value is None for c in ws[i]):
                continue
            shop, cell, machine = [read(i,j) for j in (1,2,3)]
            fields = {field: read(i,j) for field,j in extra.items()}
            number = key(machine)
            if number and (number == key(ws.cell(1,3).value) or number in ('MACHINE','MACHINE NO','MACHINE NUMBER')):
                raise ValueError(f"Repeated machine header at {code} row {i}")
            identity = number.lstrip('0') or '0' if number.isdecimal() else number
            if number and identity in seen:
                raise ValueError(f"Duplicate machine at {code} row {i}")
            seen.add(identity)
            machines.append((code, shop, cell, machine, i,
                             "Mapping pending" if number else "Number missing", *(fields.get(f) for f in
                             ('Station','Models','Active','From','Until','Name','Restriction','Notes'))))
    out = Workbook()
    out.remove(out.active)

    def sheet(title, headings, rows, widths):
        ws = out.create_sheet(title)
        ws.freeze_panes = 'B3'
        ws.sheet_view.showGridLines = False
        ws.sheet_properties.pageSetUpPr.fitToPage = True
        ws.page_setup.paperSize = ws.PAPERSIZE_A4
        ws.page_setup.orientation = 'landscape'
        ws.page_setup.fitToWidth, ws.page_setup.fitToHeight = 1, 0
        ws.print_title_rows = "1:2"
        ws.sheet_properties.tabColor = "13796B"
        ws.merge_cells(start_row=1, start_column=1, end_row=1, end_column=len(headings))
        ws['A1'] = "PRIVATE    /    " + title.upper() + "     •     REVIEW ONLY"
        ws.append(headings)
        for row in rows:
            ws.append(row)
        for i, width in enumerate(widths, 1):
            ws.column_dimensions[get_column_letter(i)].width = width
        ws.auto_filter.ref = f"A2:{get_column_letter(len(widths))}{ws.max_row}"
        for i, row in enumerate(ws.rows, 1):
            ws.row_dimensions[i].height = 32 if i < 3 else 27
            for c in row:
                if isinstance(c.value, str):
                    c.data_type = 's'
                bg = "14344D" if i == 1 else "146B67" if i == 2 else "FFF0CE" if c.value == "Number missing" else "EFF5FA" if i % 2 else "FFFFFF"
                c.fill = PatternFill("solid", fgColor=bg)
                c.font = Font(name='Calibri', size=13 if i == 1 else 11, bold=i < 3, color="FFFFFF" if i < 3 else "14344D")
                c.alignment = Alignment(vertical='center', wrap_text=True, indent=1)
    sheet("Review", ["Area", "Coverage", "Before import"], [
        ("Casting", f"{len(cavities)} pairs, {len(customers)} models", "Verify the model and cavity codes against the source."),
        ("Machine list", f"{len(machines)} rows", "Confirm stations, applicable models, status and service dates."),
        ("Missing numbers", str(sum(not key(m[3]) for m in machines)), "Filter Machines by Number missing. Leave unassigned until confirmed."),
        ("PT, FI, PO", "No master supplied", "Provide machines and station assignments for these stages."),
        ("Data handling","No live import", "Do not add this workbook to Git or the practice kit.")], [25,36,82])
    sheet("Model cavities", ["Customer","Model","Cavity","Source row"], cavities.values(), [25,45,25,18])
    sheet("Machines", ["Stage","Shop","Cell","Machine number","Source row","Review status","Station","Models","Active","From","Until","Name","Restriction","Notes"],
          machines, [12,22,29,30,14,24,18,24,14,16,16,25,22,36])
    if out['Model cavities'].max_row - 2 != len(pairs) or out['Machines'].max_row - 2 != len(machines):
        raise ValueError("Source and staged counts differ")
    with os.fdopen(os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'wb') as stream:
        out.save(stream)
    print(len(customers), "models,", len(cavities), "pairs,", len(machines), "machine rows")


if __name__ == '__main__':
    parser = ArgumentParser(description=__doc__)
    for arg in ('models', 'machines', 'output'):
        parser.add_argument(arg)
    args = parser.parse_args()
    stage(args.models, args.machines, args.output)
