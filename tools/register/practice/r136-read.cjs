// F2. Run against the unmodified synthetic 03-Dashboard-Practice.html.
// Fail only the tablet's queue read. Let the real watcher and IndexedDB restore the note.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const fs=require('node:fs');

(async()=>{
  const raw=fs.readFileSync(process.argv[2],'utf8');
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try{
    for(const lang of ['en','hi']) for(const duration of [0,25000]){
      const p=await browser.newPage({timezoneId:'Asia/Kolkata',serviceWorkers:'block'});
      p.setDefaultTimeout(8000);
      const errors=[];
      p.on('pageerror',e=>errors.push(e.message));
      const url='http://127.0.0.1:51391/practice';
      await p.route('**/*',r=>r.request().url()===url?r.fulfill({contentType:'text/html',body:raw}):r.abort());
      await p.clock.install();
      await p.addInitScript(l=>localStorage.setItem('s87.qr.register.lang',l),lang);
      await p.goto(url);
      await p.check('[name=station][value="MC-LINE"]');
      await p.check('[name=shift][value=S1]');
      await p.click('#app form button[type=submit]');
      const note=p.locator('#outboxCount');
      const [normal,warning]=await p.evaluate(()=>['Practice queue clear. No data sent.',
        'The tablet could not check its saved entries'].map(k=>I18N.tr(k)));
      await note.filter({hasText:normal}).waitFor();
      await p.clock.pauseAt(new Date(await p.evaluate(()=>Date.now()+1000)));
      await p.evaluate(ms=>{
        const read=Outbox.forOwner, start=Date.now();
        const result=window.queueProbe={failed:[],good:0};
        Outbox.forOwner=async(...args)=>{
          const elapsed=Date.now()-start;
          if(ms ? elapsed<ms : !result.failed.length){
            result.failed.push(elapsed);
            throw new Error('Synthetic tablet read failure');
          }
          const rows=await read(...args);
          result.good++;
          return rows;
        };
      },duration);
      // The ordinary watcher runs every four seconds. No manual refresh or navigation.
      await p.clock.runFor(4000);
      assert.equal(await note.innerText(),warning);
      if(duration){
        for(let t=5000;t<=duration;t+=1000){
          await p.clock.runFor(1000);
          assert.equal(await note.innerText(),warning,'failed read was presented as delivered at '+t+' ms');
        }
      }
      await p.clock.runFor(4000);
      await note.filter({hasText:normal}).waitFor({timeout:1200});
      const {failed,good}=await p.evaluate(()=>window.queueProbe);
      if(duration)assert.ok(failed.length>=6 && failed.at(-1)>=20000,'watcher stopped checking during failure');
      else assert.equal(failed.length,1);
      assert.ok(good>0,'warning cleared without a successful queue read');
      assert.equal(await note.innerText(),normal);
      assert.deepEqual(errors,[]);
      console.log('PASS F2',lang,duration?'25-second outage':'one failed read',failed.length,'failed reads, automatic recovery');
      await p.close();
    }
  }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
