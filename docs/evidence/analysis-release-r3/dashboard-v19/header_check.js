const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); const r = [];
  for (const [w, h, dsf] of [[1366, 520, 1], [390, 700, 2]]) for (const scheme of ['light', 'dark']) {
    const p = await b.newPage({ viewport: { width: w, height: h }, deviceScaleFactor: dsf, colorScheme: scheme }); const errs = [];
    p.on('pageerror', (e) => errs.push(e.message)); await p.goto('file://' + __dirname + '/nov3_preview.html'); await p.waitForTimeout(900);
    const box = await (await p.$('.rj-hero')).boundingBox();
    await p.screenshot({ path: `${__dirname}/hero_${w}_${scheme}.png`, clip: { x: 0, y: 0, width: w, height: Math.min(h, box.y + Math.min(box.height, 260)) } });
    r.push({ w, scheme, errs, logo: await p.evaluate(() => { const i = document.querySelector('.rj-logo'); return i && i.complete && i.naturalWidth > 0; }), h1: await p.$eval('.rj-title', (e) => e.textContent), sw: await p.evaluate(() => document.documentElement.scrollWidth) });
    await p.close(); }
  console.log(JSON.stringify(r)); await b.close(); })();
