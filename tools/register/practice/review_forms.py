"""Add private review sheets in memory. Never import decisions into the register."""
from collections import Counter
from textwrap import wrap
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter
from openpyxl.worksheet.datavalidation import DataValidation


def review_sheet(book, name, title, hint, headings, widths, rows, choice_col, choices, *, height=45):
    tab = book.create_sheet(name)
    tab.sheet_view.showGridLines = False
    tab.sheet_properties.tabColor = '08776C'
    tab.sheet_properties.pageSetUpPr.fitToPage = True
    tab.page_setup.orientation = 'landscape'
    tab.page_setup.paperSize = tab.PAPERSIZE_A4
    tab.page_setup.fitToWidth = 1
    tab.page_setup.fitToHeight = 0
    tab.freeze_panes = 'B5'
    tab.print_title_rows = '1:4'
    tab.oddFooter.left.text = 'PRIVATE    /    REVIEW ONLY'
    tab.oddFooter.right.text = '&P  /  &N'
    last = get_column_letter(len(widths))
    for j,width in enumerate(widths,1):
        tab.column_dimensions[get_column_letter(j)].width = width
    for i in range(1,4):
        tab.merge_cells(start_row=i,start_column=1,end_row=i,end_column=len(widths))
    options = DataValidation(type='list',formula1='"'+','.join(choices)+'"',allow_blank=True)
    options.showErrorMessage = True
    options.error = 'Choose a listed response or leave the decision open.'
    tab.add_data_validation(options)
    col = get_column_letter(choice_col)
    final = 4 + len(rows)
    options.add(f'{col}5:{col}{final}')
    tab.auto_filter.ref = f'A4:{last}{final}'
    tab.print_area = f'A1:{last}{final}'
    for i,values in enumerate([ [title],[hint],['Blue cells are for replies. Blank means undecided. No response changes a booking or permission.'], headings ]+rows,1):
        tab.row_dimensions[i].height = {1:32,2:37,3:24,4:33}.get(i,height)
        if i>4:
            lines = max(len(wrap(str(v),max(6,int(widths[k]*.76)))) for k,v in enumerate(values))
            tab.row_dimensions[i].height = max(height,16*lines+12)
        for j,v in enumerate(values,1):
            c=tab.cell(i,j,v)
            if isinstance(v,str): c.data_type='s'
            dark = i in (1,4)
            fill = {1:'10364C',2:'E3F3F0',3:'EDF3F7',4:'00675F'}.get(i,
                    'DDEEFF' if j>=choice_col else 'F2F7FA' if i%2 else 'FFFFFF')
            c.fill=PatternFill('solid',fgColor=fill)
            c.font=Font(name='Calibri',size=15 if i==1 else 11,bold=dark or j==1,
                        color='FFFFFF' if dark else '15344B')
            c.alignment=Alignment(vertical='center',wrap_text=True,indent=1)
    return tab


