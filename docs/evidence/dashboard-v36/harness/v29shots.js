// v29 evidence screenshots (SYNTHETIC tables): the die card (a normal model; a model with a partly blank "All dies" row) and the
// load warning, at 390 and 1366 px, light and dark (dark = the audit's stand-in tokens). Usage: node v29shots.js <harness dir> <out dir>
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path');
const [,, H, out] = process.argv; const src = fs.readFileSync(path.join(H, 'v29contrast.js'), 'utf8'); const DARK = src.match(/const DARK = '([^']+)'/)[1];
(async () => { const b = await chromium.launch(); const done = [];
  for (const scheme of ['light', 'dark']) for (const w of [390, 1366]) {
    const shot = async (page, model, name) => { const p = await b.newPage({ viewport: { width: w, height: 900 }, deviceScaleFactor: 2 }); await p.goto('file://' + path.join(H, page));
      if (scheme === 'dark') await p.addStyleTag({ content: DARK }); await p.waitForTimeout(2300);
      if (model !== null) { await p.click('.rj-tab[data-tab="machines"]'); await p.waitForTimeout(300); if (model) await p.selectOption('#rj-diemodel', model); await p.waitForTimeout(300);
        await (await p.$('#diewise')).screenshot({ path: path.join(out, `${name}_${w}_${scheme}.png`) }); }
      else await p.screenshot({ path: path.join(out, `${name}_${w}_${scheme}.png`), clip: { x: 0, y: 0, width: w, height: 420 } });
      done.push(`${name}_${w}_${scheme}.png`); await p.close(); };
    await shot('v29_syn.html', '', 'die');
    const bl = await (async () => { const p = await b.newPage(); await p.goto('file://' + path.join(H, 'v29die_blanks.html')); await p.waitForTimeout(800); await p.click('.rj-tab[data-tab="machines"]');
      const o = await p.$$eval('#rj-diemodel option', (os) => os.map((x) => x.value)); await p.close(); return o.find((x) => /KAPPA/.test(x)) || o[0]; })();
    await shot('v29die_blanks.html', bl, 'die_partblank');
    await shot('v29load_noscript.html', null, 'loadwarning'); }
  console.log(JSON.stringify(done)); await b.close(); })();
