# Local preview of the dashboard page: a minimal stand-in for the dashboard runtime (dash.data / calc / draw) and its theme tokens.
import json, sys, os
src = sys.argv[1]; out = sys.argv[2]
files = {f[:-4]: open(os.path.join(src, f)).read() for f in os.listdir(src) if f.endswith('.csv')}
ids = {'sample_rework': 'sample_rework_recovery'}
# v29 (second Fable check): a file <id>.error beside the tables makes that dataset load with status "error", as a failed load would
errs = [f[:-6] for f in os.listdir(src) if f.endswith('.error')]
# v30: a file _delay_ms.txt beside the tables makes every dataset report "loading" for that many milliseconds, then "ok" (the drawings run
# again when the data arrives), as a slow connection would
delay = int(open(os.path.join(src, '_delay_ms.txt')).read().strip()) if os.path.exists(os.path.join(src, '_delay_ms.txt')) else 0
page = open(os.path.join(src, 'index.html')).read()
# v29: the page's own files (files/<name> in the dashboard store: rj.<hash>.css, rj-<n>.<hash>.js) sit beside index.html. The live type
# loads a <script src> or stylesheet <link> that names one of them; here they are inlined in the same order. A file missing from the
# folder is left out, as a part that failed to load would be.
parts = {f: open(os.path.join(src, f)).read() for f in os.listdir(src) if f.endswith('.js') or f.endswith('.css')}
# v24: optional 3rd argument, a folder of local stand-ins for files the live page loads from the artifact store ("/_blob/<id>"),
# named <id>.<ext> (the logo); without it those images simply do not load in the local preview.
if len(sys.argv) > 3:
    for f in os.listdir(sys.argv[3]): page = page.replace('/_blob/' + f.rsplit('.', 1)[0], 'file://' + os.path.abspath(os.path.join(sys.argv[3], f)))
