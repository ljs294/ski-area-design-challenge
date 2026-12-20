#!/usr/bin/env node
// The performance programme's ledger: one row per audit finding (PA-001..PA-186).
//
//   node tools/perf/ledger.mjs --init    write docs/perf/performance-ledger.md from the audit (refuses to overwrite)
//   node tools/perf/ledger.mjs --check   every audit id appears once, in a known state; Fixed rows carry a PR and numbers
//   node tools/perf/ledger.mjs --chart   redraw docs/perf/performance-audit/ledger.svg (findings by batch and state)
//
// The audit (docs/perf/performance-audit.md) stays as written on 2026-12-18; the ledger is where states change.
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const auditPath = join(root, 'docs/perf/performance-audit.md');
const ledgerPath = join(root, 'docs/perf/performance-ledger.md');
const chartPath = join(root, 'docs/perf/performance-audit/ledger.svg');

export const STATES = ['Open', 'In progress', 'Fixed', 'No gain', 'Not real', "Owner's call", 'Kept as is'];
const CLOSED = new Set(['Fixed', 'No gain', 'Not real', 'Kept as is']);

// Batches in the order the owner approved (plan of 2026-12-20). Ranges are inclusive.
export const BATCHES = [
  { id: 'B0', phase: 0, name: 'Measuring tools', ids: [[179, 181], [183, 186]] },
  { id: 'B1', phase: 1, name: 'Edit hitches', ids: [[1, 3], [7, 11], [14, 14]] },
  { id: 'B2', phase: 1, name: 'Saves off the main thread', ids: [[4, 4], [154, 158]] },
  { id: 'B3', phase: 1, name: 'First-use stalls', ids: [[5, 6]] },
  { id: 'B4', phase: 1, name: 'Frame pacing and motion', ids: [[29, 44]] },
  { id: 'B5', phase: 2, name: 'The screen at speed', ids: [[15, 16], [23, 28]] },
  { id: 'B6', phase: 2, name: 'The hour edge on the worker', ids: [[17, 19], [22, 22], [100, 100], [118, 121]] },
  { id: 'B7', phase: 2, name: 'Snow hour and grading maths', ids: [[20, 21], [122, 137]] },
  { id: 'B8', phase: 3, name: 'Real play on the main thread', ids: [[12, 13], [83, 95]] },
  { id: 'B9', phase: 3, name: 'Shadows and geometry', ids: [[65, 82]] },
  { id: 'B10', phase: 3, name: 'Per pixel', ids: [[45, 64]] },
  { id: 'B11', phase: 4, name: 'Simulation steady state and growth', ids: [[96, 99], [101, 117], [138, 139]] },
  { id: 'B12', phase: 4, name: 'Open, load, memory and settings', ids: [[140, 153], [159, 176]] },
  { id: 'B13', phase: 4, name: 'Guard rails closed', ids: [[177, 178], [182, 182]] },
];

export function batchOf(n) {
  const hits = BATCHES.filter(b => b.ids.some(([a, z]) => n >= a && n <= z));
  if (hits.length !== 1) throw new Error(`PA-${pad(n)} is in ${hits.length} batches`);
  return hits[0];
}

const pad = n => String(n).padStart(3, '0');
const cells = line => line.split('|').slice(1, -1).map(s => s.trim());

function short(text) {
  const first = text.split(/(?<=\.)\s/)[0].replace(/\|/g, '/');
  return first.length > 120 ? first.slice(0, 117).replace(/\s+\S*$/, '') + '…' : first;
}

export function readAudit() {
  const rows = [];
  for (const line of readFileSync(auditPath, 'utf8').split(/\r?\n/)) {
    if (!line.startsWith('| PA-')) continue;
    const c = cells(line);
    const n = Number(c[0].slice(3));
    // Sections 3.1-3.8 have 11 columns; 3.9 (guard rails) has 6 and no gain or picture.
    const wide = c.length >= 11;
    rows.push({
      n, id: c[0], finding: short(c[1]),
      gain: wide ? c[6] : '—', effort: wide ? c[7] : c[5], picture: wide ? c[8] : 'none', bytes: wide ? c[9] : 'n/a',
    });
  }
  return rows;
}

function init() {
  if (existsSync(ledgerPath)) throw new Error('the ledger exists; edit it by hand (or delete it to start again)');
  const audit = readAudit();
  const out = [];
  out.push('# Performance ledger', '');
  out.push('Every finding of the [performance audit](performance-audit.md) (PA-001 to PA-186), the batch it is fixed in,');
  out.push('and where it stands. The audit stays as written on 2026-12-18; states change here. `node tools/perf/ledger.mjs');
  out.push('--check` keeps this complete; `--chart` redraws `performance-audit/ledger.svg`.', '');
  out.push('**Reference:** v0.3.6 (`dbdb3b9b`), measured once and never re-pinned: `docs/perf/reference-v0.3.6/`.', '');
  out.push('**States:** ' + STATES.map(s => `*${s}*`).join(', ') + '. *Fixed* = merged with a measured before and');
  out.push('after; *No gain* = built, measured inside noise, reverted; *Not real* = a run showed the cost is not there;');
  out.push("*Owner's call* = on a phase's decision list; *Kept as is* = an earlier decision, re-shown with numbers at the end.", '');
  out.push('**Before / After** are the row\'s own number (a frame time, a hitch, a skip, bytes) at the batch\'s start and end.', '');
  out.push('![Findings by batch and state](performance-audit/ledger.svg)', '');
  for (const b of BATCHES) {
    const rows = audit.filter(r => batchOf(r.n) === b);
    out.push(`## ${b.id}. ${b.name} (phase ${b.phase}, ${rows.length})`, '');
    out.push('| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |');
    out.push('| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |');
    for (const r of rows) {
      out.push(`| ${r.id} | ${r.finding} | ${r.gain} | ${r.effort} | ${r.picture} | ${r.bytes} | Open | | | | |`);
    }
    out.push('');
  }
  writeFileSync(ledgerPath, out.join('\n'));
  console.log(`Wrote ${ledgerPath} (${audit.length} rows).`);
}

