"""R128 (W11). LibreOffice works the formulas of workbooks out again, with a diagnosis when it does not finish.

A time limit says nothing by itself. So when it is reached a one-cell workbook is tried under the same limit. When that does not finish
either, the machine or its LibreOffice is at fault (exit 3, a setup failure, not a result about the workbook); when it does, the message
names the workbook that LibreOffice could not finish (exit 1)."""
import os, shutil, signal, subprocess, sys, tempfile, time, zipfile
from pathlib import Path

SETUP = 3
LIMIT = float(os.environ.get('QR_OFFICE_SECONDS', 180))


def _convert(program, files, out, limit):
    """(seconds, exit or None when the time was up, what it printed). The whole process group is ended, soffice starts a second process."""
    with tempfile.TemporaryDirectory(prefix='qr-office-') as profile, tempfile.TemporaryFile() as said:
        Path(out).mkdir(parents=True, exist_ok=True); t = time.time()
        p = subprocess.Popen([program, f'-env:UserInstallation={Path(profile).as_uri()}', '--headless', '--norestore', '--convert-to', 'xlsx:Calc MS Excel 2007 XML', '--outdir', str(out), *map(str, files)],
                             stdout=said, stderr=subprocess.STDOUT, start_new_session=True)
        try: code = p.wait(limit)
        except subprocess.TimeoutExpired: code = None
        finally:
            try: os.killpg(p.pid, signal.SIGKILL)
            except ProcessLookupError: pass
            p.wait()
        said.seek(0); return time.time() - t, code, said.read().decode('utf-8', 'replace').strip()[-400:]


def _small(folder):
    """A workbook of one formula, written by hand so that no other library is needed."""
    path = Path(folder) / 'one-cell.xlsx'; ns = 'http://schemas.openxmlformats.org/'
    with zipfile.ZipFile(path, 'w') as z:
        z.writestr('[Content_Types].xml', f'<Types xmlns="{ns}package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>')
        z.writestr('_rels/.rels', f'<Relationships xmlns="{ns}package/2006/relationships"><Relationship Id="r1" Type="{ns}officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>')
        z.writestr('xl/workbook.xml', f'<workbook xmlns="{ns}spreadsheetml/2006/main" xmlns:r="{ns}officeDocument/2006/relationships"><sheets><sheet name="One" sheetId="1" r:id="r1"/></sheets></workbook>')
        z.writestr('xl/_rels/workbook.xml.rels', f'<Relationships xmlns="{ns}package/2006/relationships"><Relationship Id="r1" Type="{ns}officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>')
        z.writestr('xl/worksheets/sheet1.xml', f'<worksheet xmlns="{ns}spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1"><f>1+1</f></c></row></sheetData></worksheet>')
    return path


def _machine(): return f"{os.cpu_count()} processors, load {os.getloadavg()[0]:.1f}"


def recalculate(files, out, limit=None, program=None):
    """Writes the recalculated copies to out. Ends the program with a diagnosis when one is missing."""
    limit = limit or LIMIT; files = [Path(f) for f in files]; out = Path(out); out.mkdir(parents=True, exist_ok=True)
    program = program or shutil.which('soffice') or shutil.which('libreoffice')
    if not program: print('SETUP: LibreOffice (soffice) is not on PATH. No workbook has been checked.', file=sys.stderr); sys.exit(SETUP)
    with tempfile.TemporaryDirectory(prefix='qr-office-out-') as made:   # a folder of its own: a lock left by an interrupted run does not matter
        seconds, code, said = _convert(program, files, made, limit)
        for f in files:
            if (Path(made) / f.name).is_file(): shutil.move(Path(made) / f.name, out / f.name)
            else: (out / f.name).unlink(missing_ok=True)
    lost = [f for f in files if not (out / f.name).is_file()]
    if code == 0 and not lost:
        print(f'LibreOffice recalculated {len(files)} workbooks in {seconds:.0f} s ({_machine()})'); return [out / f.name for f in files]
    what = f"{len(files) - len(lost)} of {len(files)} workbooks after {seconds:.0f} s ({'time limit' if code is None else f'exit {code}'}; {_machine()}). {said}"
    with tempfile.TemporaryDirectory(prefix='qr-office-') as t:
        small, ended, _ = _convert(program, [_small(t)], Path(t) / 'out', limit); fine = ended == 0 and (Path(t) / 'out/one-cell.xlsx').is_file()
    if not fine: print(f'SETUP: LibreOffice finished {what} A workbook with one cell did not finish either ({small:.0f} s), so this is the machine or its LibreOffice and not the workbooks. Nothing has been checked.', file=sys.stderr); sys.exit(SETUP)
    sizes = ', '.join(f'{f.name} ({f.stat().st_size // 1024} kB)' for f in lost) or 'none missing'
    print(f'FAIL: LibreOffice finished {what} A workbook with one cell took {small:.0f} s. Not finished: {sizes}.' + (f' On a slow machine give more time with QR_OFFICE_SECONDS (now {limit:.0f}).' if code is None else ''), file=sys.stderr); sys.exit(1)


if __name__ == '__main__': recalculate(sys.argv[2:], sys.argv[1])
