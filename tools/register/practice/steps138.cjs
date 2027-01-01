// Drive visible step buttons. Inspect the native values to identify the choice, never dispatch a hidden input.
const assert=require('node:assert/strict');
const step=p=>p.locator('.steps137').getAttribute('data-step');
async function choose(p,name,value){
 if(await step(p)!==name)await p.locator('.trail137 [data-choice="'+name+'"]').click();
 assert.equal(await step(p),name);
 const options=p.locator('.grid137 button');
 await (value==null?options.first():p.locator('.grid137 button[data-value='+JSON.stringify(String(value))+']')).click();
}
async function finish(p){
 for(let i=0;i<12;i++){
  const at=await step(p);if(at==='review')return;
  if(at==='castingDate')await p.locator('.pairs138 button').first().click();
  else await choose(p,at);
 }
 throw Error('The first missing step did not advance');
}
module.exports={step,choose,finish};
