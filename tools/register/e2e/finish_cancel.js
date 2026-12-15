'use strict';
// A pristine form closes directly. A modified form must offer Discard before it goes away.
async function finishCancel(page) {
  const discard = page.getByRole('button', { name: 'Discard changes', exact: true });
  await page.waitForFunction(() => document.querySelector('#dlg[open]') || !document.querySelector('#app form.card'), null, {timeout:5000});
  if (await page.locator('#dlg[open]').count()) await discard.click({timeout:5000});
  await page.locator('#app form.card').waitFor({state:'hidden',timeout:5000});
}
module.exports = finishCancel;
