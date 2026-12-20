// Exercise the distributed tablet predicate at 10:00 IST without changing the device clock.
const fs=require('node:fs'), path=require('node:path'), assert=require('node:assert/strict');
const root=process.argv[2] || path.resolve(__dirname,'../../../src/Quality.Api/wwwroot');
const js=fs.readFileSync(path.join(root,'register/b14/register.js'),'utf8');
const fn=js.match(/function previousAllocationExpired\(day\) \{[^}]+\}/)[0];
assert.equal(js.split('previousAllocationExpired(k.date)').length,3);
const check=Function('S','Date',fn+';return previousAllocationExpired');
const ctx={previousAllocationDay:'2036-09-02',previousAllocationUntilUtc:'2036-09-02T04:30:00Z'};
const at=Date.parse(ctx.previousAllocationUntilUtc);
for(const delta of [-1,0,1]){
 const expired=check({ctx},{now:()=>at+delta,parse:Date.parse});
 assert.equal(expired('2036-09-01'),false);
 assert.equal(expired('2036-09-02'),delta>=0);
 assert.equal(expired('2036-09-03'),false);
}
assert.equal(check({ctx:{}},Date)('2036-09-02'),false);
console.log('PASS date-scoped expiry at and around 10:00 IST');
