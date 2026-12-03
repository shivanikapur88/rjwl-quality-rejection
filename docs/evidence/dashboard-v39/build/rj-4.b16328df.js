{
const m = document.getElementById('rj-parts') || window;
(m.rjFn = m.rjFn || {})['rj-4'] = function () {

(function () {
const tabs = [...document.querySelectorAll('.rj-tab')], panels = [...document.querySelectorAll('.rj [role="tabpanel"]')];
const watched = new WeakSet();
const open = (id, focus) => {
if (!panels.some((p) => p.id === id)) id = 'overview';
for (const t of tabs) { const on = t.dataset.tab === id; t.setAttribute('aria-selected', String(on)); t.tabIndex = on ? 0 : -1; if (on && focus) t.focus();
if (on) { const r = t.parentElement; const l = t.offsetLeft - r.offsetLeft, rr = l + t.offsetWidth; if (l < r.scrollLeft || rr > r.scrollLeft + r.clientWidth * 0.88) r.scrollLeft = Math.max(0, l - 24);
r.classList.toggle('rj-atend', r.scrollLeft + r.clientWidth >= r.scrollWidth - 2); if (!watched.has(r)) { watched.add(r); r.addEventListener('scroll', () => r.classList.toggle('rj-atend', r.scrollLeft + r.clientWidth >= r.scrollWidth - 2), { passive: true }); } } }
for (const p of panels) p.hidden = p.id !== id;
dash.setLink(id);
const root = document.querySelector('.rj'); if (root) root.classList.toggle('rj-on-overview', id === 'overview');
};
for (const t of tabs) {
t.addEventListener('click', () => open(t.dataset.tab));
t.addEventListener('keydown', (ev) => { const i = tabs.indexOf(t); if (ev.key === 'Home' || ev.key === 'End') { ev.preventDefault(); open(tabs[ev.key === 'Home' ? 0 : tabs.length - 1].dataset.tab, true); return; }
if (ev.key === 'ArrowRight' || ev.key === 'ArrowLeft') { ev.preventDefault();
open(tabs[(i + (ev.key === 'ArrowRight' ? 1 : tabs.length - 1)) % tabs.length].dataset.tab, true); } });
}
open((location.hash || '').slice(1));
RJ.on(window, 'hashchange', 'tabsHash', () => open((location.hash || '').slice(1)));
const seg = (id, key, redraw) => { for (const group of document.querySelectorAll('#' + id)) for (const b of group.querySelectorAll('button')) b.addEventListener('click', () => {
RJ.state[key] = b.dataset[key === 'sort' ? 'sort' : key]; for (const o of group.querySelectorAll('button')) o.setAttribute('aria-pressed', String(o === b)); redraw.forEach((n) => dash.draw(n)); }); };
seg('modelSort', 'sort', ['modelRows']);
const markSort = () => { for (const th of document.querySelectorAll('#models-table thead th')) { const on = th.dataset.field === RJ.state.sort;
th.classList.toggle('rj-sorted', on); if (on) th.setAttribute('aria-sort', 'descending'); else th.removeAttribute('aria-sort'); } };
for (const b of document.querySelectorAll('#modelSort button')) b.addEventListener('click', markSort);
markSort();
seg('deptSeg', 'dept', ['pareto', 'paretoNote', 'heatHead', 'heatRows', 'heatScale']);
seg('studySeg', 'study', ['sk', 'dieChart', 'shiftChart', 'machineChart', 'cellRows']);
seg('leakSeg', 'leak', ['leakNote', 'leakDieHead', 'leakDie', 'leakMfg', 'leakAwait', 'leakLag', 'leakMachine', 'leakModelName', 'leakGridNote', 'leakGridHead', 'leakGridRows', 'leakCell', 'leakCoverList']);
for (const b of document.querySelectorAll('#leakSeg button')) b.addEventListener('click', () => { RJ.state.leakCell = null; }, true);
})();
};
m.rjFn['rj-4'].call(window);
(m.rjParts = m.rjParts || []).push('rj-4:254fe6f0');
}
