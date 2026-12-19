// Run against the disposable, seeded confirmed-profile instance without daily assignments.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const {PW}=require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const p=await b.newPage({viewport:{width:360,height:800},timezoneId:'Asia/Kolkata'});
  p.setDefaultTimeout(45000);
  const errors=[];
  p.on('pageerror',e=>errors.push(e.message));
  await p.goto(base+'/register/');
  await p.fill('#user','mgmt');
  await p.fill('#pass',PW);
  const context=p.waitForResponse(r=>r.url().includes('/api/register/context')&&r.ok());
  await p.click('#loginForm button[type=submit]');
  const c=(await (await context).json()).context;
  assert(c.synthetic && c.confirmedRules && c.makerWorkflow);
  const button=name=>p.getByRole('button',{name,exact:true});
  await p.locator('.tabs button').filter({hasText:/^Management$/i}).click();
  const response=p.waitForResponse(r=>r.url().endsWith('/reports/trial-check'));
  await button('Check trial configuration').click();
  const check=await (await response).json();
  assert.equal(check.checksPassed,false);
  assert.equal(check.assignments,0);
  for (const shift of ['S1','S2']) {
    const gap=check.assignmentGaps.find(g=>g.shift===shift);
    assert(gap?.station,'Missing GDC daily assignment gap '+shift);
    await p.locator('#assignmentGaps').getByText('GDC · '+gap.station+' · '+shift,{exact:true}).waitFor();
  }
  assert(Array.isArray(check.rosterGaps));
  if(process.env.REQUIRE_REFERENCE_GAP) assert(check.issues.includes('Check the approved rework operations and causes'));
  for(const stage of ["PO","PT","FI"])for(const shift of ["S1","S2"]){
    const gap=check.rosterGaps.find(g=>g.stage===stage && g.shift===shift);
    assert(gap && gap.station && !gap.available,stage+" "+shift+" should have no machines in this fixture");
    await p.getByText([stage,gap.station,shift].join(" · "),{exact:true}).waitFor();
  }
  await p.getByText('Review daily assignments and idle machines',{exact:true}).waitFor();
  assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
  const clean={...check,operations:16,choices:56,assignments:1,missingCustomers:0,invalidLinks:0,
     unassignedMachines:0,issues:[],rosterGaps:[],assignmentGaps:[],checksPassed:true};
  let responseBody;
  await p.route('**/reports/trial-check',r=>r.fulfill({json:responseBody}));
  for(const delta of [{},{invalidLinks:1},{missingCustomers:1},{unassignedMachines:1},{assignments:0},
      {choices:55},{operations:null},{missingCustomers:'0'},{assignmentGaps:undefined},{rosterGaps:check.rosterGaps}]){
    responseBody={...clean,...delta};
    await button('Check trial configuration').click();
    await p.waitForFunction(()=>Array.from(document.querySelectorAll('button')).some(
      b=>b.textContent==='Check trial configuration' && !b.disabled));
    const label=Object.keys(delta).length?'Configuration could not be checked. Try again.':'Configuration checks passed. Plant approval is still required.';
    await p.getByText(label,{exact:true}).waitFor();
  }
  await p.unroute('**/reports/trial-check');
  await button('Management report').click();
  await p.locator('.mgBanner').waitFor();
  await p.getByText(/Matched means internal arithmetic only/).waitFor();
  assert.equal(await p.getByRole('heading',{name:/^All stages by station$/i,includeHidden:true}).count(),1);
  await button('Booking points').click();
  await p.getByText('Total includes setting wheels. MR excludes setting wheels.',{exact:false}).first().waitFor();
  const sheets=await p.locator('#app').innerText();
  assert.equal(sheets.split('New rejection entries require the machine, casting date, casting shift and cavity.').length-1,6);
  assert(!sheets.includes('No machine;'));
  assert.deepEqual(errors,[]);
  console.log('PASS management trial gaps, phone width, report scope and pending stations');
 } finally {await b.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
