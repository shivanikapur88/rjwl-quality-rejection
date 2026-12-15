const {chromium}=require('playwright'),assert=require('node:assert/strict');
(async()=>{const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
try {
 const p=await browser.newPage({viewport:{width:800,height:1280}});
 const base=process.argv[2];assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
 const readiness=await (await p.request.get(base+'/api/health/ready')).json();
 console.log('Register readiness',readiness.components?.register);
 await p.goto(base+'/dashboard/');
 await p.fill('#user','admin');await p.fill('#pass',process.env.Bootstrap__AdminPassword);
 await p.click('#loginForm button[type=submit]');
 await p.fill('#managementExport input','2026-12');
 const [d]=await Promise.all([p.waitForEvent('download'),p.click('#exportManagement')]);
 assert.equal(d.suggestedFilename(),'Machining-2026-12-S1+S2.xlsx');
 console.log('PASS administrator management download');
}finally{await browser.close()}})().catch(e=>{console.error(e);process.exitCode=1})
