// R124: every screen of the maker, the Section Incharge, the Quality Manager, the HOD and management, on a connected synthetic register, in
// English and Hindi: no sideways scrolling, clipped button or small touch target at six sizes (one is 200% zoom), WCAG 2.2 A and AA (axe) on a
// phone and a desktop, a visible keyboard focus, no page error, and no English sentence left in Hindi. It reads only; nothing is booked or decided.
// Usage: PRACTICE_AXE=axe.min.js node r124-roles.cjs http://127.0.0.1:PORT [SCREENSHOT_DIR]
const { chromium } = require('playwright'), fs = require('node:fs'), path = require('node:path');
const BASE = process.argv[2], out = process.argv[3], axe = fs.readFileSync(process.env.PRACTICE_AXE, 'utf8'), PW = 'Synthetic-User-2026!';
if (!/^http:\/\/(127\.0\.0\.1|localhost):\d+\/?$/.test(BASE || '')) throw Error('Use a disposable synthetic register on this machine');
if (out) fs.mkdirSync(out, { recursive: true });
const SIZES = [['phone 360', 360, 780], ['phone 390', 390, 844], ['tablet portrait', 800, 1280], ['tablet landscape', 1280, 800], ['desktop', 1440, 900], ['desktop at 200%', 640, 450]];
const PEOPLE = [['maker', 'op83.mc'], ['maker at pre-treatment', 'op83.pt'], ['Section Incharge', 'qm83.mc'], ['Quality Manager', 'qm.a'], ['HOD', 'pqm'], ['management', 'mgmt']];
const bad = []; let checked = 0;
async function idle(p) { await p.waitForLoadState('networkidle').catch(() => { }); await p.waitForTimeout(250); }
async function audit(p, tag, hi) {
  await p.evaluate(() => document.querySelectorAll('#app details').forEach(d => { d.open = true; })); await idle(p);
  for (const [size, width, height] of SIZES) {
    await p.setViewportSize({ width, height }); await p.waitForTimeout(120); const at = `${tag} ${size}`; checked++;
    const r = await p.evaluate(() => {
      const shown = e => { const s = getComputedStyle(e), b = e.getBoundingClientRect(); return s.visibility !== 'hidden' && s.display !== 'none' && b.width > 0 && b.height > 0; };
      const name = e => (e.id || e.name || e.textContent || e.tagName).trim().slice(0, 40), wide = document.documentElement.clientWidth;
      const controls = [...document.querySelectorAll('button,a[href],input:not([type=hidden]),select,textarea,summary')].filter(shown).filter(e => !e.closest('[inert]'));
      const cut = e => { for (let x = e.parentElement; x; x = x.parentElement) if (/auto|scroll/.test(getComputedStyle(x).overflowX)) return true; return false; };
      return { sideways: document.documentElement.scrollWidth - wide,
        outside: controls.filter(e => !cut(e) && !e.classList.contains('skip')).filter(e => { const b = e.getBoundingClientRect(); return b.right > wide + 1 || b.left < -1; }).map(name),
        small: controls.filter(e => !['radio', 'checkbox', 'file'].includes(e.type) && !(e.tagName === 'A' && getComputedStyle(e).display === 'inline')).filter(e => { const b = e.getBoundingClientRect(); return b.width < 24 || b.height < 24; }).map(name),
        clipped: controls.filter(e => e.tagName === 'BUTTON' && e.scrollWidth > e.clientWidth + 1).map(name) };
    });
    if (r.sideways > 0) bad.push(`${at}: scrolls sideways by ${r.sideways}`);
    for (const k of ['outside', 'small', 'clipped']) if (r[k].length) bad.push(`${at}: ${k} ${[...new Set(r[k])].slice(0, 6)}`);
    if (size === 'phone 390' || size === 'desktop') {
      if (!await p.evaluate(() => typeof window.axe !== 'undefined')) await p.evaluate(axe);
      const rules = await p.evaluate(async () => (await window.axe.run(document, { runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] })).violations.map(v => v.id + ' ' + v.nodes[0].target.join(' ') + ' x' + v.nodes.length));
      if (rules.length) bad.push(`${at}: ${rules}`);
      if (out) await p.screenshot({ path: path.join(out, at.replace(/[^\w%]+/g, '-') + '.png'), fullPage: false });
    }
  }
  await p.evaluate(() => { scrollTo(0, 0); document.activeElement && document.activeElement.blur(); }); let unseen = [], tabbed = 0;
  for (let i = 0; i < 20; i++) {
    await p.keyboard.press('Tab');
    const f = await p.evaluate(() => { const e = document.activeElement; if (!e || e === document.body) return null; const on = x => { const s = getComputedStyle(x); return (s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0) || s.boxShadow !== 'none'; };
      if (e.tagName === 'INPUT' && ['date', 'month'].includes(e.type)) return '';   // on its calendar button the browser draws its own ring, which a page cannot read
      return on(e) || (e.labels && [...e.labels].some(on)) || (e.parentElement && on(e.parentElement)) ? '' : (e.id || e.name || e.textContent || e.tagName).trim().slice(0, 40); });
    if (f === null) break; tabbed++; if (f) unseen.push(f);
  }
  if (!tabbed || unseen.length) bad.push(`${tag}: focus not visible on ${unseen} (${tabbed} tabbed)`);
  if (hi) {
    const english = await p.evaluate(() => {
      const found = new Set(), w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
      while (w.nextNode()) {
        const t = w.currentNode.textContent.trim(), e = w.currentNode.parentElement;
        if (!t || !e || e.closest('script,style,[hidden],[translate=no],[lang=en],#login,#booting,.brand') || !e.getClientRects().length) continue;
        if (!/[\u0900-\u097F]/.test(t) && /\b[a-z]{3,}\b[^\n]*\b[a-z]{3,}\b/.test(t) && !/^Synthetic|SYN/.test(t)) found.add(t.slice(0, 70));
      }
      return [...found];
    });
    const names = await p.evaluate(n => n.filter(x => document.querySelector('#app').innerText.includes(x)), ['GDC casting cell', 'Machining line', 'Machining WIP store', 'Air-leakage test', 'Post operations inspection', 'Pre-treatment inspection', 'Rework bay']);
    if (names.length) bad.push(`${tag}: station names not in Hindi: ${names}`);
    if (english.length) bad.push(`${tag}: English text in Hindi: ${english.slice(0, 8).join(' | ')}`);
  }
}
(async () => {
  const b = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
  const one = async ([who, user], hi) => {
    const ctx = await b.newContext({ viewport: { width: 1280, height: 900 }, timezoneId: 'Asia/Kolkata', reducedMotion: hi ? 'reduce' : 'no-preference' }), p = await ctx.newPage(), tag = `${hi ? 'hi' : 'en'} ${who}`; p.setDefaultTimeout(20000);
    p.on('pageerror', e => bad.push(`${tag}: page error ${e.message}`)); p.on('dialog', d => d.accept());
    if (hi) await ctx.addInitScript(() => localStorage.setItem('qr.register.lang', 'hi'));
    try {
      await p.goto(new URL('/register/', BASE).href); await p.waitForSelector('#loginForm'); await p.fill('#user', user); await p.fill('#pass', PW); await p.click('#loginForm button[type=submit]');
      await p.waitForSelector('#app:not([hidden]) h2'); await idle(p);
      const n = await p.locator('nav.tabs button').count();
      if (!n) await audit(p, `${tag} start`, hi);
      for (let i = 0; i < n; i++) {
        await p.setViewportSize({ width: 1280, height: 900 }); const tab = p.locator('nav.tabs button').nth(i), label = (await tab.textContent()).trim();
        await tab.click(); await idle(p); await audit(p, `${tag} ${i + 1} ${hi ? '' : label}`.trim(), hi);
      }
    } catch (e) { bad.push(`${tag}: ${e.message.split('\n')[0]}`); } finally { await ctx.close(); }
  };
  const jobs = PEOPLE.flatMap(x => [[x, false], [x, true]]);
  await Promise.all([0, 1, 2].map(async k => { for (let i = k; i < jobs.length; i += 3) await one(...jobs[i]); })); await b.close();
  bad.forEach(x => console.log('FAIL ' + x));
  if (bad.length) process.exitCode = 1; else console.log(`PASS: ${checked} screens and sizes of ${PEOPLE.length} people in English and Hindi`);
})().catch(e => { console.error(e); process.exit(1); });
