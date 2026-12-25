// Lists every screen sentence in register.js that has no Hindi entry (B3, Astra M6). Run: node tools/register/i18n_check.js
// A sentence counts when it is a quoted string passed as text:, title:, okText:, T(), Tn(), tr(), toast(), new Error() or a
// validation message, and starts with a capital letter, a digit or "{". Exit code 1 when one is missing.
'use strict';
const fs = require('fs'), path = require('path'), vm = require('vm');
const root = path.join(__dirname, '..', '..', 'src', 'Quality.Api', 'wwwroot', 'register');
const src = fs.readFileSync(path.join(root, 'b14', 'register.js'), 'utf8');
const sandbox = { localStorage: { getItem: () => 'hi', setItem() { } }, document: { documentElement: {} } };
vm.createContext(sandbox);
vm.runInContext(fs.readFileSync(path.join(root, 'b14', 'i18n.js'), 'utf8') + ';this.I18N = I18N;', sandbox);
const I18N = sandbox.I18N;
const strings = new Set();
const re = /(?:text|title|okText|lastError)\s*[:=]\s*'((?:[^'\\]|\\.)+)'|(?:\bT|\bTn|\btr|toast|new Error|refused|\? |: |return )\(?\s*(?:[a-zA-Z.]+\s*,\s*)?'((?:[^'\\]|\\.)+)'/g;
let m;
while ((m = re.exec(src))) { const s = (m[1] || m[2]).replace(/\\'/g, "'"); if (/^[A-Z0-9{"]/.test(s) && /[a-z]/.test(s) && s.length > 2) strings.add(s); }
// Tn's second template and the REFUSALS templates
for (const mm of src.matchAll(/Tn\([^,]+,\s*'((?:[^'\\]|\\.)+)',\s*'((?:[^'\\]|\\.)+)'/g)) { strings.add(mm[1].replace(/\\'/g, "'")); strings.add(mm[2].replace(/\\'/g, "'")); }
for (const mm of src.matchAll(/^\s+\w+: '((?:[^'\\]|\\.)+)',$/gm)) strings.add(mm[1].replace(/\\'/g, "'"));
// R76: sentences kept in upper-case constants (const OC_UPGRADED = '...'), shown through el(), toast() or tr() by name
for (const mm of src.matchAll(/^\s*const [A-Z][A-Z0-9_]* = '((?:[^'\\]|\\.)+)';/gm)) { const s = mm[1].replace(/\\'/g, "'"); if (/^[A-Z{"]/.test(s) && / [a-z]/.test(s) && /[.?]$/.test(s)) strings.add(s); }   // R82 (eleventh review): also a sentence that opens with a quoted option
const skip = /^(GDC|MC|PT|FI|HT|LEAK|REWORK|STORE|CUSTOMER|Production|Rejection|Rework|LeakTest|Transfer|WipCount|WarmUp|Setting|Casting|MR|CRAM|Submitted|Returned|Approved|Voided|Approve|Return|Void|Operator|QualityManager|PlantQualityManager|Management|Pass|Fail|Runout|Welding|Paint|BearingBore|ReworkCause|Others|English|Rows|Bearer |Content-Type|application\/json|Online|Offline.*|2-digit|Switch the screens to English)$/;   // the language button speaks the language it switches to
// Include the label/value pairs in the operator's progress panel.
const metrics = src.match(/function progressPanel[\s\S]*?const cells = (.*);/)[1];
for (const match of metrics.matchAll(/\['([^']+)',/g)) strings.add(match[1]);
const hold = 'Label and separate the wheel. Do not book it until the Section Incharge confirms its cavity.';
if (!strings.has(hold) || [...strings].some(s => s !== hold && I18N.tr(s) === I18N.tr(hold)))
  throw Error('Check the Hindi HOLD instruction. It is missing or duplicates another sentence.');
// R128: a sentence that names a button names it in Hindi by the button's own words
const wrong = [];
for (const m of fs.readFileSync(path.join(root, 'b14', 'i18n.js'), 'utf8').matchAll(/^\s*(["'])((?:(?!\1)[^\\]|\\.)+)\1:/gm)) {
  const s = m[2].replace(/\\(["'])/g, '$1');
  for (const [, b] of s.matchAll(/"([A-Z][^"{}]+)"/g)) if (strings.has(b) && I18N.has(b) && !I18N.tr(s).includes(I18N.tr(b))) wrong.push(`${b} -> ${I18N.tr(b)} | ${I18N.tr(s)}`);
}
if (wrong.length) { console.log(`${wrong.length} Hindi sentence(s) name a button by other words:`); wrong.forEach(s => console.log('  ' + s)); process.exit(1); }
const missing = [...strings].filter(s => !skip.test(s) && !I18N.has(s)).sort();
// the server's register refusals (fixed sentences; those with values are sent with arguments and shown from a template)
const svc = ['RegisterService.cs', 'RegisterSheets.cs'].map(f => fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'Quality.Core', 'Register', f), 'utf8')).join('\n');
const server = [...svc.matchAll(/Fail<[^\n]*?>\(ErrorKind\.\w+, "\w+", "((?:[^"\\]|\\.)*)"/g)].map(x => x[1]);
// B7: sentences kept in constants (Fail(..., "code", Name)) and the register switch's refusals (return ("code", "sentence"))
const consts = Object.fromEntries([...svc.matchAll(/private const string (\w+) = "((?:[^"\\]|\\.)*)";/g)].map(x => [x[1], x[2]]));
for (const x of svc.matchAll(/Fail<[^>]+>\(ErrorKind\.\w+, "\w+", (\w+)\)/g)) if (consts[x[1]]) server.push(consts[x[1]]);
// B14: constants chosen inside a Fail call (bad.Older ? AppOutOfDateAction : AppNotSupportedAction)
for (const x of svc.matchAll(/(?:Fail<[^>]+>|new ServiceError)\([^;]*;/g)) for (const [k, v] of Object.entries(consts)) if (new RegExp('\\b' + k + '\\b').test(x[0])) server.push(v);
for (const x of svc.matchAll(/(?:return \(|\? \()"[a-z_]+", "((?:[^"\\]|\\.)*)"(?:, \[\])?\)/g)) server.push(x[1]);   // R63: with or without an empty list of values
// R82 (Sonnet check): the entry checks the server joins into one invalid_entry refusal (RegisterRules.cs: Need(...) and e.Add(...))
const rules = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'Quality.Core', 'Register', 'RegisterRules.cs'), 'utf8');
for (const x of rules.matchAll(/(?:Need\([^;]*?,\s*|e\.Add\(|\? |: )(?<!\$)"((?:[^"\\]|\\.)*)"/g)) { const v = x[1].replace(/\\"/g, '"'); if (/^[A-Z"]/.test(v) && / /.test(v) && /[.?]$/.test(v)) server.push(v); }
const missingServer = [...new Set(server)].filter(x => I18N.tr(x) === x).sort();
if (missing.length || missingServer.length) {
  if (missing.length) { console.log(`${missing.length} screen sentence(s) without Hindi:`); missing.forEach(s => console.log('  ' + s)); }
  if (missingServer.length) { console.log(`${missingServer.length} server refusal(s) without Hindi:`); missingServer.forEach(s => console.log('  ' + s)); }
  process.exit(1);
}
console.log(`i18n check: ${strings.size} screen sentences and ${new Set(server).size} server refusals, every one has Hindi.`);
