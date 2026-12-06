// The server scopes the candidates; the form must still work for a shop with no listed alternate.
'use strict';
const assert = require('node:assert/strict');
module.exports = async function reviewerCover(browser, base) {
  for (const alternates of [[], [{id: 12, displayName: 'Synthetic same-shop supervisor'}]]) {
    const ctx = await browser.newContext({serviceWorkers: 'block'});
    try {
      const p = await ctx.newPage();
      const posts = [];
      await p.addInitScript(() => sessionStorage.setItem('qr.register.session',
        JSON.stringify({userId: 11, token: 'synthetic', role: 'Supervisor', gen: '0'})));
      await p.route('**/api/register/**', async route => {
        const target = new URL(route.request().url()).pathname;
        let body = [];
        if (target.endsWith('/context')) body = {calendar: {productionDate: '2031-05-01', currentShift:'A', shifts:[{shiftCode:'A'}]},
          context: {userId:11, displayName:'Synthetic reviewer', registerRole:'QualityManager', synthetic:true,
            stations:[], shops:[{id:1, code:'GDC', name:'Synthetic casting'}], alternates, people:[]}};
        if (target.endsWith('/handover')) body = {status:'Open', exceptions:[], attendance:[], pendingHandovers:[], machines:[]};
        if (target.endsWith('/cover')) posts.push(route.request().postDataJSON());
        await route.fulfill({json: body});
      });
      await p.goto(base+'/register/#view=handover');
      const picker = p.getByLabel('Hand this shift to');
      const login = p.getByLabel('Supervisor username or employee ID');
      const send = p.getByRole('button',{name:'Hand over',exact:true});
      if (alternates.length) {
        await picker.waitFor();
        assert.ok(await login.isHidden());
        await Promise.all([p.waitForResponse(r => r.url().endsWith('/cover')), send.click()]);
        assert.equal(posts.at(-1).userId,12);
        await picker.selectOption('');
      }
      await login.fill(' SYN-OTHER ');
      await Promise.all([p.waitForResponse(r => r.url().endsWith('/cover')), send.click()]);
      assert.deepEqual(posts.at(-1), {shopId:1,productionDate:'2031-05-01',shiftCode:'A',alternateLogin:'SYN-OTHER'});
    } finally { await ctx.close(); }
  }
};
