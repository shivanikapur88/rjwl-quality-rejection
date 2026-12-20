from tempfile import TemporaryDirectory
from pathlib import Path
from openpyxl import Workbook,load_workbook
from stage_masters import stage
with TemporaryDirectory() as t:
    p=Path(t)
    w=Workbook()
    s=w.active
    s.title='Consolidate'
    s['A3']='SYN-M';s['B3']='01'
    s['A260']='SYN-M';s['B260']='02'
    s['A264']='SYN-C';s['B264']='SYN-M'
    w.save(p/'model.xlsx')
    m=Workbook()
    for tab in ['Machine master for GDC','Machine master for Machine shop']:
        a=m.create_sheet(tab)
        a.append(['Shop','Cell','Machine'])
        a.append(['SYN','A',7]);a['C2'].number_format='000'
    m.save(p/'shop.xlsx')
    try:
        stage(p/'model.xlsx',p/'shop.xlsx',p/'duplicate.xlsx')
    except ValueError as error:
        assert 'Duplicate machine' in str(error)
    else:
        raise AssertionError('A machine listed on both tabs must be reconciled')
    a['C2']=8
    m.save(p/'shop.xlsx')
    stage(p/'model.xlsx',p/'shop.xlsx',p/'review.xlsx')
    out=load_workbook(p/'review.xlsx')
    c=out['Machines']['D3']
    print('Input cavities 2, staged',out['Model cavities'].max_row-2,'machine 007 exported as',c.value,c.number_format)
    assert out['Model cavities'].max_row==4 and c.value=='007'
    # Section lengths are derived from boundaries. Never import an
    # unsupported number format or quietly skip extra data after a total.
    s['A261']='Total'
    s['B261']=2
    s['B265']='Total'
    s['A265']=1
    w.save(p/'model.xlsx')
    stage(p/'model.xlsx',p/'shop.xlsx',p/'totals.xlsx')
    def refused():
        w.save(p/'model.xlsx')
        m.save(p/'shop.xlsx')
        try:
            stage(p/'model.xlsx',p/'shop.xlsx',p/'unexpected.xlsx')
        except ValueError:
            return
        raise AssertionError('Expected private staging to refuse ambiguous input')
    s['B261']=3
    refused()
    s['B261']=2
    s['A266']='Unexpected'
    refused()
    s['A266']=None
    a['C2'].number_format='0.00'
    refused()
    a['C2']='=5+2'
    refused()
    print('PASS totals, unexpected rows, unsupported formats and formula refusal')
    a['C2']=8
    a['C2'].number_format='000'
    from datetime import date
    for j, (label,value) in enumerate([('Station','SYN-01'),('Models','SYN-M'),('Status','Inactive'),
                                      ('Commissioning date',date(2030,6,2)),('Discontinuation date',date(2031,7,3))],4):
        a.cell(1,j,label)
        a.cell(2,j,value)
    m.save(p/'shop.xlsx')
    stage(p/'model.xlsx',p/'shop.xlsx',p/'metadata.xlsx')
    row=list(load_workbook(p/'metadata.xlsx')['Machines'].values)[-1]
    assert row[6:11]==('SYN-01','SYN-M','Inactive','2030-06-02','2031-07-03')
    print('PASS station, models, status and service dates')
