"""Append review-only controls to the private feedback workbook in memory."""
from collections import Counter
from openpyxl.worksheet.datavalidation import DataValidation

def add_controls(table, choices):
    def pick(s, col, options):
        rule=DataValidation(type='list', formula1='"'+options+'"', allow_blank=True)
        rule.showErrorMessage=True
        s.add_data_validation(rule)
        rule.add(f'{col}5:{col}{s.max_row}')
    if {r[0] for r in choices}!={'GDC','MC','PO','PT','FI'}:
        raise ValueError('Check the five stations')
    groups=Counter((st,g,str(name).strip().casefold()) for st,g,n,name,kind in choices)
    rows=[]
    for st,g,n,name,kind in choices:
        flag='Duplicate' if groups[st,g,str(name).strip().casefold()]>1 else kind
        rows.append([st,g,n,name,flag,'',''])
    rows.extend([st,'Addition',None,None,'Proposed','',''] for st in ('GDC','PO','MC','PT','FI'))
    sheet=table('Catalogue review','06   /   Defect and rework review',
        'Check the order within each group, wording and Hindi. FI uses PT examples. Propose missing items on the last five lines.',
        ['Stage','Group or operation','Order','Browser choice','Source','Decision','Correct text, order or reason'],
        [11,26,10,33,17,17,40],rows,(6,7),46)
    pick(sheet,'F','Accept,Change,Remove,Add,Need source')
    roles=['Shop Quality Manager','Plant Quality Manager','HOD','Plant Head']
    reports=['Shop summary','Plant summary','Adjustment detail','DPR','HOLD register','Allocation history']
    rolesheet=table('Access decisions','07   /   Report access',
        'Proposed permissions only. Leave undecided rights blank. Document any shop limit and the business reason.',
        ['Designation','Report','Scope','View','Export','Print','Reason or restriction'],
        [27,26,18,12,13,12,41],[[r,k,'','','','',''] for r in roles for k in reports],(3,4,5,6,7),44)
    pick(rolesheet,'C','Own shop,Plant,None,Pending')
    for col in 'DEF':pick(rolesheet,col,'Yes,No,Pending')
    tests=[
        ('Browser','Extract the files. Open the HTML without a server. Check downloads, language switch and Reset.'),
        ('Device controls','Confirm that only the programmer can change date, time and zone. Compare the device with IST.'),
        ('Traceability','Check S1 and S2 after midnight. Capture at Save and retain the detection time on correction.'),
        ('Allocation','Before the update, verify that a missing assignment is flagged. Refresh after authorised publication.'),
        ('HOLD','Confirm a cavity, book once as maker and approve. Verify closure before tag reuse.'),
        ('HOLD delay','Check a late or offline HOLD. Escalate without release, duplicate booking or changing the detection time.'),
        ('Delivery','Disconnect, queue, reconnect and retry. Verify one receipt. Check another tab before Close.'),
        ('Recovery','Check draft recovery, uncertain Start, lost Close reply and form cancellation.'),
        ('Reporting','Check gross 200, setting 4, MR 6, actual 196 and 3.06%. Trace a deduction error to its booking.'),
        ('Access','Exercise authorised and refused report downloads. Check the scope of every role.'),
        ('Display','Check all five stages, both languages, focus, selected defect contrast and touch targets.'),
        ('Morning coverage','Try a partial list and a restore with a missing machine. Check affected shifts. Confirm that refresh recovers after publication.'),
        ('Shift boundary','Place a HOLD in S1 and confirm in S2. Check the confirmation time. Simulate a lost approval reply and verify only one closure.'),
        ('Late delivery','Replay after shift closure. Verify the original detection day and a single booking. Check final lock and missing attendance separately.'),
        ('Approval','Check pending decisions on days 1 and 2 with HOD and other roles. Verify refusal at the production-day boundary on day 3.'),
        ('Permissions','Compare direct and cover access with the signed matrix. Test report view and export separately for each designation.'),
        ('Exceptions','Check two gross, one setting and two MR. Confirm 200% and trace the three punches without changing the posted quantities.'),
        ('Acceptance','Record build, device class and remaining issues without personal details. Obtain separate approval.')]
    device=table('Device acceptance','08   /   Supervised synthetic checks',
        'For a separately authorised test on a signed tablet. The browser demo cannot certify connected tests. No live data.',
        ['Area','Check','Result','Evidence reference or remaining issue'],[24,77,19,38],
        [[a,b,'',''] for a,b in tests],(3,4),68)
    pick(device,'C','Pass,Fail,Blocked,Not run')

def link_coverage(table):
    # Structural counts are deliberately separate from approval or eligibility.
    sheet=table('Coverage','Machine links   /   Structural counts only',
        'Counts include duplicate rows. Review each link and run the independent validator before sign-off. This workbook cannot authorise a rate.',
        ['Stage','Source','Roster rows','Link rows','Expected source rows','Check'],[14,14,18,18,28,29],
        [[stage,source,f'=COUNTIF(Roster!A2:A5000,"{stage}")',
          f"=COUNTIF('Machine links'!A2:A5000,A{i})",
          f"=COUNTIFS('Machine links'!A2:A5000,A{i},'Machine links'!C2:C5000,B{i})",
          f'=IF(C{i}=0,"Roster needed",IF(OR(D{i}<>C{i},E{i}<>D{i}),"Check counts","Validate codes"))']
         for i,(stage,source) in enumerate([('PO','GDC'),('PT','MC'),('FI','MC')],5)],h=45)
    for row in sheet.iter_rows(min_row=5,min_col=3):
        for c in row:
            c.data_type='f'
    return sheet
