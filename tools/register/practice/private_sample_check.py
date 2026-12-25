"""Exercise the staging and sample builders using invented workbooks only."""
import json
import sys
import subprocess
from pathlib import Path
from tempfile import TemporaryDirectory
from openpyxl import Workbook, load_workbook
from private_sample import build

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from stage_masters import stage


def check(kit, work):
    models = Workbook()
    sheet = models.active
    sheet.title = 'Consolidate'
    for row in [('Model','Cavity'), ('SYN-M123','01'), ('TOTAL',1), ('SYN-C','SYN-M123'), (1,'TOTAL')]:
        sheet.append(row)
    models.save(work/'models.xlsx')
    machines = Workbook()
    machines.remove(machines.active)
    for title, code, station in [('GDC','SYN-G123','GDC-CAST'),('Machine shop','SYN-M123','MC-LINE')]:
        sheet = machines.create_sheet('Machine master for '+title)
        sheet.append(['Shop','Cell','Machine','Station','Status','From','Until'])
        for suffix, place, status, start, end in [
            ('',station,'Active','2026-12-14','2026-12-14'),
            ('OLD',station,'Active',None,'2026-12-13'),
            ('NEW',station,'Active','2026-12-15',None),
            ('OFF',station,'Inactive',None,None),
            ('OTHER','SYN-OTHER','Active',None,None)
        ]:
            sheet.append(['SYN', 'SYN-LINE', code+suffix,place,status,start,end])
    def prepare():
        machines.save(work/'machines.xlsx')
        stage(work/'models.xlsx',work/'machines.xlsx',work/'staged.xlsx')
    prepare()
    build(kit,work/'staged.xlsx',work/'review.html')
    template=Workbook()
    for row in range(5,208):
        template.active.cell(row,1,'---')
        template.active.cell(row,23,f'=SUM(C{row}:V{row})')
    for expected,cavity in [('Matched','01'),('Master only','1')]:
        template.active['A5']='SYN-M123'
        template.active['B5']=cavity
        template.save(work/'mr.xlsx')
        target=work/f'pair-{cavity}.html'
        build(kit,work/'staged.xlsx',target,work/'mr.xlsx')
        page=json.JSONDecoder().raw_decode(target.read_text().split('const data=',1)[1])[0]
        assert page['mrCompared'] and page['models'][0]['dies'][0]['mrMatch']==expected
    counts=json.loads((work/'review.counts.json').read_text())
    assert counts['machines']['GDC']==counts['machines']['MC']==1
    html=(work/'review.html').read_text()
    data,_=json.JSONDecoder().raw_decode(html.split('const data=',1)[1])
    assert data['models'][0]['modelName']=='SYN-M123'
    assert data['models'][0]['dies'][0]['cavityNo']=='01'
    for station in data['stations']:
        if station['stage'] in ('GDC','MC'):
            expected = 'SYN-G123' if station['stage']=='GDC' else 'SYN-M123'
            assert [m['code'] for m in station['machines']]==[expected]
    assert data['reviewCells']==['SYN-LINE'] and counts['cells']==1
    assert 'PRIVATE · R128 · OFFLINE' in html
    assert next(s for s in data['stations'] if s['stage']=='GDC')['machines'][0]['reviewCell']=='SYN-LINE'
    for invalid in ['SYN-G123','Machine','7']:
        sheet.append(['SYN','SYN-LINE',invalid])
        if invalid=='7':
            sheet.append(['SYN','SYN-LINE','007'])
        try:
            prepare()
        except ValueError as error:
            assert 'machine' in str(error).lower()
        else:
            raise AssertionError(invalid)
        sheet.delete_rows(7,2)
    # R125: the headings of a booking sheet. A known heading keeps its register row, a new one is added in the sheet's order.
    known=[d['name'] for d in data['catalogue']['GDC-CAST'] if d['category']=='Casting']
    # R127: all six lists come from the sheets. A stage suffix is the only difference that is seen through; the plant's text stays with the name.
    names=lambda code,kind:[d['name'] for d in data['catalogue'][code] if d['category']==kind]
    mr,cram,pt=names('MC-LINE','MR'),names('MC-LINE','CRAM'),names('PT-INSP','CRAM')
    order=Workbook(); order.remove(order.active)
    for title,extra,rows in [('GDC (SYN)',['Warm-Up'],[known[0]+' CR','SYN new crack CR',*known[1:]]),('Post operations (SYN)',[],[known[0]+' CR','SYN new crack CR',*known[1:]]),
                             ('Machine shop MR (SYN)',['SETTING'],[mr[0],mr[1]+' MR',*mr[2:]]),('Machine shop CRAM (SYN)',[],[cram[1]+' CRAM',cram[0],'SYN run (SYN flat)',*cram[2:]]),
                             ('PT CRAM (SYN)',[],pt),('FI CRAM (SYN)',[],['SYN paint','OTHERS CRAM'])]:
        s=order.create_sheet(title); s.append(['Model','Cavity','Rejection']); s.append([None,None,*extra,*rows,'Total'])
    order.save(work/'order.xlsx')
    build(kit,work/'staged.xlsx',work/'order.html',None,work/'order.xlsx')
    lists=json.JSONDecoder().raw_decode((work/'order.html').read_text().split('const data=',1)[1])[0]['suppliedDefects']
    shown=lambda key:[x['name'] for x in lists[key]]
    assert shown('GDC Casting')==[known[0],'SYN new crack',*known[1:]] and shown('PO Casting')[:2]==[known[0],'SYN new crack'] and lists['GDC Casting'][0]['heading']==known[0]+' CR'
    assert shown('MC MR')==mr and shown('MC CRAM')==[cram[1],cram[0],'SYN run (SYN flat)',*cram[2:]] and shown('PT CRAM')==pt and shown('FI CRAM')==['SYN paint','OTHERS']
    # what the page itself offers, after its own scripts
    subprocess.run(['node',str(Path(__file__).with_name('runtime_lists.cjs')),str(work/'order.html'),str(work/'lists.json')],check=True)
    final=json.loads((work/'lists.json').read_text())['catalogue']; offered=lambda code,kind:[(o['name'],o['heading']) for o in final[code] if o['category']==kind]
    for code,key in [('GDC-CAST','GDC Casting'),('PO-INSP','PO Casting'),('MC-LINE','MC MR'),('MC-LINE','MC CRAM'),('PT-INSP','PT CRAM'),('FI-INSP','FI CRAM')]:
        assert offered(code,key.split()[1])==[(x['name'],x['heading']) for x in lists[key]],key
    row=next(o for o in final['MC-LINE'] if o['name']=='SYN run (SYN flat)'); assert row['column']=='' and not row['remark']   # no export column: said, not guessed
    assert next(o for o in final['FI-INSP'] if o['name']=='OTHERS')['remark']
    order['GDC (SYN)'].delete_cols(4); order.save(work/'short.xlsx')
    try:
        build(kit,work/'staged.xlsx',work/'short.html',None,work/'short.xlsx')
    except ValueError as error:
        assert 'casting defect of the register' in str(error) and not (work/'short.html').exists()
    else:
        raise AssertionError('A register defect missing from the sheet must stop the build')
    # Rebuild the private sample, with only invented rows, through the same
    # entry point used for the handover. The test never opens private inputs.
    staged=load_workbook(work/'staged.xlsx')
    equipment=staged['Machines']
    equipment.delete_rows(3, equipment.max_row-2)
    for i in range(12):
        equipment.append(['GDC','SYN','SYN-A' if i<6 else 'SYN-B',f'SYN-M{i}',i+3])
    equipment.append(['MC','SYN','SYN-LINE','SYN-MC',15])
    staged.save(work/'switch.xlsx')
    build(kit,work/'switch.xlsx',work/'01-TRY-IN-BROWSER.html')
    subprocess.run(['node',str(Path(__file__).with_name('r103-cells.cjs')),str(work)],check=True)
    equipment.cell(3,3).value=None
    staged.save(work/'missing.xlsx')
    try:
        build(kit,work/'missing.xlsx',work/'invalid.html')
    except ValueError as error:
        assert 'Missing casting cell' in str(error)
        assert not (work/'invalid.html').exists()
    else:
        raise AssertionError('A machine without its cell must stop the build')
    print('PASS synthetic master boundaries, repeated headers, duplicate codes and exact identifiers')


if __name__ == '__main__':
    with TemporaryDirectory() as temp:
        check(Path(sys.argv[1]),Path(temp))
