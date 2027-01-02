"""R135 read-only production export consumer. Never posts register counts.
Complete period exports, one authorised counter per machine. Standard library only.
"""
import argparse
import datetime as dt
import hashlib
import html
import json
import os
from pathlib import Path
import sqlite3
import tempfile

from andon_snapshot import clock

UTC = dt.timezone.utc
IST = dt.timezone(dt.timedelta(hours=5, minutes=30))


class Review(ValueError):
    """This machine must be reconciled before it can offer assistance."""


def check(condition, reason):
    if not condition:
        raise Review(reason)


def timestamp(value):
    t = dt.datetime.fromisoformat(value)
    check(t.utcoffset() is not None, 'No time zone')
    return t.astimezone(UTC)


def quantity(n):
    check(type(n) is int and 0 <= n <= 99999, 'Missing or invalid quantity')
    return n


def identifier(n):
    check(type(n) is int and n > 0, 'Invalid identifier')
    return n


def label(value):
    check(isinstance(value, str) and 0 < len(value) <= 80 and value.strip() == value,
          'Invalid reference')
    return value


def canonical(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, allow_nan=False, separators=(',', ':'))


def digest(value):
    return hashlib.sha256(canonical(value).encode()).hexdigest()


def one(rows, reason):
    check(len(rows) == 1, reason)
    return rows[0]


def production(run, source, start, end):
    """Event IDs deduplicate retransmission. A shift snapshot is never added to a delta."""
    if source in ('Monitor','V15'):
        check(run.get('eventsComplete') is True, 'Incomplete event history')
    events = {}
    for event in run.get('events', []):
        key = label(event['id'])
        check(events.setdefault(key, event) == event, 'Conflicting event')
        check(start <= timestamp(event['from']) <= timestamp(event['at']) <= end,
              'Interval crosses setup or shift')
    field = 'ProductionQuantity' if source == 'Monitor' else 'Actual'
    if source in ('Monitor','V15'):
        last = start
        total = quantity(run['opening']) if source == 'V15' else 0
        for e in sorted(events.values(), key=lambda x:timestamp(x['at'])):
            check(timestamp(e['from']) >= last, 'Overlapping increments')
            last = timestamp(e['at'])
            total += quantity(e[field])
        check(total == quantity(run['total']), 'Baseline or delta mismatch')
    else:
        check(not events, 'Expected a shift counter')
        total = quantity(run['CurrentCount'])
    check(total or run.get('zeroConfirmed') is True, 'Zero not confirmed')
    return total, events


def source_key(row):
    if isinstance(row,dict) and all(isinstance(row.get(k),str) and row[k].strip() for k in ('source','code')):
        return row['source'],row['code']
    return None


