// R127, after the independent review: a table that the screen draws only on request must never reach the short print as headings without rows.
//   node r127-long.cjs REPORT.json      REPORT.json: a management report; one of its tables is made long here. Offline, synthetic.
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict'), { chromium } = require('playwright');
const root = path.resolve(__dirname, '../../../src/Quality.Api/wwwroot'), base = 'http://127.0.0.1:5197';
const report = JSON.parse(fs.readFileSync(process.argv[2], 'utf8')), name = 'Cavity rejection by defect', rows = 640;
const table = report.tables.flatMap(t => t.breakdown).find(t => t.name === name); assert(table && table.rows.length);
table.rows = Array.from({ length: rows }, (_, i) => table.rows[i % table.rows.length]);
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const page = await browser.newPage(), types = { '.js': 'text/javascript', '.css': 'text/css', '.html': 'text/html' };
    await page.route('**/*', r => {
      const p = new URL(r.request().url()).pathname, f = path.join(root, p.endsWith('/') ? p + 'index.html' : p);
      if (!fs.existsSync(f)) return r.fulfill({ status: 404, body: '' });
      let body = fs.readFileSync(f);   // the screen's own code, with its report function reachable
      if (/register(\.bundle)?\.js$/.test(f)) { const s = body.toString(), i = s.lastIndexOf('})();'); body = s.slice(0, i) + ';window.managementPanel=managementPanel;\n' + s.slice(i); }
      return r.fulfill({ body, contentType: types[path.extname(f)] || 'application/octet-stream' });
    });
    await page.goto(base + '/register/'); await page.waitForFunction(() => window.managementPanel);
    const seen = await page.evaluate(({ report, name }) => {
      const panel = managementPanel(report), out = {}; document.body.append(panel);
      for (const [key, label] of [['summary', 'Print summary'], ['complete', 'Print or save PDF']]) {
        window.print = () => {
          const c = document.querySelector('.mgPrint'), all = [...c.querySelectorAll('table')];
          out[key] = { empty: all.filter(t => !t.tBodies[0].rows.length).map(t => t.getAttribute('aria-label')), rows: all.find(t => t.getAttribute('aria-label') === name)?.tBodies[0].rows.length ?? null, says: [...c.querySelectorAll('p')].some(p => p.textContent.startsWith('640 rows')) };
        };
        [...panel.querySelectorAll('button')].find(b => b.textContent === label).click();
      }
      return out;
    }, { report, name });
    assert.deepEqual(seen, { summary: { empty: [], rows: null, says: true }, complete: { empty: [], rows, says: false } });
    console.log(`PASS a table of ${rows} rows: the short print names it, the complete print has every row`);
  } finally { await browser.close(); }
})().catch(e => { console.error('FAIL', e.message); process.exitCode = 1; });
