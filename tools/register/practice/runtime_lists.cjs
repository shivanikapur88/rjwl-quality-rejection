// R127. Reads the lists a review page finally offers, after its own scripts have run, from the page itself. Offline.
//   node runtime_lists.cjs PAGE.html LISTS.json      LISTS.json is private when the page is, so it is refused inside a source folder.
const fs = require('node:fs'), path = require('node:path'), crypto = require('node:crypto'), { chromium } = require('playwright');
(async () => {
  const [source, target] = process.argv.slice(2), base = 'http://127.0.0.1:5198/';
  for (let p = fs.realpathSync(path.dirname(target)); ; p = path.dirname(p)) {
    if (fs.existsSync(path.join(p, '.git'))) throw Error('Use an output folder outside Git');
    if (path.dirname(p) === p) break;
  }
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const page = await browser.newPage({ timezoneId: 'Asia/Kolkata' });
    await page.route('**/*', r => r.request().url() === base ? r.fulfill({ path: source, contentType: 'text/html' }) : r.abort());
    await page.context().setOffline(true); await page.goto(base);
    const lists = await page.evaluate(async () => {
      const get = async p => (await fetch('/api/register/' + p)).json();
      const [catalogue, models, base] = await Promise.all([get('catalogue'), get('models'), get('context')]), c = base.context;
      return { models, stations: c.stations.map(s => ({ code: s.code, stage: s.stage, machines: s.machines })), points: c.layout.bookingPoints.map(b => ({ code: b.code, stage: b.stage })),
        catalogue: Object.fromEntries(Object.entries(catalogue).map(([k, v]) => [k, v.map(o => ({ stage: o.stage, category: o.category, operation: o.operation, name: o.name, heading: o.heading || o.name, active: o.isActive !== false,
          remark: !!o.requiresRemark, sheet: o.sourceSheet || '', column: o.sourceColumn || '', key: o.stableKey || '' }))])) };
    });
    lists.sha256 = crypto.createHash('sha256').update(fs.readFileSync(source)).digest('hex');
    fs.writeFileSync(target, JSON.stringify(lists), { flag: 'wx', mode: 0o600 });
  } finally { await browser.close(); }
})().catch(e => { console.error('The lists could not be read:', e.message.split('\n')[0]); process.exitCode = 1; });