def evaluate(doc, config, rows, now, period, day, shift, historical):
    start, stop = period
    machine = identifier(config['machineId'])
    source = config['source']
    check(source in ('Monitor','V15','LTM','VMC'), 'Unknown source')
    gdc = source in ('Monitor','V15')
    row = one(rows, 'Missing or duplicate machine')
    check(row['version'] == label(config['version']), 'Source version changed')
    check(config['basis'] == 'gross-wheels' and config['exclusive'] is True,
          'Unconfirmed basis or overlapping operations')
    check(row['day'] == day and row['shift'] == shift, 'Wrong shift')
    seen = timestamp(row['observed'])
    check(start <= seen <= timestamp(doc['received']) <= now and
          (seen <= stop if historical else seen < stop), 'Clock or period mismatch')
    check(row['status']=='online' and row.get('anomalies')==[], 'Offline, frozen, reset or gap')
    stale = (stop if historical else now)-seen > dt.timedelta(minutes=5)
    check(historical or not stale, 'Stale')
    check(all(dt.date.fromisoformat(config[k]).isoformat()==config[k] for k in ('from','until')) and config['from'] <= day <= config['until'], 'Mapping expired')
    if gdc:
        check(label(row['cell'])==label(config['cell']), 'Cell mismatch')
    runs = row['runs']
    check(isinstance(runs,list) and runs, 'No run')
    history, event_ids = [], set()
    cursor = start
    for i, run in enumerate(runs):
        left, right = timestamp(run['start']), timestamp(run['end'])
        check(cursor == left and left < stop and left <= right <= seen, 'Gap or overlapping runs')
        cursor = right
        check(run['verified'] is True, 'Setup unverified')
        count, events = production(run, source, left, right)
        check(not event_ids.intersection(events), 'Event reused')
        event_ids.update(events)
        if len(runs)>1:
            check(quantity(run['closingCounter'])-quantity(run['openingCounter'])==count,
                  'Changeover quantity uncertain')
            if i:
                check(runs[i-1]['closingCounter']==run['openingCounter'], 'Counter discontinuity')
        check(label(run['id']) not in [h['run'] for h in history], 'Duplicate run')
        setup=run['setup']
        check(setup['day']==day and setup['shift']==(shift if config['mode']=='shift' else None),
              'Missing exact assignment')
        history.append(dict(run=run['id'],start=run['start'],end=run['end'],count=count,
                            model=label(setup['part']),cavity=setup.get('cavity'),tool=setup.get('tool'),
                            opening=run.get('openingCounter'),closing=run.get('closingCounter')))
    check(cursor==seen,'Incomplete run')
    check(sum(h['count'] for h in history)==quantity(row['shiftTotal']), 'Shift total mismatch')
    details = dict(history=history, actual=row['shiftTotal'], observed=row['observed'])
    if stale:
        return details | dict(status='Stale',incomplete=True)
    if len(runs)>1:
        return details | dict(status='Changeover – reconcile individual runs')
    run=runs[0]
    setup=run['setup']
    # Daily targets are assignment hints only. Quantity must still have a real shift.
    mode = config['mode']
    check(mode in ('day','shift'), 'Invalid assignment mode')
    part=label(setup['part'])
    cavity=label(setup['cavity']) if gdc else None
    check(gdc or setup.get('cavity') is None, 'Machining cannot infer casting cavity')
    mapping=one([p for p in config['pairs'] if p['part']==part and p.get('cavity')==cavity and
                 p['active'] is True], 'Unknown, inactive or ambiguous pair')
    model=identifier(mapping['modelId'])
    die=identifier(mapping['dieId']) if gdc else None
    tool=setup.get('tool')
    if tool is not None:
        tools=mapping.get('tools')
        check(gdc and type(tools) is list and all(label(t) for t in tools)
              and len(set(tools))==len(tools) and label(tool) in tools, 'Physical die not verified')
    details.update(part=part,cavity=cavity,tool=tool,revision=label(config['revision']),modelId=model,
                   dieId=die,cell=config.get('cell') if gdc else None)
    if gdc:
        allocations=[a for a in doc['allocations'] if a['machineId']==machine and a['day']==day]
        if len(allocations)!=1:
            return details | dict(status='Check allocation – no cavity split')
        if any(allocations[0][k]!=details[k] for k in ('cell','modelId','dieId')):
            return details | dict(status='Allocation conflict')
    identity=digest([source,config,run['id'],run['start'],setup,row['version']] +
                    ([run['opening']] if source=='V15' else []))
    details['observation']=dict(run=identity,at=row['observed'],actual=row['shiftTotal'])
    if not row['shiftTotal']:
        return details | dict(status='Confirmed zero – review')
    signal=dict(machineId=machine,modelId=model,actual=row['shiftTotal'],day=day,shift=shift,
                cell=details['cell'],dieId=die,source='GDC' if gdc else source,at=row['observed'],
                customer=mapping.get('customer'),run=identity,physicalTool=tool,
                mappingRevision=config['revision'],origin=source)
    return details | dict(status='Ready for confirmation',signal=signal)


