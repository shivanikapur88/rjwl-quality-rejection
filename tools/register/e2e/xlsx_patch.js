// Test helper (synthetic workbooks only): sets numeric cells of one sheet of an .xlsx and writes a new file. Used by the
// walkthrough to make "the plant's sheet" with one figure different from the register's export. No dependencies (zlib).
//   patchXlsx(buffer, 'Rej. Trends', { B41: 101 }) -> Buffer
'use strict';
const zlib = require('zlib');

function readZip(buf) {
  let eocd = buf.length - 22; while (eocd >= 0 && buf.readUInt32LE(eocd) !== 0x06054b50) eocd--;
  if (eocd < 0) throw new Error('not a zip file');
  const n = buf.readUInt16LE(eocd + 10); let p = buf.readUInt32LE(eocd + 16); const out = [];
  for (let i = 0; i < n; i++) {
    const method = buf.readUInt16LE(p + 10), csize = buf.readUInt32LE(p + 20), nlen = buf.readUInt16LE(p + 28), xlen = buf.readUInt16LE(p + 30), clen = buf.readUInt16LE(p + 32), off = buf.readUInt32LE(p + 42);
    const name = buf.toString('utf8', p + 46, p + 46 + nlen);
    const lnl = buf.readUInt16LE(off + 26), lxl = buf.readUInt16LE(off + 28), data = buf.subarray(off + 30 + lnl + lxl, off + 30 + lnl + lxl + csize);
    out.push({ name, data: method === 8 ? zlib.inflateRawSync(data) : Buffer.from(data) });
    p += 46 + nlen + xlen + clen;
  }
  return out;
}
function writeZip(entries) {
  const locals = [], central = []; let off = 0;
  for (const e of entries) {
    const name = Buffer.from(e.name, 'utf8'), comp = zlib.deflateRawSync(e.data), crc = zlib.crc32(e.data);
    const lh = Buffer.alloc(30); lh.writeUInt32LE(0x04034b50, 0); lh.writeUInt16LE(20, 4); lh.writeUInt16LE(0x0800, 6); lh.writeUInt16LE(8, 8); lh.writeUInt16LE(0, 10); lh.writeUInt16LE(0x5c21, 12);
    lh.writeUInt32LE(crc, 14); lh.writeUInt32LE(comp.length, 18); lh.writeUInt32LE(e.data.length, 22); lh.writeUInt16LE(name.length, 26); lh.writeUInt16LE(0, 28);
    const ch = Buffer.alloc(46); ch.writeUInt32LE(0x02014b50, 0); ch.writeUInt16LE(20, 4); ch.writeUInt16LE(20, 6); ch.writeUInt16LE(0x0800, 8); ch.writeUInt16LE(8, 10); ch.writeUInt16LE(0, 12); ch.writeUInt16LE(0x5c21, 14);
    ch.writeUInt32LE(crc, 16); ch.writeUInt32LE(comp.length, 20); ch.writeUInt32LE(e.data.length, 24); ch.writeUInt16LE(name.length, 28); ch.writeUInt32LE(off, 42);
    locals.push(lh, name, comp); central.push(ch, name); off += 30 + name.length + comp.length;
  }
  const cd = Buffer.concat(central), end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(entries.length, 8); end.writeUInt16LE(entries.length, 10); end.writeUInt32LE(cd.length, 12); end.writeUInt32LE(off, 16);
  return Buffer.concat([...locals, cd, end]);
}
function patchXlsx(buf, sheet, cells) {
  const entries = readZip(buf);
  const wb = entries.find(e => e.name === 'xl/workbook.xml').data.toString('utf8');
  const names = [...wb.matchAll(/<sheet [^>]*name="([^"]*)"/g)].map(m => m[1].replace(/&amp;/g, '&'));
  const idx = names.indexOf(sheet); if (idx < 0) throw new Error(`no sheet "${sheet}"`);
  const part = entries.find(e => e.name === `xl/worksheets/sheet${idx + 1}.xml`);
  let xml = part.data.toString('utf8');
  for (const [ref, v] of Object.entries(cells)) {
    const re = new RegExp(`<c r="${ref}"[^>]*?(/>|>.*?</c>)`);
    if (!re.test(xml)) throw new Error(`no cell ${ref} in "${sheet}"`);
    xml = xml.replace(re, `<c r="${ref}"><v>${Number(v)}</v></c>`);
  }
  part.data = Buffer.from(xml, 'utf8');
  return writeZip(entries);
}
module.exports = { patchXlsx, readZip };