export function readLedger() {
  const rows = [];
  for (const line of readFileSync(ledgerPath, 'utf8').split(/\r?\n/)) {
    if (!line.startsWith('| PA-')) continue;
    const c = cells(line);
    rows.push({ id: c[0], n: Number(c[0].slice(3)), state: c[6], pr: c[7], before: c[8], after: c[9] });
  }
  return rows;
}

function check() {
  const errors = [];
  const audit = new Set(readAudit().map(r => r.id));
  const ledger = readLedger();
  const seen = new Map();
  for (const r of ledger) seen.set(r.id, (seen.get(r.id) || 0) + 1);
  for (const id of audit) if (!seen.has(id)) errors.push(`${id} is missing from the ledger`);
  for (const [id, k] of seen) {
    if (k > 1) errors.push(`${id} appears ${k} times`);
    if (!audit.has(id)) errors.push(`${id} is not an audit finding`);
  }
  for (const r of ledger) {
    if (!STATES.includes(r.state)) errors.push(`${r.id}: unknown state "${r.state}"`);
    if (r.state === 'Fixed' && (!r.pr || !r.before || !r.after)) errors.push(`${r.id}: Fixed needs a PR, Before and After`);
  }
  if (errors.length) {
    console.error(errors.join('\n'));
    process.exit(1);
  }
  const closed = ledger.filter(r => CLOSED.has(r.state)).length;
  console.log(`Ledger OK: ${ledger.length} findings, ${closed} closed, ${ledger.length - closed} open.`);
}

function chart() {
  const ledger = readLedger();
  const fills = {
    Open: '#d9dde3', 'In progress': '#f2c14e', Fixed: '#2a9d8f', 'No gain': '#8d99ae',
    'Not real': '#b8c0cc', "Owner's call": '#e76f51', 'Kept as is': '#6c757d',
  };
  const W = 760, rowH = 26, top = 56, left = 250, barW = 420;
  const H = top + BATCHES.length * rowH + 40;
  const max = Math.max(...BATCHES.map(b => ledger.filter(r => batchOf(r.n) === b).length));
  const s = [];
  s.push(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}" font-family="Segoe UI, Arial, sans-serif" font-size="12">`);
  s.push(`<rect width="${W}" height="${H}" fill="#ffffff"/>`);
  s.push(`<text x="16" y="24" font-size="15" font-weight="600" fill="#1f2933">Findings by batch and state</text>`);
  let lx = 16;
  for (const st of STATES) {
    s.push(`<rect x="${lx}" y="36" width="10" height="10" rx="2" fill="${fills[st]}"/><text x="${lx + 14}" y="45" fill="#3e4c59">${st}</text>`);
    lx += 14 + st.length * 6.6 + 14;
  }
  BATCHES.forEach((b, i) => {
    const y = top + i * rowH + 8;
    const rows = ledger.filter(r => batchOf(r.n) === b);
    s.push(`<text x="${left - 10}" y="${y + 13}" text-anchor="end" fill="#1f2933">${b.id}. ${b.name}</text>`);
    let x = left;
    for (const st of STATES) {
      const k = rows.filter(r => r.state === st).length;
      if (!k) continue;
      const w = (k / max) * barW;
      s.push(`<rect x="${x.toFixed(1)}" y="${y}" width="${Math.max(w - 2, 1).toFixed(1)}" height="18" rx="2" fill="${fills[st]}"><title>${b.id} ${st}: ${k}</title></rect>`);
      x += w;
    }
    s.push(`<text x="${(x + 6).toFixed(1)}" y="${y + 13}" fill="#3e4c59">${rows.length}</text>`);
  });
  const closed = ledger.filter(r => CLOSED.has(r.state)).length;
  s.push(`<text x="16" y="${H - 14}" fill="#52606d">${closed} of ${ledger.length} closed</text>`);
  s.push('</svg>');
  writeFileSync(chartPath, s.join('\n') + '\n');
  console.log(`Wrote ${chartPath}.`);
}

const arg = process.argv[2];
if (arg === '--init') init();
else if (arg === '--check') check();
else if (arg === '--chart') chart();
else if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  console.error('usage: node tools/perf/ledger.mjs --init | --check | --chart');
  process.exit(2);
}