def reconcile(doc, now, *, historical=False, invalid=()):
    check(type(doc['schema']) is int and doc['schema']==1 and doc['synthetic'] is True, 'Synthetic rehearsal only')
    day,shift=(doc['day'],doc['shift']) if historical else clock(now.isoformat())
    check(shift in ('S1','S2') and dt.date.fromisoformat(day).isoformat()==day,'Invalid period')
    check((doc['day'],doc['shift'])==(day,shift),'Inactive production period')
    first=dt.datetime.fromisoformat(day).replace(tzinfo=IST,hour=6 if shift=='S1' else 18)
    period=(first,first+dt.timedelta(hours=12))
    if historical:
        check(period[1]<=now,'Shift still open')
        received=timestamp(doc['received'])
        check(received<=now,'Future export')
    # Empty JSON objects iterate like empty lists and could hide all bookings.
    for field in ('inventory','machines','approved','allocations','pending'):
        if field!='pending' or field in doc:
            check(isinstance(doc.get(field),list),'Invalid '+field+' list')
    configs=doc['inventory']
    check(configs and all(type(a['machineId']) is int for a in configs),'Missing inventory')
    keys=[(x['source'],x['code']) for x in configs]
    check(len(keys)==len(set(keys)), 'Duplicated source identity')
    check(len({a['machineId'] for a in configs})==len(configs),'Competing machine feeds')
    check(all(source_key(c) for c in configs),'Invalid mapping identity')
    check(all(source_key(r) is None or source_key(r) in keys for r in doc['machines']), 'Unmapped source')
    check(all(identifier(c['machineId']) in [a['machineId'] for a in configs] for c in doc['approved']),
          'Unmapped register machine')
    check(all(identifier(p['machineId']) in {cfg['machineId'] for cfg in configs}
              for p in doc.get('pending',[])), 'Unmapped pending machine')
    output=[]
    check(len({(a['source'],a.get('externalId',a['code'])) for a in configs})==len(configs),
          'Overlapping counter identities')
    for cfg in configs:
        mid=identifier(cfg['machineId'])
        item=dict(machineId=mid,source=cfg['source'],code=label(cfg['code']))
        pending=[]
        rows=[r for r in doc['machines'] if source_key(r)==(cfg['source'],cfg['code'])]
        try:
            check((cfg['source'],cfg['code']) not in invalid,'Invalid numeric reading')
            approved=[a for a in doc['approved'] if a['machineId']==mid]
            pending=[x for x in doc.get('pending',[]) if x['machineId']==mid]
            if approved:
                a=one(approved,'Conflicting approved counts')
                check(a['day']==day and a['shift']==shift and a['approved'] is True,'Check register scope')
                n=quantity(a['produced'])
                item['register']=n
            if pending:
                unapproved=one(pending,'Check pending counts')
                check((unapproved['day'],unapproved['shift'])==(day,shift),'Check pending scope')
                item['pending']=quantity(unapproved['produced'])
            item.update(evaluate(doc,cfg,rows,now,period,day,shift,historical))
            if approved and 'actual' in item and not item.get('incomplete'):
                check('observation' in item and all(item[k]==a.get(k) for k in ('modelId','dieId','cell')),
                      'Check register dimensions')
                item.update(variance=n-item['actual'],status='Matched' if n==item['actual'] else 'Difference')
                item.pop('signal',None)
        except (Review,KeyError,TypeError,ValueError,OverflowError) as e:
            item.pop('signal',None)
            item['status']=str(e) if isinstance(e,Review) else 'Malformed source'
        if historical or pending:
            item.pop('signal',None)
            if item['status']=='Ready for confirmation' or (pending and item['status']=='Matched'):
                item['status']='Pending review' if pending else 'Closed shift'
        output.append(item)
    return output