html = '''<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<style>
:root { --color-fg:#16181d; --color-fg-muted:#5b6170; --color-bg:#ffffff; --color-panel:#f6f7f9; --color-border-line:#e3e6eb; --color-ok:#1a7f4b; --color-warn:#b45309; --color-bad:#c0262d;
 --font-anthropic-sans: "Inter", "Segoe UI", system-ui, -apple-system, Roboto, Helvetica, Arial, sans-serif; --font-anthropic-serif: Georgia, serif;
 --cds-font-size-caption:12px; --cds-font-size-body:14px; --cds-font-size-heading:17px; --cds-font-size-title:24px; --cds-font-weight-medium:500;
 --cds-gap-xs:4px; --cds-gap-sm:8px; --cds-gap-md:12px; --cds-gap-lg:20px; --cds-gap-xl:32px; --cds-pad-xs:4px; --cds-pad-sm:8px; --cds-pad-md:12px; --cds-pad-lg:16px; --cds-pad-xl:24px; --cds-radius:8px;
 --cds-chart-muted:#c3c8d2; --cds-chart-status-critical:#c0262d; --cds-chart-grid:#eceef2; --cds-chart-axis:#c3c8d2; --cds-chart-reference:#8a90a0; --cds-text-secondary:#5b6170;
 --cds-surface-popover:#ffffff; --cds-border:#e3e6eb; --cds-shadow-popover:0 4px 16px rgba(0,0,0,.12); }
html,body { margin:0; background:var(--color-bg); color:var(--color-fg); font-family:var(--font-anthropic-sans); font-size:14px; }
#dash-root { padding: 28px max(16px, 3vw) 40px; max-width: 1240px; margin: 0 auto; }
@media (max-width: 520px) { #dash-root { padding: 20px 16px 32px; } }
.dash-select { font: inherit; font-size: 13px; padding: 6px 28px 6px 10px; border:1px solid var(--color-border-line); border-radius:8px; background:var(--color-bg); color:var(--color-fg); }
</style>
<script src="node_modules/d3/dist/d3.min.js"></script>
<script>
const FILES = ''' + json.dumps(files) + ''';
const IDS = ''' + json.dumps(ids) + ''', ERRS = ''' + json.dumps(errs) + ''', DELAY = ''' + str(delay) + ''', T0 = Date.now();
const PARTS = ''' + json.dumps(parts).replace('</', '<\\/') + ''';
const calcs = {}, cache = {}, draws = {}, ondata = []; window.__drawNames = () => Object.keys(draws);   // v36: lets a test check every drawn element has a registered drawing
window.dash = {
  colors: ['#1f4e8c', '#1f8a7d', '#b86e0b', '#6b4fa0'],
  data(id) { if (ERRS.includes(id)) return { status: 'error', data: [], message: 'simulated load failure' }; if (DELAY && Date.now() - T0 < DELAY) return { status: 'loading', data: [] }; const f = FILES[IDS[id] || id]; if (f !== undefined) { const d = d3.csvParse(f); return { status: 'ok', data: d, columns: d.columns }; }
    // v37 (Astra, review of v36): a calculation whose input failed or is still loading is not "ok" (it was computed on an empty array)
    // v38 (Astra, review of v37): every input a calculation declares is REQUIRED (the page declares no optional calculation input): an absent
    // table makes the calculation an error, never "ok" on an empty array. Optional tables (defect_daily, plant confirmations) are read by
    // drawings directly, which handle "missing" themselves.
    if (calcs[id]) { const ins = calcs[id].inputs.map((i) => dash.data(i)), bad = ins.find((x) => x.status === 'error'), wait = ins.find((x) => x.status === 'loading'), gone = calcs[id].inputs.filter((i, k) => ins[k].status === 'missing');
      if (bad) return { status: 'error', data: [], message: 'an input did not load' }; if (wait) return { status: 'loading', data: [] };
      if (gone.length) return { status: 'error', data: [], message: 'a required table is missing: ' + gone.join(', ') };
      if (!(id in cache)) cache[id] = calcs[id].fn(...ins.map((x) => x.data)); return { status: 'ok', data: cache[id] }; }
    return { status: 'missing', data: [] }; },
  calc(id, def) { calcs[id] = def; }, loader() {},
  draw(name, fn) { if (fn) { draws[name] = fn; return; } run(name); },
  onData(fn) { ondata.push(fn); fn(); }, setLink() {}, params() { return {}; }, setParams() {}, resetParams() {}, refresh() {},
};
function run(name) { const fn = draws[name]; if (!fn) return; document.querySelectorAll('[data-draw="' + name + '"]').forEach((el) => { if (el.closest('[hidden]')) return; (typeof fn === 'function' ? fn : fn.update)(el); }); }
function runAll() { ondata.forEach((f) => f()); Object.keys(draws).forEach(run); }
</script></head><body><div id="dash-root"></div>
<template id="page">''' + page + '''</template>
<script>
const root = document.getElementById('dash-root'); const frag = document.getElementById('page').content.cloneNode(true);
for (const l of frag.querySelectorAll('link[rel="stylesheet"]')) { const css = PARTS[l.getAttribute('href')]; if (css !== undefined) { const st = document.createElement('style'); st.textContent = css; l.replaceWith(st); } else l.remove(); }
const codes = [...frag.querySelectorAll('script')].map((s) => { const n = s.getAttribute('src'); const t = n ? PARTS[n] : s.textContent; s.remove(); return t; }).filter((t) => t !== undefined);
root.append(frag);
for (const code of codes) { const s = document.createElement('script'); s.textContent = '{' + String.fromCharCode(10) + code + String.fromCharCode(10) + '}'; document.body.append(s); }   // each script in its own scope
runAll();
if (DELAY) setTimeout(() => { Object.keys(cache).forEach((k) => delete cache[k]); runAll(); }, DELAY + 50);
// v37 (Astra, review of v36): only drawings that BECAME visible are drawn (a tab opened); a tooltip shown or hidden no longer redraws
// the whole page, which hid missing redraw dependencies (the heat caption after a department change)
new MutationObserver((ms) => { const names = new Set(); for (const m of ms) { const t = m.target; if (t.hidden || t.closest('[hidden]')) continue;
  for (const e of [t, ...t.querySelectorAll('[data-draw]')]) if (e.dataset && e.dataset.draw) names.add(e.dataset.draw); } names.forEach(run); }).observe(root, { attributes: true, subtree: true, attributeFilter: ['hidden'] });
</script></body></html>'''
open(out, 'w').write(html)
