// Analysis app (round r3, the delivered APK's commit) web screens on phones and tablets, SYNTHETIC test database seeded by the e2e run.
// Usage: node app_mobile.js <base url> <shots dir>
// A1 no sideways page scroll; A2 nothing visible cut off at the screen edge unless in a sideways-scrolling container;
// A3 no visible text under 12 px; A4 on touch profiles every visible button, link, select, input and tab at least 44 px high (24 px for links inside text);
// A5 no page errors.
const { chromium, devices } = require('playwright'); const fs = require('fs'); const path = require('path');
const [,, base, shots] = process.argv; fs.mkdirSync(shots, { recursive: true });
const PROFILES = [['320 portrait', { viewport: { width: 320, height: 640 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true }], ['Galaxy S8', devices['Galaxy S8']], ['iPhone 13', devices['iPhone 13']],
  ['Pixel 7', devices['Pixel 7']], ['iPhone 13 landscape', devices['iPhone 13 landscape']], ['iPad Mini', devices['iPad Mini']], ['iPad Mini landscape', devices['iPad Mini landscape']]];
const VIEWS = ['', '#view=model', '#view=leak', '#view=leak&die=S3', '#view=rework', '#view=wip', '#view=recon&date=2026-11-27&open=mr', '#view=recon&date=2026-11-10'];
(async () => { const b = await chromium.launch(); const out = { profiles: {}, errs: [] };
  for (const [name, prof] of PROFILES) { const ctx = await b.newContext({ ...prof, serviceWorkers: 'block' }); const p = await ctx.newPage(); p.on('pageerror', (e) => out.errs.push(name + ': ' + e.message));
    await p.goto(base + '/dashboard/'); await p.fill('#user', 'sup1'); await p.fill('#pass', 'Synthetic-User-2026!'); await p.click('#loginForm button'); await p.waitForSelector('#dash:not([hidden])', { timeout: 30000 });
    const res = {};
    for (const v of VIEWS) { await p.goto(base + '/dashboard/' + v); await p.reload(); await p.waitForLoadState('networkidle'); await p.waitForTimeout(700);
      res[v || 'overview'] = await p.evaluate((touch) => { const W = innerWidth, o = { sw: document.documentElement.scrollWidth, cut: [], small: [], tiny: [] };
        const vis = (el) => { if (el.closest('[hidden]') || el.closest('details:not([open]) > :not(summary)')) return false; const cs = getComputedStyle(el); if (cs.display === 'none' || cs.visibility === 'hidden' || +cs.opacity === 0) return false; const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
        const nm = (el) => (el.id ? '#' + el.id : el.tagName.toLowerCase() + (typeof el.className === 'string' && el.className ? '.' + el.className.split(' ')[0] : '')) + ' "' + (el.textContent || el.value || '').trim().slice(0, 24) + '"';
        const scroller = (el) => { for (let a = el.parentElement; a && a !== document.body; a = a.parentElement) { const cs = getComputedStyle(a); if (/(auto|scroll)/.test(cs.overflowX) && a.scrollWidth > a.clientWidth) return true; } return false; };
        for (const el of document.querySelectorAll('body *')) { if (el.closest('svg') && el.tagName !== 'text') continue; if (/^(SCRIPT|STYLE|TEMPLATE)$/.test(el.tagName) || !vis(el)) continue; const r = el.getBoundingClientRect(); const own = [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim());
          if ((r.right > W + 1 || r.left < -1) && (own || /^(BUTTON|INPUT|SELECT|A|IMG|svg)$/i.test(el.tagName)) && !scroller(el)) o.cut.push(nm(el));
          if (own && parseFloat(getComputedStyle(el).fontSize) < 11.95) o.tiny.push(nm(el) + ' ' + getComputedStyle(el).fontSize); }
        if (touch) for (const el of document.querySelectorAll('button, select, a[href], [role="button"], [role="tab"], input:not([type=hidden]), summary')) { if (!vis(el) || el.closest('svg')) continue;
          const t = (el.type === 'checkbox' || el.type === 'radio') ? (el.closest('label') || el).getBoundingClientRect() : el.getBoundingClientRect(); const inline = el.tagName === 'A' && getComputedStyle(el).display === 'inline' && el.parentElement && el.parentElement.textContent.trim().length > el.textContent.trim().length + 10;
          if (t.height < (inline ? 23.5 : 43.5)) o.small.push(nm(el) + ' ' + Math.round(t.width) + '×' + Math.round(t.height)); }
        o.cut = [...new Set(o.cut)].slice(0, 8); o.small = [...new Set(o.small)].slice(0, 12); o.tiny = [...new Set(o.tiny)].slice(0, 8); return o; }, !!prof.hasTouch);
      if (['320 portrait', 'iPhone 13', 'iPhone 13 landscape', 'iPad Mini'].includes(name)) await p.screenshot({ path: path.join(shots, `${name.replace(/ /g, '_')}_${(v || 'overview').replace(/[#=&]/g, '_')}.png`), fullPage: true }); }
    out.profiles[name] = { vp: p.viewportSize(), views: res }; await ctx.close(); }
  const ok = {}; for (const [n, r] of Object.entries(out.profiles)) { const v = Object.values(r.views); ok[n] = { A1: v.every((x) => x.sw <= r.vp.width), A2: v.every((x) => !x.cut.length), A3: v.every((x) => !x.tiny.length), A4: v.every((x) => !x.small.length) }; }
  out.ok = ok; out.all = Object.values(ok).every((o) => Object.values(o).every(Boolean)) && !out.errs.length; console.log(JSON.stringify(out, null, 1)); await b.close(); })();