def board(doc, output):
    esc=lambda v: html.escape(str(v)) if v is not None else '—'
    def row(r):
        fields = ['code','source','part','cell','tool','cavity','actual','register','pending','variance','observed','revision','status']
        r=dict(r)
        if r.get('observed'):
            r['observed']=timestamp(r['observed']).astimezone(IST).strftime('%d %b %Y %H:%M:%S IST')
        r['status']+=' · '+{'Matched':'मिलान सही','Difference':'अंतर','Stale':'पुराना डेटा','Ready for confirmation':'पुष्टि के लिए तैयार','Closed shift':'बंद पाली','Pending review':'जाँच लंबित','Counter under review':'काउंटर जाँचें','Approval missing – review':'स्वीकृति जाँचें','Allocation conflict':'आवंटन में अंतर'}.get(r['status'],'जाँच आवश्यक')
        if r.get('incomplete'):
            r['status']+=' · total may be incomplete · कुल संख्या अधूरी हो सकती है'
        body=''.join('<td>'+esc(r.get(k))+'</td>' for k in fields)
        history=''.join('<li>'+esc(' · '.join(str(x) for x in (h['run'],h['model'],h['cavity'],h['tool'],
                                                    h['start'],h['end'],h['count']) if x is not None))+'</li>'
                        for h in r.get('history',[]))
        return '<tr><th scope="row">'+esc(r['machineId'])+'</th>'+body+'</tr>'+(
            '<tr><td colspan="14"><details><summary>Run history · रन विवरण</summary><ul>'+history+
            '</ul></details></td></tr>' if history else '')
    headers=['ID','Machine · मशीन','Source · स्रोत','Model · मॉडल','Cell · सेल','Physical die · डाई','Cavity · कैविटी',
             'Gross · कुल','Approved · स्वीकृत','Pending · लंबित','Difference · अंतर','Reading · समय','Mapping · मैपिंग','Status · स्थिति']
    warning=('<p>An unreadable record was left out. · एक अपठनीय रिकॉर्ड छोड़ दिया गया है।</p>'
             if any(source_key(m) is None for m in doc['machines']) else '')
    return '''<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
<title>Production review</title><style>
body{font:16px/1.5 system-ui;color:#112b3d;margin:3%}h1{font-size:1.65rem}
section{overflow:auto}table{border-collapse:collapse;width:100%}td,th{text-align:left;padding:.65rem;border-bottom:1px solid #bdd3dc}
thead{background:#074857;color:white}td:last-child{font-weight:600}summary{cursor:pointer;color:#035c63}
@media print{@page{size:A4 landscape}body{margin:0;font-size:8pt}section{overflow:visible}td,th{padding:3px;overflow-wrap:anywhere}}
</style><h1>Production review · उत्पादन मिलान</h1>
<p>Synthetic rehearsal only. Read-only export. Assignments are suggestions. A dash means unavailable.
Difference = approved minus dashboard. Only approved quantities are included in the comparison. No count is posted here.</p>
<p lang="hi">केवल अभ्यास। डैश का अर्थ है जानकारी उपलब्ध नहीं है। अंतर = स्वीकृत संख्या − डैशबोर्ड संख्या। तुलना में केवल स्वीकृत मात्राएँ शामिल हैं।</p>''' + warning + '''
<section aria-label="Production reconciliation" tabindex="0"><table><caption>''' + esc(doc['day'])+' · '+esc(doc['shift'])+' · '+esc(timestamp(doc['received']).astimezone(IST).strftime('%d %b %Y %H:%M:%S IST'))+(
        '</caption><thead><tr>'+''.join('<th scope="col">'+v+'</th>' for v in headers)+'</tr></thead><tbody>'+
        ''.join(map(row,output))+'</tbody></table></section></html>')


def atomic(path, text):
    with tempfile.NamedTemporaryFile('w', encoding='utf-8', dir=path.parent, delete=False) as f:
        f.write(text)
        f.flush()
        os.fsync(f.fileno())
    if path.exists() and os.name=='posix':
        stat=path.stat()
        if os.stat(f.name).st_gid!=stat.st_gid:
            os.chown(f.name,-1,stat.st_gid)
        os.chmod(f.name,0o600 | (stat.st_mode & 0o040))
    os.replace(f.name,path)


def invalidate(folder):
    atomic(folder/'preview.json','[]')
    atomic(folder/'review.html','<p>Review unavailable · मिलान उपलब्ध नहीं है</p>')


