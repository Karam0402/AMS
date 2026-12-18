// One-off helper used while moving screens to t(): wraps static JSX text and label/title/placeholder attributes in
// t('<prefix>.<slug>', 'English') and adds `const t = useT();` to each component that now uses t. Review the diff after.
// Usage: node scripts/i18nify.mjs <file> <key prefix>
import fs from 'node:fs';
import path from 'node:path';

const [file, prefix] = process.argv.slice(2);
let s = fs.readFileSync(file, 'utf8');

const COMMON = {
  Cancel: 'common.cancel', Save: 'common.save', Active: 'common.active', Inactive: 'common.inactive', Code: 'common.code', Name: 'common.name',
  Description: 'common.description', Details: 'common.details', History: 'common.history', 'Last changed': 'common.lastChanged',
  Close: 'common.close', Delete: 'common.delete', Edit: 'common.edit', Status: 'common.status', Actions: 'common.actions', Sections: 'common.sections',
  'Save changes': 'common.saveChanges', 'Saving…': 'common.saving', 'Loading…': 'common.loadingDots', Remove: 'common.remove', Yes: 'common.yes', No: 'common.no',
  Order: 'common.order', Type: 'common.type', Parent: 'common.parent', 'Show inactive': 'common.showInactive', Import: 'common.import', Export: 'common.export',
  'Add below': 'common.addBelow', Search: 'common.search', Table: 'common.table', Tree: 'common.tree', Category: 'common.category', Address: 'common.address',
};
const used = new Map();
const slug = (text) => {
  const words = text.replace(/[^A-Za-z0-9 ]+/g, ' ').trim().split(/\s+/).slice(0, 5);
  let k = words.map((w, i) => (i === 0 ? w.toLowerCase() : w[0].toUpperCase() + w.slice(1).toLowerCase())).join('');
  if (!k) k = 'text';
  return k;
};
const keyFor = (text) => {
  const clean = text.trim();
  if (COMMON[clean]) return COMMON[clean];
  let k = `${prefix}.${slug(clean)}`;
  const prev = used.get(k);
  if (prev !== undefined && prev !== clean) { let n = 2; while (used.has(`${k}${n}`) && used.get(`${k}${n}`) !== clean) n++; k = `${k}${n}`; }
  used.set(k, clean);
  return k;
};
const q = (x) => x.replace(/\\/g, '\\\\').replace(/'/g, "\\'");
let count = 0;

// Attributes with a plain string value.
s = s.replace(/\b(label|title|placeholder|aria-label|emptyLabel|searchHint)="([^"{}]*[A-Za-z]{2}[^"{}]*)"/g, (m, attr, text) => {
  count++;
  return `${attr}={t('${keyFor(text)}', '${q(text)}')}`;
});
// JSX text between tags.
s = s.replace(/>([^<>{}()`'";=&|\n]*[A-Za-z]{2}[^<>{}()`'";=&|\n]*)</g, (m, text) => {
  const lead = text.match(/^\s*/)[0];
  const trail = text.match(/\s*$/)[0];
  const core = text.trim();
  if (!core || /^[A-Z_]+$/.test(core) && core.length < 3) return m;
  count++;
  return `>${lead}{t('${keyFor(core)}', '${q(core)}')}${trail}<`;
});

// Add `const t = useT();` to every function that uses t( and has none.
const fnRe = /(?:export\s+)?function\s+([A-Z]\w*)\s*(?:<[^>]*>)?\s*\(/g;
const inserts = [];
let m;
while ((m = fnRe.exec(s))) {
  let i = m.index + m[0].length, depth = 1;
  while (i < s.length && depth > 0) { if (s[i] === '(') depth++; else if (s[i] === ')') depth--; i++; }
  // skip return type annotation, find the body's {
  while (i < s.length && s[i] !== '{') i++;
  const bodyStart = i + 1;
  let d = 1, j = bodyStart;
  while (j < s.length && d > 0) { if (s[j] === '{') d++; else if (s[j] === '}') d--; j++; }
  const body = s.slice(bodyStart, j);
  if (/\bt\('/.test(body) && !/const t = useT\(\)/.test(body)) inserts.push(bodyStart);
}
for (const at of inserts.reverse()) s = s.slice(0, at) + '\n  const t = useT();' + s.slice(at);

if ((count || inserts.length) && !/useT\b.*from/.test(s)) {
  const rel = path.relative(path.dirname(file), path.resolve('src/i18n')).replace(/\\/g, '/');
  const imp = `import { useT } from '${rel.startsWith('.') ? rel : './' + rel}';\n`;
  const lastImport = [...s.matchAll(/^import .*;$/gm)].pop();
  const at = lastImport ? lastImport.index + lastImport[0].length + 1 : 0;
  s = s.slice(0, at) + imp + s.slice(at);
}
fs.writeFileSync(file, s);
console.log(`${file}: ${count} texts, ${inserts.length} components`);
