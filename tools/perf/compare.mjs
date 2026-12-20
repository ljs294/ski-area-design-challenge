#!/usr/bin/env node
// Compares a benchmark run with the stored baseline (0.3 §8.1; task 15).
//
//   node tools/perf/compare.mjs <baseline.json> <run.json> [--tolerance <percent>] [--reference <reference.json>]
//
// --reference adds a column for the fixed reference (task 4.36: docs/perf/reference-v0.3.6/), which is never re-pinned,
// so a slow drift through many small re-pins still shows (ledger PA-179). It informs; only the baseline can fail a run.
// Hitches (frames over 1/60 and 1/30 s, the worst frame) are listed; a run fails when its frames over 1/30 s grow by
// half and by at least 5 against the baseline (PA-180).
//
// Both files are written by the game's -benchmark (BenchmarkReport, schema "mountain-planner-benchmark/1").
// Prints the totals and every leg side by side, then exits non-zero when the run misses its budget or is
// slower than the baseline by more than the tolerance (10% by default, and at least 0.5 ms, run-to-run noise).
// No dependencies: plain Node.

import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

export const SCHEMA = 'mountain-planner-benchmark/1';
const NOISE_MS = 0.5;

export function compare(baseline, run, tolerancePercent = 10) {
  const problems = [];
  const notes = [];
  for (const [name, report] of [['baseline', baseline], ['run', run]]) {
    if (report.schema !== SCHEMA) problems.push(`${name} has schema ${report.schema}, expected ${SCHEMA}`);
  }
  for (const key of ['quality', 'site', 'width', 'height', 'hud', 'development']) {
    if (baseline[key] !== run[key]) notes.push(`${key} differs: baseline ${baseline[key]}, run ${run[key]} (numbers may not be comparable)`);
  }

  // The run's own budget (frame time, garbage, memory where measured).
  const r = run.result ?? {};
  if (run.budget?.isChecked && !r.frameTime) problems.push(`frame time over budget: ${r.summary}`);
  if (run.budget?.isChecked && r.garbageMeasured && !r.garbage) problems.push(`garbage per frame is not 0: ${r.summary}`);
  if (run.budget?.isChecked && r.memoryMeasured && !r.memory) problems.push(`graphics memory over budget: ${r.summary}`);

  // Regressions against the baseline.
  const rows = [];
  const check = (label, before, after) => {
    if (typeof before !== 'number' || typeof after !== 'number' || before <= 0 || after <= 0) {
      rows.push([label, fmt(before), fmt(after), '']);
      return;
    }
    const delta = after - before;
    const percent = (100 * delta) / before;
    const worse = delta > NOISE_MS && percent > tolerancePercent;
    rows.push([label, fmt(before), fmt(after), `${delta >= 0 ? '+' : ''}${delta.toFixed(2)} ms (${percent >= 0 ? '+' : ''}${percent.toFixed(1)}%)${worse ? '  REGRESSION' : ''}`]);
    if (worse) problems.push(`${label} regressed ${percent.toFixed(1)}% (${fmt(before)} → ${fmt(after)} ms)`);
  };
  const countCheck = (label, before, after) => {
    if (typeof before !== 'number' || typeof after !== 'number') { rows.push([label, fmtCount(before), fmtCount(after), '']); return; }
    const worse = after - before >= HITCH_COUNT && after > before * 1.5;
    rows.push([label, fmtCount(before), fmtCount(after), `${after - before >= 0 ? '+' : ''}${after - before}${worse ? '  REGRESSION' : ''}`]);
    if (worse) problems.push(`${label} grew from ${before} to ${after}`);
  };
  const bt = baseline.total ?? {}, rt = run.total ?? {};
  countCheck('total frames over 33.3 ms', bt.framesOver33_3Ms, rt.framesOver33_3Ms);
  rows.push(['total frames over 16.7 ms', fmtCount(bt.framesOver16_7Ms), fmtCount(rt.framesOver16_7Ms), '']);
  rows.push(['total worst frame', fmt(bt.maxMs), fmt(rt.maxMs), '']);
  check('total frame p50', bt.p50Ms, rt.p50Ms);
  check('total frame p95', bt.p95Ms, rt.p95Ms);
  check('total frame p99', bt.p99Ms, rt.p99Ms);
  check('total GPU p95', bt.gpuP95Ms, rt.gpuP95Ms);
  const legs = new Map((baseline.legs ?? []).map((l) => [l.name, l.stats]));
  for (const leg of run.legs ?? []) {
    const before = legs.get(leg.name);
    if (!before) { notes.push(`leg ${leg.name} is new (not in the baseline)`); continue; }
    check(`${leg.name} frame p95`, before.p95Ms, leg.stats.p95Ms);
    rows.push([`${leg.name} worst frame`, fmt(before.maxMs), fmt(leg.stats.maxMs), '']);
  }
  return { problems, notes, rows };
}