def publish(doc, folder, now):
    """One writer transaction. Replay produces the same result after a crash."""
    folder.mkdir(mode=0o700, parents=True,exist_ok=True)
    journal=folder/'observations.sqlite'
    journal.touch(mode=0o600,exist_ok=True)
    if os.name=='posix':
        journal.chmod(0o600)
    db=sqlite3.connect(journal)
    try:
        db.execute('CREATE TABLE IF NOT EXISTS revisions(seq INTEGER PRIMARY KEY, body TEXT, result TEXT)')
        db.execute('CREATE TABLE IF NOT EXISTS latest(machine INTEGER,day TEXT,shift TEXT,at TEXT,qty INTEGER,run TEXT,blocked INTEGER,PRIMARY KEY(machine,day,shift))')
        db.execute('CREATE TABLE IF NOT EXISTS ledger(machine INTEGER,day TEXT,shift TEXT,events TEXT,approved INTEGER,PRIMARY KEY(machine,day,shift))')
        db.execute('BEGIN IMMEDIATE')
        db.execute('CREATE TABLE IF NOT EXISTS protected(machine INTEGER,day TEXT,shift TEXT,approved INTEGER,reset INTEGER,PRIMARY KEY(machine,day,shift))')
        db.execute('CREATE TABLE IF NOT EXISTS paused(machine INTEGER,day TEXT,shift TEXT,peak INTEGER,PRIMARY KEY(machine,day,shift))')
        db.execute('CREATE TABLE IF NOT EXISTS watermark(seq INTEGER PRIMARY KEY)')
        # Read under the same writer lock as invalidation. A broken export
        # cannot leave old offers visible or clear a newer concurrent write.
        try:
            if isinstance(doc,Path):
                doc=json.loads(doc.read_text(encoding='utf-8-sig'),object_pairs_hook=unique)
            seq=identifier(doc['sequence'])
            invalid=set()
            # Keep invalid numeric observations local to their machine. Store a
            # distinct replay fingerprint, never emit non-finite values to JSON.
            try:
                body=canonical(doc)
            except ValueError:
                envelope={k:v for k,v in doc.items() if k!='machines'}
                canonical(envelope)
                machines=[]
                for m in doc['machines']:
                    try:
                        canonical(m)
                    except ValueError:
                        key=source_key(m)
                        if key:
                            invalid.add(key)
                            m=dict(source=key[0],code=key[1],status=m.get('status'),
                                   day=m.get('day'),shift=m.get('shift'))
                        else:
                            m=None
                    machines.append(m)
                fingerprint=hashlib.sha256(json.dumps(doc,sort_keys=True).encode()).hexdigest()
                doc=dict(envelope,machines=machines)
                body=canonical(dict(received=doc['received'],invalidReading=fingerprint))
        except (ValueError,KeyError,TypeError,OSError):
            invalidate(folder)
            raise
        previous=db.execute('SELECT seq,body,result FROM revisions ORDER BY seq DESC LIMIT 1').fetchone()
        if previous:
            check(seq>previous[0] or (seq==previous[0] and previous[1]==body),'Conflicting or older export')
        high=db.execute('SELECT MAX(seq) FROM watermark').fetchone()[0]
        check(high is None or seq>=high,'Superseded')
        # Persist a barrier even if parsing or validation of this revision fails.
        invalidate(folder)
        db.execute('INSERT OR IGNORE INTO watermark VALUES(?)',(seq,))
        db.commit()
        db.execute('BEGIN IMMEDIATE')
        check(db.execute('SELECT MAX(seq) FROM watermark').fetchone()[0]==seq,'Superseded')
        previous=db.execute('SELECT seq,body,result FROM revisions ORDER BY seq DESC LIMIT 1').fetchone()
        if previous and previous[0]==seq:
            check(previous[1]==body,'Conflicting export')
        output=reconcile(doc,now,invalid=invalid)
        if previous and previous[0]==seq:
            # Never turn a previously disputed snapshot into a new suggestion by replay.
            old=json.loads(previous[2])
            for a,b in zip(old,output,strict=True):
                if b['status']!='Stale':
                    b.clear()
                    b.update(a)
                elif 'register' in a:
                    b['register']=a['register']
        else:
            if previous:
                # R139 stored only a fingerprint for invalid numbers. That marker
                # has no recoverable clock. Use the last timestamp still on file.
                for stored, in db.execute('SELECT body FROM revisions ORDER BY seq DESC'):
                    prior_doc=json.loads(stored)
                    if isinstance(prior_doc,list) and prior_doc[:1]==['invalid reading']:
                        continue
                    check(timestamp(doc['received'])>=timestamp(prior_doc['received']),'Export clock reversed')
                    break
            for item in output:
                key=(item['machineId'],doc['day'],doc['shift'])
                prior=db.execute('SELECT approved,reset FROM protected WHERE machine=? AND day=? AND shift=?',key).fetchone() or (None,0)
                records=[m for m in doc['machines'] if source_key(m)==(item['source'],item['code'])]
                anomaly=any(m.get('anomalies') for m in records)
                old=db.execute('SELECT at,qty,run,blocked FROM latest WHERE machine=? AND day=? AND shift=?',key).fetchone() if previous else None
                # Paused readings are never suggestions, but a falling shift total
                # is still evidence of a reset. Keep the block across restarts.
                paused=db.execute('SELECT peak FROM paused WHERE machine=? AND day=? AND shift=?',key).fetchone()
                peak=max(old[1] if old else 0,paused[0] if paused else 0)
                paused_values=[m.get('shiftTotal') for m in records if m.get('status')!='online'
                               and (m.get('day'),m.get('shift'))==key[1:]]
                totals=[n for n in paused_values if type(n) is int and 0<=n<=99999]
                unknown=len(totals)!=len(paused_values)
                drop=any(n<peak for n in totals) or bool(paused and 'observation' in item
                                                        and item['actual']<paused[0])
                if totals:
                    db.execute('INSERT OR REPLACE INTO paused VALUES(?,?,?,?)',key+(max(peak,max(totals)),))
                reset=int(bool(prior[1] or anomaly or drop or unknown))
                db.execute('INSERT OR REPLACE INTO protected VALUES(?,?,?,?,?)',key+(item.get('register',prior[0]),reset))
                if reset or (prior[0] is not None and 'register' not in item):
                    if prior[0] is not None:
                        item.setdefault('register',prior[0])
                    item.pop('signal',None)
                    item.pop('variance',None)
                    item['status']='Counter under review' if reset else 'Approval missing – review'
                if 'observation' not in item:
                    if 'history' in item and len(item['history'])>1:
                        db.execute('INSERT OR REPLACE INTO latest VALUES(?,?,?,?,?,?,?)',
                                   (item['machineId'],doc['day'],doc['shift'],item['observed'],item['actual'],'multiple',1))
                    continue
                s=item['observation']
                key=(item['machineId'],doc['day'],doc['shift'])
                last=db.execute('SELECT events,approved FROM ledger WHERE machine=? AND day=? AND shift=?',key).fetchone()
                source=one(records, 'Missing source')
                ids={e['id']:digest(e) for e in source['runs'][0].get('events',[])}
                disputed=last and (any(ids.get(k)!=v for k,v in json.loads(last[0]).items())
                                   or (last[1] and 'register' not in item))
                db.execute('INSERT OR REPLACE INTO ledger VALUES(?,?,?,?,?)',key+(canonical(ids),int('register' in item)))
                if disputed or old and (old[3] or s['run']!=old[2] or s['actual']<old[1] or timestamp(s['at'])<timestamp(old[0])
                            or (s['actual']!=old[1] and timestamp(s['at'])==timestamp(old[0]))):
                    item.pop('signal',None)
                    item['status']='Changed setup, counter or timestamp – review shift'
                    item.pop('variance',None)

                db.execute('INSERT OR REPLACE INTO latest VALUES(?,?,?,?,?,?,?)',
                           (item['machineId'],doc['day'],doc['shift'],s['at'],s['actual'],s['run'],int(item['status'].startswith('Changed setup'))))
            db.execute('INSERT INTO revisions VALUES(?,?,?)',(seq,body,canonical(output)))
        signals=[x['signal'] for x in output if 'signal' in x]
        serialized=canonical(signals)
        check(len(serialized.encode())<=1048576,'Preview too large')
        # Invalidate the old suggestions before committing a replacement. An interrupted
        # publication is recoverable by replay and cannot leave an obsolete run eligible.
        atomic(folder/'preview.json','[]')
        db.commit()
        # Only publish the latest durable revision, even when two collectors finish out of order.
        db.execute('BEGIN IMMEDIATE')
        check(db.execute('SELECT MAX(seq) FROM watermark').fetchone()[0]==seq,'Superseded')
        atomic(folder/'review.html',board(doc,output))
        atomic(folder/'preview.json',serialized)
        db.commit()
        return output
    finally:
        db.close()


def unique(pairs):
    obj=dict(pairs)
    check(len(obj)==len(pairs),'Duplicate JSON field')
    return obj


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--closed',action='store_true',help='Comparison only, never publishes suggestions')
    parser.add_argument('export',type=Path)
    parser.add_argument('directory',type=Path)
    args=parser.parse_args()
    check(args.export.resolve().parent!=args.directory.resolve(),'Keep source separate from review outputs')
    try:
        if args.closed:
            data=json.loads(args.export.read_text(encoding='utf-8-sig'),object_pairs_hook=unique)
            result=reconcile(data,dt.datetime.now(UTC),historical=True)
            args.directory.mkdir(parents=True,exist_ok=True)
            atomic(args.directory/'closed.html',board(data,result))
        else:
            result=publish(args.export,args.directory,dt.datetime.now(UTC))
    except (ValueError,KeyError,TypeError,OverflowError,sqlite3.Error,OSError) as ex:
        raise SystemExit(str(ex) if isinstance(ex,Review) else 'Export unavailable or malformed. Check inputs.') from None
    print(len(result),'machines reviewed,',sum('signal' in r for r in result),'eligible suggestions')
