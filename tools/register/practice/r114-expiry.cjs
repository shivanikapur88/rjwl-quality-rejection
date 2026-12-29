// Exercise the distributed tablet predicate at 10:00 IST without changing the device clock.
const fs=require('node:fs'), path=require('node:path'), assert=require('node:assert/strict');
const root=process.argv[2] || path.resolve(__dirname,'../../../src/Quality.Api/wwwroot');
const js=fs.readFileSync(path.join(root,'register/b14/register.js'),'utf8');
const fn=js.match(/function previousAllocationExpired\(day, cell, context=S\.ctx\) \{[^}]+\}/)[0];
// R135 adds one guarded machine shortcut. Preserve all five existing call sites.
const shortcuts=js.match(/const eligible=boardMachines\.filter\(.*!previousAllocationExpired\(k.date,a.cell\).*$/gm)||[];
assert.equal(shortcuts.length,1);
assert.equal(js.replace(shortcuts[0],'').split('previousAllocationExpired(k.date,').length,6);
assert.match(js,/const matches=assigned.*!previousAllocationExpired\(k.date,a.cell,allocation\)/);
const check=Function('S','Date','performance','clockSamples',fn+';return previousAllocationExpired');
const ctx={previousAllocationDay:'2036-09-02',previousAllocationUntilUtc:'2036-09-02T04:30:00Z',carriedCells:['A']};
const at=Date.parse(ctx.previousAllocationUntilUtc);
for(const delta of [-1,0,1]) for(const offset of [-3600000,0,3600000]){
 const samples=new WeakMap([[ctx,{ms:at-100,tick:0,offset}]]);
 const expired=check({ctx},{now:()=>at+delta+offset,parse:Date.parse},{now:()=>100+delta},samples);
 assert.equal(expired('2036-09-01','A'),false);
 assert.equal(expired('2036-09-02','A'),delta>=0);
 assert.equal(expired('2036-09-02','B'),false);
 assert.equal(expired('2036-09-03','A'),false);
 const dated={...ctx,previousAllocationDay:'2036-09-01'};
 samples.set(dated,samples.get(ctx));
 assert.equal(expired('2036-09-01','A',dated),delta>=0);
 assert.equal(expired('2036-09-02','A',dated),false);
 samples.delete(ctx);
 assert.equal(expired('2036-09-02','A'),true);
}
console.log('PASS date and cell expiry at 10:00 IST with fast, slow and missing clock samples');
