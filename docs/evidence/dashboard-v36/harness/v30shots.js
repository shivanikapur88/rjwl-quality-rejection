// v30 evidence screenshots (SYNTHETIC tables), the owner's morning-meeting redesign: the Overview's two charts (#ov-loss), the die card
// in its default "Rejected wheels" view and in the "Rejection rate" view, and the die defect drill-down, at 390 and 1366 px, light and
// dark (dark = the contrast audit's stand-in tokens). Usage: node v30shots.js <harness dir> <page file in harness dir> <out dir>
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path');
const [,, H, page, out] = process.argv; const src = fs.readFileSync(path.join(H, 'v29contrast.js'), 'utf8'); const DARK = src.match(/const DARK = '([^']+)'/)[1];
fs.mkdirSync(out, { recursive: true });
(async () => { const b = await chromium.launch(); const done = [];
  for (const scheme of ['light', 'dark']) for (const w of [390, 1366]) {
    const open = async () => { const p = await b.newPage({ viewport: { width: w, height: 900 }, deviceScaleFactor: 2 }); await p.goto('file://' + path.join(H, page));
      if (scheme === 'dark') await p.addStyleTag({ content: DARK }); await p.waitForTimeout(2300); return p; };
    const snap = async (p, sel, name) => { await (await p.$(sel)).screenshot({ path: path.join(out, `${name}_${w}_${scheme}.png`) }); done.push(`${name}_${w}_${scheme}.png`); };
    let p = await open(); await snap(p, '#ov-loss', 'overview_loss'); await snap(p, '.rj-tabs', 'tabs'); await p.close();
    p = await open(); await p.click('.rj-tab[data-tab="machines"]'); await p.waitForTimeout(400);
    // the tab rail is sticky; in an element screenshot it would cover the card's top, so it is made static for these shots only
    await p.addStyleTag({ content: '.rj-nav { position: static !important; }' }); await p.waitForTimeout(200);
    await snap(p, '#diewise', 'die_wheels');
    await p.click('#dieMode button[data-mode="rate"]'); await p.waitForTimeout(400); await snap(p, '#diewise', 'die_rate');
    await snap(p, '.rj-dieparts', 'die_defects'); await p.close(); }
  console.log(JSON.stringify(done)); await b.close(); })();