const HITCH_COUNT = 5;

function fmtCount(v) {
  return typeof v === 'number' ? String(v) : '-';
}

/** The run's own extra numbers (task 4.36 B0): how it was set up, the worker's tick, the saves, the open time. */
export function describeRun(report) {
  const r = report.run;
  if (!r) return '';
  const parts = [`speed ${r.speed ?? 1}`, r.startedAt ? `from ${r.startedAt}` : '', r.warmup === false ? 'cold' : '', r.pointer ? 'pointer' : ''];
  if (r.tickMeanMicros) parts.push(`tick mean ${r.tickMeanMicros} µs, p99 median ${r.tickP99MicrosP50} µs, worst ${r.tickP99MicrosMax} µs`);
  if (r.hoursCrossed) parts.push(`${r.hoursCrossed} game hours crossed`);
  if (r.openSeconds) parts.push(`opened in ${r.openSeconds.toFixed(1)} s`);
  if (r.saveMs?.length) parts.push(`saves ${r.saveMs.map((v) => v.toFixed(0)).join(', ')} ms`);
  if (r.saveReopen) parts.push(`reopened: ${r.saveReopen}`);
  if (r.saveTotalMs?.some((v) => v > 0)) parts.push(`(in all, the task included: ${r.saveTotalMs.map((v) => v.toFixed(0)).join(', ')} ms)`);
  return parts.filter(Boolean).join('; ');
}

function fmt(v) {
  return typeof v === 'number' ? v.toFixed(2) : '-';
}

function main(argv) {
  const args = argv.slice(2);
  let tolerance = 10;
  let referencePath = null;
  const ref = args.indexOf('--reference');
  if (ref >= 0) { referencePath = args[ref + 1]; args.splice(ref, 2); }
  const t = args.indexOf('--tolerance');
  if (t >= 0) { tolerance = Number(args[t + 1]); args.splice(t, 2); }
  if (args.length !== 2 || !Number.isFinite(tolerance)) {
    console.error('Usage: node tools/perf/compare.mjs <baseline.json> <run.json> [--tolerance <percent>] [--reference <reference.json>]');
    return 2;
  }
  const [baselinePath, runPath] = args;
  const baseline = JSON.parse(readFileSync(baselinePath, 'utf8'));
  const run = JSON.parse(readFileSync(runPath, 'utf8'));
  const { problems, notes, rows } = compare(baseline, run, tolerance);

  console.log(`Baseline: ${path.basename(baselinePath)}  ${baseline.quality}  commit ${String(baseline.commit).slice(0, 7)}${baseline.commitDirty ? '+' : ''}  ${baseline.gpu}`);
  console.log(`Run:      ${path.basename(runPath)}  ${run.quality}  commit ${String(run.commit).slice(0, 7)}${run.commitDirty ? '+' : ''}  ${run.gpu}`);
  console.log(`          ${run.result?.summary ?? ''}`);
  const runLine = describeRun(run);
  if (runLine) console.log(`          ${runLine}`);
  const reference = referencePath ? JSON.parse(readFileSync(referencePath, 'utf8')) : null;
  const refRows = reference ? new Map(compare(reference, run, tolerance).rows.map((row) => [row[0], row])) : null;
  if (reference) console.log(`Reference: ${path.basename(referencePath)}  commit ${String(reference.commit).slice(0, 7)} (fixed; informs, never fails)`);
  const width = Math.max(...rows.map((row) => row[0].length));
  console.log(`\n${'metric'.padEnd(width)}  ${reference ? 'reference  ' : ''}baseline      run  change${reference ? '  (since the reference)' : ''}`);
  for (const [label, before, after, change] of rows) {
    const r = refRows?.get(label);
    const since = r ? `  (${r[3].replace('  REGRESSION', '') || '-'})` : '';
    console.log(`${label.padEnd(width)}  ${reference ? (r ? r[1] : '-').padStart(9) + '  ' : ''}${before.padStart(8)} ${after.padStart(8)}  ${change}${since}`);
  }
  for (const note of notes) console.log(`note: ${note}`);
  if (problems.length) {
    console.log(`\nFAIL (${problems.length}):`);
    for (const p of problems) console.log(`  - ${p}`);
    return 1;
  }
  console.log('\nPASS: within budget and within the tolerance of the baseline.');
  return 0;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exitCode = main(process.argv);
}
