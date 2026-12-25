// A measurement, not a check: how long the browser takes to show the monthly management report when its lists are as long as with a full month.
//   node render_time.cjs WWWROOT REPORT.json [ROWS=14000] [TIMES=10]      WWWROOT: src/Quality.Api/wwwroot of the release to measure
// Synthetic. The lists of REPORT.json are repeated until each long one has ROWS rows. The answer comes from memory: no server and no network.
const fs = require('node:fs'), path = require('node:path'), { chromium } = require('playwright');
const root = path.resolve(process.argv[2]), report = JSON.parse(fs.readFileSync(process.argv[3], 'utf8')), ROWS = Number(process.argv[4] || 14000), TIMES = Number(process.argv[5] || 10), origin = 'http://127.0.0.1:5197', day = '2036-09-29';
report.stamp = 'a'; const kept = t => t.rows.length <= 300 || t.name === 'MR detail';
for (const t of report.tables) for (const b of t.breakdown || []) if (!kept(b)) { const one = b.rows; b.rows = Array.from({ length: ROWS }, (_, i) => one[i % one.length]); }
const short = { ...report, tables: report.tables.map(t => ({ ...t, breakdown: (t.breakdown || []).map(b => kept(b) ? b : { ...b, rows: [], omittedRows: b.rows.length }) })) }, full = JSON.stringify(report), brief = JSON.stringify(short);
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH }), ms = []; let bytes = 0;
  try {
    for (let i = 0; i <= TIMES; i++) {
      const page = await browser.newPage({ serviceWorkers: 'block', viewport: { width: 1280, height: 900 } });
      await page.addInitScript(() => { if (location.protocol !== 'http:') return; sessionStorage.setItem('qr.dashboard.session', JSON.stringify({ userId: 47, token: 'synthetic', role: 'Supervisor', gen: '0' }));
        const fetched = window.fetch; window.fetch = async (...a) => { const r = await fetched(...a); if (String(a[0].url || a[0]).includes('/reports/management')) window.answered = performance.now(); return r; };
        const seen = () => document.querySelector('.mgPanel') ? requestAnimationFrame(() => setTimeout(() => { window.shown = performance.now(); })) : requestAnimationFrame(seen); requestAnimationFrame(seen); });
      await page.route('**/*', async r => {
        const u = new URL(r.request().url()), k = u.pathname, json = j => r.fulfill({ json: j }); if (u.origin !== origin) return r.abort();
        if (/^\/(dashboard|register)\//.test(k)) return r.fulfill({ path: path.join(root, k.endsWith('/') ? k + 'index.html' : k) });
        if (k.endsWith('/register/context')) return json({ calendar: { productionDate: day, currentShift: 'S1', shifts: [{ shiftCode: 'S1' }, { shiftCode: 'S2' }] },
          context: { userId: 47, displayName: 'Synthetic reviewer', registerRole: 'Management', synthetic: true, confirmedRules: true, stations: [], shops: [{ id: 1, code: 'GDC', name: 'Casting' }], alternates: [], people: [] } });
        if (k.endsWith('/reports/management')) { const body = u.searchParams.get('lists') === 'on-demand' ? brief : full; bytes = body.length; return r.fulfill({ contentType: 'application/json', body }); }
        return k.startsWith('/api/register/') ? json(k.endsWith('/me') ? { registerRole: 'Management' } : []) : r.fulfill({ status: 503, json: { message: 'Synthetic' } });
      });
      await page.goto(`${origin}/register/#view=management`); await page.waitForFunction(() => window.shown, null, { timeout: 120000 }); const t = await page.evaluate(() => window.shown - window.answered); if (i) ms.push(Math.round(t)); await page.close();
    }
    ms.sort((a, b) => a - b); console.log(JSON.stringify({ measure: 'management report on the screen, from the answer to the first picture', rows: ROWS, answerBytes: bytes, times: TIMES, medianMs: ms[ms.length >> 1], minMs: ms[0], maxMs: ms.at(-1), samplesMs: ms }));
  } finally { await browser.close(); }
})().catch(e => { console.error(e.message); process.exitCode = 1; });
