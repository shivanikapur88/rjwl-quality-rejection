// Exercise every currently visible choice, including labels with several words.
const assert = require('node:assert/strict');
module.exports = async function checkDefectGrid(page, label) {
  const count=await page.locator('.defects .choice:visible').count();
  if (!count) return;
  const failures=await page.evaluate(()=>{
    const errors=[];
    for (const grid of document.querySelectorAll('.defects')) {
      const boxes=[];
      const light = c => c.match(/\d+/g).slice(0,3).map(n=>Number(n)/255)
        .map(v=>v<=0.04045?v/12.92:Math.pow((v+0.055)/1.055,2.4)).reduce((sum,v,i)=>sum+v*[.2126,.7152,.0722][i],0);
      for (const chip of grid.querySelectorAll('label.choice')) {
        const box=chip.getBoundingClientRect();
        if (!box.width) continue;
        const st=getComputedStyle(chip);
        const radio=chip.querySelector('input');
        const circle=radio.getBoundingClientRect();
        const text=chip.querySelector('span');
        const t=text.getBoundingClientRect();
        const ratio=(light(st.backgroundColor)+0.05)/(light(st.color)+0.05);
        if (box.height<48 || box.width<48 || t.left-circle.right<6 || box.right>innerWidth || t.right>box.right ||
            text.scrollWidth>text.clientWidth+1 || text.scrollHeight>text.clientHeight+1 ||
            Math.abs(circle.top+circle.height/2-t.top-t.height/2)>1 || parseFloat(st.fontSize)<16 || ratio<4.5)
          errors.push([text.textContent,box.width,box.height,ratio,st.fontSize,t.left-circle.right,box.right,innerWidth,t.right,text.scrollWidth-text.clientWidth,text.scrollHeight-text.clientHeight,circle.top+circle.height/2-t.top-t.height/2]);
        if(radio.checked && matchMedia('(forced-colors:none)').matches &&
          (getComputedStyle(radio,'::before').content==='none' || st.backgroundColor==='rgb(255, 255, 255)')) errors.push('selected state');
        for(const other of boxes) if (Math.abs(other.width-box.width)>1 || Math.abs(other.height-box.height)>1 ||
          (box.left<other.right+7 && other.left<box.right+7 && box.top<other.bottom+7 && other.top<box.bottom+7))errors.push('alignment');
        boxes.push(box);
      }
    }
    return errors;
  });
  assert.deepEqual(failures,[],label);
  console.log('DEFECT GRID',label,count);
};
