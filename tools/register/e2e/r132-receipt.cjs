const fs=require('fs'),vm=require('vm'),assert=require('assert/strict');
const js=fs.readFileSync('src/Quality.Api/wwwroot/register/b14/register.js','utf8');
const canon=vm.runInNewContext(js.slice(js.indexOf('  const canon = p'),js.indexOf('  /** Astra R82 (eighth review)'))+'\ncanon');
const t={method:'selection',machine:1,counter:127,source:'VMC',usedCount:true,changed:false};
const a={produced:127,selectionTrace:{...t,proof:'synthetic'}};
const b={produced:127,selectionTrace:Object.fromEntries(Object.entries(a.selectionTrace).reverse())};
assert.equal(canon(a),canon(b));
delete b.selectionTrace.proof;
assert.equal(canon(a),canon(b));
for(const changed of [{counter:128},{usedCount:false},{changed:true},{source:'LTM'}]){
 assert.notEqual(canon(a),canon({...b,selectionTrace:{...t,...changed}}));
}
console.log('PASS receipt order, transport proof and four substantive changes');
assert.notEqual(canon(a),canon({produced:127}));
const display=vm.runInNewContext(js.slice(js.indexOf('  function displayShop'),js.indexOf('  function shopLabel'))+'\ndisplayShop',
  {S:{ctx:{shops:[{id:1,name:'Synthetic shop',code:'A'},{id:2,code:'B'}]}}});
assert.equal(display('1'),'Synthetic shop');
assert.equal(display(2),'B');
for(const use of ['displayShop(station.shopId)','displayShop(q.shopId)','displayShop(l.shop)'])assert.ok(js.includes(use));
const held=vm.runInNewContext(js.slice(js.indexOf('  const canon = p'),js.indexOf('  /** Astra R82 (eighth review) M1: the server'))+'\nholdsEntry',{posInt:n=>n>0});
const original={id:'one',kind:'Production',stationCode:'TEST',shiftCode:'S1',productionDate:'2030-01-01',payload:a};
const receipt={...original,submissionId:'one',createdBy:1,currentVersion:1,versions:[{versionNo:1,payload:b}]};
assert.ok(held(receipt,original,1));
receipt.versions[0].payload={produced:127};
assert.equal(held(receipt,original,1),false);