def add_forms(book, catalog, crosswalk, missing):
    decisions = []
    for status,model,cavity,master,layout in crosswalk:
        if status=='Matched': continue
        decisions.append([status,model or '—',cavity or '—',str(master or '—'),str(layout or '—'),None,None])
    if decisions:
        review_sheet(book,'MR decisions','01    /    MR template decisions',
            'Choose a treatment for each exception. Keep leading zeros. Check any additions against the source row on MR crosswalk.',
            ['Exception','Model','Cavity','Master row','MR row','Decision','Notes'],
            [24,35,14,14,14,22,35],decisions,6,['Add to MR','Keep separate','Retire placeholder','Check source'])
    if missing:
        review_sheet(book,'Machine decisions','02    /    Unnumbered machines',
            'Identify placeholders or request a separate master update. Supply actual numbers through the approved internal channel.',
            ['Master','Source row','Current handling','Decision','Notes'],[25,18,35,30,45],
            [['Machine Shop',r,'Excluded from selection',None,None] for r in missing],
            4,['Placeholder','Update master','Check source'])
    order=['GDC','PO','MC','PT','FI']
    labels={'ReworkOperation':'Operation','ReworkCause':'Cause','WarmUp':'Warm-up','Casting':'Casting','MR':'MR','CRAM':'CRAM','Setting':'Setting'}
    rows=[]
    for stage in order:
        counts=Counter()
        choices = [r for r in catalog if r[0] == stage]
        if stage=='GDC' and choices and not any(r[1]=='WarmUp' for r in choices):
            choices.insert(0, ('GDC','WarmUp',None,'Warm-up (no defect name)'))
        for st,kind,op,name in choices:
            group = (kind,op if kind=='ReworkCause' else None)
            counts[group]+=1
            rows.append([stage,labels.get(kind,kind),op or '—',counts[group],name,None,None])
    review_sheet(book,'Choice review','03    /    Rejection and rework choices',
        'Review the practice catalogue by stage. Numbers restart for each group or operation. Check wording, sequence, omissions and Hindi on the screen. Examples need approval.',
        ['Stage','Group','Operation','No.','Choice','Response','Change requested'],[11,15,30,9,36,20,35],rows,6,
        ['OK','Rename','Move','Duplicate','Missing option','Check Hindi','Review'],height=36)
    roles=['Shop Quality Manager','Plant Quality Manager','HOD','Plant Head']
    reports=['Daily and monthly rejections','Management workbook and PDF','HOLD and ageing','Month-end adjustments','DPR reconciliation']
    review_sheet(book,'Access review','04    /    Proposed reporting access',
        'Record the permitted scope and any download restrictions separately for each role. Leave undecided items blank. This workbook does not grant access.',
        ['Role','Report','Proposed scope','Download rules and exceptions'],[33,40,28,54],
        [[r,t,None,None] for r in roles for t in reports],3,
        ['Own shop','Plant-wide','No access','Other scope','Review'])
    checks=[
        ('Device','Have the programmer verify locked date, time, time zone and correct clock settings. Test with a maker account.'),
        ('S2','After midnight verify the original shift production day and the actual punch timestamp.'),
        ('Detection','Queue a synthetic entry offline. On reconnect verify one booking, retained detection time and separate receipt time.'),
        ('HOLD','Attempt release without rejection. Confirm the cavity as Section Incharge. Have the maker book once and check the confirmation time.'),
        ('HOLD limits','Check reused tags, a missed shift and the one-day boundary. Record unresolved cases without overriding the hold.'),
        ('Schedule','Test valid, missing and inactive assignments. Confirm station and shift warnings and that unscheduled combinations cannot be submitted.'),
        ('Trace','Check mandatory casting date, shift and cavity on all five stages. Check an older entry separately.'),
        ('Month-end','Check HOD-only approval on days one and two and final refusal on day three. Include an independent approver.'),
        ('Offline month-end','Send an eligible last-shift rejection on day one. Verify the original date, regular review and no duplicate. Record sealed-shift exceptions separately.'),
        ('Rates','Compare 200 gross, 4 setting and 6 MR with 196 actual, 190 MR balance and 3.06%. Check zero, missing and contradictory production.'),
        ('Cavity','Match the casting denominator by model and cavity. Confirm the time period before relying on downstream percentages.'),
        ('Access','Compare authorised roles and shop boundaries with approved decisions. Verify exported files separately.')]
    review_sheet(book,'Trial evidence','05    /    Supervised trial evidence',
        'For a separately authorised, isolated synthetic trial only. Leave these rows blank during browser review. Do not enter names or actual plant data.',
        ['Check','What to verify','Observed result','Notes or evidence reference'],[24,68,23,40],
        [[k,v,None,None] for k,v in checks],3,['Pass','Fail','Blocked','Not run'],height=62)
    rules = [
        ('GDC','Cell, machine, model and cavity','Check daily ownership and effective date. Confirm exceptions to the normal trace flow for Warm-Up.'),
        ('PO','Casting production','Confirm which casting machine supplies each PO machine, and whether the maker chooses a machine on rejection.'),
        ('MC','Gross less setting once','Confirm how to handle a setting wheel on a machine with zero or missing production. Keep MR and CRAM separate.'),
        ('PT','Machining production','Specify gross or actual for non-cavity rates. Confirm the machine mapping and the rejection machine step.'),
        ('FI','Machining production','Specify gross or actual for non-cavity rates. Confirm the machine mapping and the rejection machine step.'),
        ('Cavity','Casting production by model and cavity','Confirm selected reporting period or original casting date and shift. Provide the stage calculation sheet separately.'),
        ('No output','Reject stays on detection day','Specify how to show the effect on the next producing day without counting twice, including a month change.'),
        ('DPR','Existing format retained','Supply revised blank headings separately. Identify any additional totals needed.')]
    review_sheet(book,'Rate and DPR review','06    /    Production, rates and DPR',
        'The proposed review basis is for discussion. Supply actual links and blank source layouts separately through the approved channel.',
        ['Area','Review basis','Point to confirm','Response','Rule or reference'],[14,29,56,22,35],
        [[area,basis,ask,None,None] for area,basis,ask in rules],4,
        ['Confirmed','Change needed','See attachment','Pending'],height=73)
