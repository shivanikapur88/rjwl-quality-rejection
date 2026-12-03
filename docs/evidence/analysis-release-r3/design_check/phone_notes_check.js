const { chromium } = require('playwright');
(async()=>{const br=await chromium.launch();const ctx=await br.newContext({hasTouch:true,isMobile:true,viewport:{width:360,height:800},serviceWorkers:'block'});const p=await ctx.newPage();const errs=[];p.on('pageerror',e=>errs.push(e.message));
await p.goto('http://127.0.0.1:5090/dashboard/');await p.fill('#user','sup1');await p.fill('#pass','Synthetic-User-2026!');await p.click('#loginForm button');await p.waitForSelector('#dash:not([hidden])');
for(const h of ['#view=leak&model=SPL+FR+LW','#view=model&stage=MACHINING&mode=rate','#view=rework&from=2026-11-28&to=2026-11-30','#view=recon&date=2026-11-27']){await p.goto('http://127.0.0.1:5090/dashboard/'+h);await p.reload();await p.waitForLoadState('networkidle');await p.waitForTimeout(700);
 const r=await p.evaluate(()=>{const ns=[...document.querySelectorAll('#analysis p.note, #analysis .tile-delta')];const marked=ns.filter(n=>n.getAttribute('role')==='button');const clamped=ns.filter(n=>n.scrollHeight>n.clientHeight+1);
  const chart=document.querySelector('#anaView .cols, #anaView .hbar');const y=chart?Math.round(chart.getBoundingClientRect().top+scrollY):null;
  return {notes:ns.length,marked:marked.length,clamped:clamped.length,firstChartY:y,filters:document.querySelector('.filters-box summary')?.textContent,tile:[...document.querySelectorAll('#anaView .tile')].map(t=>t.innerText.replace(/\n/g,' | ')).slice(0,2),models:[...document.querySelectorAll('#anaView table')].find(t=>/MODEL/i.test(t.innerText)&&/LATER/i.test(t.innerText))?.innerText.split('\n').slice(0,4)}});
 console.log(h, JSON.stringify(r));}
console.log('errors',JSON.stringify(errs));await br.close()})();
