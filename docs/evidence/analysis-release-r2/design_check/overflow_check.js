const { chromium } = require('playwright');
(async()=>{const br=await chromium.launch();
for(const w of [360,390,768,1024,1366]){
 const ctx=await br.newContext({hasTouch:w<=768,isMobile:w<=768,viewport:{width:w,height:800},serviceWorkers:'block'});const p=await ctx.newPage();await p.goto('http://127.0.0.1:5090/dashboard/');
 await p.fill('#user','sup1');await p.fill('#pass','Synthetic-User-2026!');await p.click('#loginForm button');await p.waitForSelector('#dash:not([hidden])');
 for(const h of ['','#view=model','#view=leak','#view=leak&die=S3','#view=rework','#view=wip','#view=recon&date=2026-11-27&open=mr','#view=recon&date=2026-11-10']){await p.goto('http://127.0.0.1:5090/dashboard/'+h);await p.reload();await p.waitForLoadState('networkidle');await p.waitForTimeout(600);
 const r=await p.evaluate(()=>{const out=[];document.querySelectorAll('main table').forEach(t=>{if(t.closest('[hidden]')||t.closest('details:not([open])'))return;const c=t.parentElement.getBoundingClientRect(),b=t.getBoundingClientRect();if(b.right>c.right+1)out.push('TABLE '+Math.round(b.width)+'>'+Math.round(c.width)+' '+(t.closest('.card,section')?.querySelector('h2,h3')?.textContent||'').slice(0,30))});const vw=document.documentElement.clientWidth;if(document.documentElement.scrollWidth>vw)out.push('PAGE SCROLL '+document.documentElement.scrollWidth);
  document.querySelectorAll('main *').forEach(el=>{if(el.closest('[hidden]')||el.closest('details:not([open])'))return;const cs=getComputedStyle(el);if(el.clientWidth>0&&el.scrollWidth>el.clientWidth+2&&/(auto|scroll|hidden)/.test(cs.overflowX)){out.push((el.className||el.tagName)+' '+el.scrollWidth+'>'+el.clientWidth+' '+cs.overflowX+' "'+(el.closest('.card,section')?.querySelector('h2,h3')?.textContent||'').slice(0,30)+'"')}});
  const cols=[...document.querySelectorAll('.cols')].map(c=>{const b=c.querySelectorAll('.col');const r=c.getBoundingClientRect();const last=b[b.length-1]?.getBoundingClientRect();const par=c.parentElement.getBoundingClientRect();return b.length+':'+Math.round(b[0]?.getBoundingClientRect().width)+'px'+(last&&last.right>par.right+1?' LASTCUT':'')});
  return {out:[...new Set(out)].slice(0,8),cols}});
 console.log(w,h||'overview',JSON.stringify(r));}
 await ctx.close();}
await br.close()})();
