// Drive visible step buttons. Inspect the native values to identify the choice, never dispatch a hidden input.
const assert=require('node:assert/strict');
const step=p=>p.locator('.steps137').getAttribute('data-step');
// Intentional, separate mouse actions. Do not pace the double-contact probes.
const lastPoint=new WeakMap();
function remember(p,x,y){lastPoint.set(p,{x,y,time:Date.now()});}
async function separate(button){
 const p=button.page(),prev=lastPoint.get(p);
 await p.waitForFunction(()=>!document.querySelector("[data-settling]"));
 await button.scrollIntoViewIfNeeded();
 const box=await button.boundingBox(),x=box.x+box.width/2,y=box.y+box.height/2;
 if(prev&&Math.hypot(prev.x-x,prev.y-y)<=26){
  const remaining=510-(Date.now()-prev.time);
  if(remaining>0)await p.waitForTimeout(remaining);
 }
 await button.click();
 remember(p,x,y);
}
async function choose(p,name,value){
 if(await step(p)!==name)await separate(p.locator('.trail137 [data-choice="'+name+'"]'));
 assert.equal(await step(p),name);
 const options=p.locator('.grid137 button');
 await separate(value==null?options.first():p.locator('.grid137 button[data-value='+JSON.stringify(String(value))+']'));
}
async function finish(p){
 for(let i=0;i<12;i++){
  const at=await step(p);if(at==='review')return;
  if(at==='castingDate')await separate(p.locator('.pairs138 button').first());
  else await choose(p,at);
 }
 throw Error('The first missing step did not advance');
}
module.exports={step,choose,finish,separate,remember};
