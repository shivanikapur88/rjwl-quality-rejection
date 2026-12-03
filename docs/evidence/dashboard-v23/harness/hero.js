const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); for (const w of [1366, 390]) { const p = await b.newPage({ viewport: { width: w, height: 900 } }); await p.goto(process.argv[2]); await p.waitForTimeout(700);
  await (await p.$('.rj-hero')).screenshot({ path: `${process.argv[3]}/blank_hero_${w}_light.png` }); await p.close(); } await b.close(); })();
