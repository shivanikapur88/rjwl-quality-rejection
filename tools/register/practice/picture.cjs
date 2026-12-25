// R128 (D3): the pictures of the kit. A message in front, a header drawn over the form and the practice box above every screen are left out; a
// question in front of the page is taken as the reader sees it, one screen high.
module.exports = async (page, file, only, keep) => {
  if (only) { const at = page.locator(only); await at.evaluate(() => { document.querySelector('#toast').hidden = true; }); await at.screenshot({ path: file, quality: 90 }); return; }
  const asks = await page.evaluate(keep => {
    document.querySelector('#toast').hidden = true; scrollTo(0, 0);
    const s = document.createElement('style'); s.id = 'forPicture'; s.textContent = (keep ? `#try > :not(${keep}){display:none!important}` : '#try{display:none!important}') + ' #privateReview{display:none!important} header,.top,.bar{position:static!important}'; document.head.append(s);
    return [...document.querySelectorAll('dialog[open],#dlg')].some(n => n.offsetParent !== null || n.open === true);
  }, keep);
  await page.waitForTimeout(80); await page.screenshot({ path: file, fullPage: !asks, quality: 90 });
  await page.evaluate(() => document.querySelector('#forPicture').remove());
};
