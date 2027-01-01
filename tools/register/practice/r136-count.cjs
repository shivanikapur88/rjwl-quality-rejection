// Real offline kit, intercepted synthetic clock and preview. No connections outside the page.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('node:fs');
(async()=>{
 const raw=fs.readFileSync(process.argv[2],'utf8');
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const failures=[];
 try{
  // Change the synthetic feed only. An MC machine can run two models in the same shift.
  const mc=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:390,height:900}});
  mc.setDefaultTimeout(8000);
  try{
   const url='http://127.0.0.1:51391/practice';
   const body=raw.replace('const assistedExample=', 'const assistedExample=window.fixture136=');
   await mc.route('**/*',r=>r.request().url()===url?r.fulfill({contentType:'text/html',body}):r.abort());
   await mc.goto(url);
   await mc.check('[name=station][value=MC-LINE]');
   await mc.check('[name=shift][value=S1]');
   await mc.click('#app form button[type=submit]');
   const choose=async()=>{
    await mc.click('#new-Production');
    await mc.locator('label.choice').filter({hasText:'SYN-M1'}).first().click();
    await mc.waitForFunction(()=>document.querySelector('#countRecorded136')||
      [...document.querySelectorAll('#app form button')].some(b=>b.textContent.includes('200')));
   };
   const quick=mc.locator('#app form button[type=button]').filter({hasText:'200'});
   const submit=async()=>{
    await quick.click();
    await mc.waitForSelector('#dlg[open], .shiftWork');
    if(await mc.locator('#dlg[open]').count())await mc.click('#dlgOk');
    await mc.waitForSelector('.shiftWork');
   };
   await choose();
   await submit();
   await mc.getByRole('button',{name:'Correct',exact:true}).first().waitFor();
   const flags=await mc.evaluate(async()=>{
    const signal=window.fixture136.signals.find(s=>s.source==='LTM'&&s.shift==='S1');
    const recorded=async()=> (await (await fetch('/api/register/production-preview?machine='+signal.machineId+'&day='+signal.day)).json()).countRecorded;
    const first=await recorded();
    signal.modelId=signal.modelId===1?2:1;
    signal.run+='-second-model';
    return [first,await recorded()];
   });
   await choose();
   if(flags[0]!==true||flags[1]!==false)failures.push('MC preview did not distinguish two models');
   if(await mc.locator('#countRecorded136').count()||!await quick.isVisible())
    failures.push('MC pending count for another model blocked a valid shortcut');
   else{
    await submit();
    await mc.waitForFunction(async()=> (await (await fetch('/api/register/submissions')).json()).length===2);
    const models=await mc.evaluate(async()=> (await (await fetch('/api/register/submissions')).json()).map(x=>x.submission.current.modelId));
    assert.equal(new Set(models).size,2);
   }
   console.log('MC same machine, same shift, different models checked',flags);
  }finally{await mc.close();}
  for(const lang of ['en','hi'])for(const mode of ['running','ended','otherMaker']){
   const p=await browser.newPage({timezoneId:'UTC',viewport:{width:390,height:900}});
   p.setDefaultTimeout(8000);
   try{
    const errors=[];
    p.on('pageerror',e=>errors.push(e.message));
    const url='http://127.0.0.1:51391/practice';
    await p.route('**/*',r=>r.request().url()===url?r.fulfill({contentType:'text/html',body:raw}):r.abort());
    await p.addInitScript(({lang,mode})=>{
      localStorage.setItem('s87.qr.register.lang',lang);
      const interval=window.setInterval;
      window.setInterval=(f,n,...args)=>{
        if(n===30000){window.pollReading=f;return 0;}
        return interval(f,n,...args);
      };
      let request=window.fetch.bind(window);
      Object.defineProperty(window,'fetch',{configurable:true,set:f=>request=f,get:()=>async(path,...args)=>{
        const res=await request(path,...args);
        if(!String(path).match(/\/register\/(context|production-preview)\b/))return res;
        const body=await res.json();
        if(body.context){
          body.calendar.shifts.find(s=>s.shiftCode==='S2').startTime='17:40';
          body.context.serverUtc=body.calendar.productionDate+(mode==='ended'?'T12:10:00Z':'T12:00:00Z');
        }
        if(body.signal){
          if(mode==='otherMaker')body.countRecorded=true;
          if(window.pollChange){
            body.signal.at=new Date(window.readAt+1000).toISOString();
            body.signal.actual=201;
            if(window.pollChange===2)body.signal.run+='-new';
          }else window.readAt=Date.parse(body.signal.at);
        }
        return new Response(JSON.stringify(body),{status:res.status,headers:res.headers});
      }});
    },{lang,mode});
    await p.goto(url);
    const tr=x=>p.evaluate(key=>I18N.tr(key),x);
    const check=(ok,msg)=>{if(!ok)failures.push(lang+' '+mode+': '+msg);};
    const bookings=()=>p.evaluate(async()=>await(await fetch('/api/register/submissions')).json());
    const choose=async()=>{
      await p.click('#new-Production');
      await p.locator('label.choice').filter({hasText:'SYN-G1'}).first().click();
      await p.waitForFunction(()=>document.querySelector('[name=dieId]:checked')&&document.querySelector('[name=modelId]')?.value);
      await p.waitForFunction(()=>document.querySelector('#app form').innerText.includes('T-1'));
    };
    await p.check('[name=station][value="GDC-CAST"]');
    await p.check('[name=shift][value=S1]');
    await p.click('#app form button[type=submit]');
    await choose();
    const fill=p.getByRole('button',{name:await tr('Use displayed count'),exact:true});
    const quick=p.locator('#app form button[type=button]').filter({hasText:'200'});
    const running=await p.evaluate(()=>I18N.T('Running count. Shift ends at {0}. Check the shift total before saving.','17:40'));
    const checkRecorded=async()=>{
      check(!await quick.count(),'one-press action still present');
      check(await p.locator('#countRecorded136').isVisible(),'missing recorded notice');
    };
    if(mode==='otherMaker'){
      await checkRecorded();
      check(!await p.locator('#countRecorded136 button').count(),'correction offered for another maker');
      assert.equal(await p.inputValue('[name=produced]'),'');
    }else{
      const text=await p.innerText('#app form');
      check(text.includes('17:40'),'configured end time missing');
      check(text.includes(running)===(mode==='running'),'wrong running label');
      const a=await fill.boundingBox(), b=await quick.boundingBox();
      check(b.y-(a.y+a.height)>=16,'gap smaller than 16px');
      const bg=button=>button.evaluate(e=>getComputedStyle(e).backgroundColor);
      check(await bg(fill)!==await bg(quick),'actions look alike');
      for(const i of [1,2]){
        await p.evaluate(async n=>{window.pollChange=n;await window.pollReading();},i);
        const message=await tr(i===1?'Latest gross count':'Run changed or unavailable. Check the machine and wheel again.');
        check((await p.innerText('#app form')).includes(message),'poll did not show '+i);
        check(await p.evaluate(msg=>[...document.querySelectorAll('#app form p')].some(e=>e.innerText.includes(msg)&&
          (e.compareDocumentPosition(document.querySelector('[name=produced]'))&Node.DOCUMENT_POSITION_FOLLOWING)),message),'notice not beside reading '+i);
      }
      await p.evaluate(()=>{window.pollChange=0;});
      if(mode==='running'){
        await fill.click();
        assert.equal(await p.inputValue('[name=produced]'),'200');
        check((await p.innerText('#app form')).includes('17:40'),'fill loses end time');
        await p.click('#app form button[type=submit]');
        await p.waitForSelector('#dlg[open], .shiftWork');
        if(await p.locator('#dlg[open]').count()){
          assert.match(await p.innerText('#dlg'),/17:40/);
          await p.click('#dlgCancel');
          assert.equal((await bookings()).length,0);
          await p.fill('[name=produced]','');
        }else check(false,'fill then Save bypassed confirmation');
      }
      if(await quick.isVisible()){
        await quick.evaluate(e=>{e.click();e.click();});
        await p.waitForSelector('#dlg[open], .shiftWork');
        const asked=await p.locator('#dlg[open]').count();
        check(!!asked===(mode==='running'),'wrong quick confirmation');
        if(asked)await p.locator('#dlgOk').evaluate(e=>{e.click();e.click();});
      }
      await p.waitForSelector('.shiftWork');
      // The board reappears after the local write. Wait for actual server receipt before checking its contents.
      await p.getByRole('button',{name:await tr('Correct'),exact:true}).first().waitFor();
      const rows=await bookings();
      assert.equal(rows.length,1);
      assert.equal(rows[0].submission.current.produced,200);
      await choose();
      await checkRecorded();
      const correct=p.locator('#countRecorded136 button');
      check(await correct.isVisible(),'no direct correction for pending count');
      if(await correct.isVisible()){
        for(const field of ['remarks','noRejects','produced']){
          const control=p.locator('[name='+field+']');
          if(field==='noRejects')await control.check();
          else await control.fill(field==='remarks'?'Test pending correction':'123');
          await correct.click();
          await p.locator('#dlg[open]').waitFor();
          await p.click('#dlgCancel');
          if(field==='noRejects'){
            assert.ok(await control.isChecked());await control.uncheck();
          }else{
            assert.ok(await control.inputValue());await control.fill('');
          }
        }
        await correct.click();
        await p.waitForFunction(()=>document.querySelector("#dlg[open]") || document.querySelector("[name=produced]")?.value==="200");
        assert.equal(await p.locator('#dlg[open]').count(),0,'untouched count asked to discard');
        await p.waitForFunction(()=>document.querySelector('[name=produced]')?.value==='200');
      }
    }
    assert.deepEqual(errors,[]);
   }catch(e){console.error(lang,mode,e.message);failures.push(lang+' '+mode+' '+e.message);}
   finally{await p.close();}
   console.log(lang,mode,'checked');
  }
 }finally{await browser.close();}
 assert.deepEqual(failures,[]);
 console.log('PASS production counts, shift-end checks, correction, duplicate prevention and polling');
})().catch(e=>{console.error(e);process.exitCode=1;});
