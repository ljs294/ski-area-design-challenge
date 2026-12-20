// The picture check (game audit, step 0): two folders of same-named PNGs, compared pixel by pixel, so "the same
// picture" is a number. For each pair: the mean and the worst difference of any channel (0-255) and the share of
// pixels more than --pixel apart. A pair fails when its mean is over --mean or that share is over --share.
// Two untouched runs of the same views give the noise floor (moving snow, twinkle, skiers); a same-picture change
// has to stay inside it. No dependencies: PNGs are read with Node's own zlib (8-bit grey, RGB or RGBA, not interlaced:
// what Unity's ScreenCapture writes).
// Usage: node tools/perf/pictures.mjs <before folder> <after folder> [--mean 0.5] [--share 0.001] [--pixel 8] [--only text]
// Exit code: 0 when every pair passes, 1 when a pair fails or has no partner, 2 on a tool error.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import process from 'node:process';
import { inflateSync } from 'node:zlib';

/** Decodes a PNG to { width, height, channels, data } with 8 bits a channel. */
export function readPng(file) {
  const b = readFileSync(file);
  if (b.readUInt32BE(0) !== 0x89504e47 || b.readUInt32BE(4) !== 0x0d0a1a0a) throw new Error(`${file}: not a PNG`);
  let width = 0, height = 0, channels = 0;
  const parts = [];
  for (let at = 8; at < b.length;) {
    const size = b.readUInt32BE(at), type = b.toString('latin1', at + 4, at + 8);
    if (type === 'IHDR') {
      width = b.readUInt32BE(at + 8);
      height = b.readUInt32BE(at + 12);
      const depth = b[at + 16], colour = b[at + 17], interlace = b[at + 20];
      channels = { 0: 1, 2: 3, 4: 2, 6: 4 }[colour] ?? 0;
      if (depth !== 8 || channels === 0 || interlace !== 0)
        throw new Error(`${file}: only 8-bit grey, RGB or RGBA without interlace is read (depth ${depth}, colour ${colour})`);
    } else if (type === 'IDAT') parts.push(b.subarray(at + 8, at + 8 + size));
    else if (type === 'IEND') break;
    at += 12 + size;
  }
  const raw = inflateSync(Buffer.concat(parts));
  const row = width * channels, data = Buffer.alloc(row * height);
  for (let y = 0; y < height; y++) {
    const filter = raw[y * (row + 1)], src = y * (row + 1) + 1, dst = y * row;
    for (let x = 0; x < row; x++) {
      const left = x >= channels ? data[dst + x - channels] : 0;
      const up = y > 0 ? data[dst + x - row] : 0;
      const corner = x >= channels && y > 0 ? data[dst + x - row - channels] : 0;
      let add = 0;
      if (filter === 1) add = left;
      else if (filter === 2) add = up;
      else if (filter === 3) add = (left + up) >> 1;
      else if (filter === 4) {
        const p = left + up - corner, a = Math.abs(p - left), c = Math.abs(p - up), d = Math.abs(p - corner);
        add = a <= c && a <= d ? left : c <= d ? up : corner;
      } else if (filter !== 0) throw new Error(`${file}: unknown row filter ${filter}`);
      data[dst + x] = (raw[src + x] + add) & 255;
    }
  }
  return { width, height, channels, data };
}

/** The mean and worst channel difference of two pictures, and the share of pixels more than `pixel` apart. */
export function difference(a, b, pixel) {
  if (a.width !== b.width || a.height !== b.height) return { sizeDiffers: true, mean: 255, worst: 255, share: 1 };
  const colours = Math.min(a.channels === 2 ? 1 : Math.min(a.channels, 3), b.channels === 2 ? 1 : Math.min(b.channels, 3));
  let sum = 0, worst = 0, over = 0;
  const count = a.width * a.height;
  for (let i = 0; i < count; i++) {
    let most = 0;
    for (let c = 0; c < colours; c++) {
      const d = Math.abs(a.data[i * a.channels + c] - b.data[i * b.channels + c]);
      sum += d;
      if (d > most) most = d;
    }
    if (most > worst) worst = most;
    if (most > pixel) over++;
  }
  return { sizeDiffers: false, mean: sum / (count * colours), worst, share: over / count };
}

function main(argv) {
  const folders = [];
  const limit = { mean: 0.5, share: 0.001, pixel: 8 };
  let only = null;
  for (let i = 0; i < argv.length; i++) {
    const key = argv[i].startsWith('--') ? argv[i].slice(2) : null;
    if (key === 'only') only = argv[++i];
    else if (key && key in limit) limit[key] = Number(argv[++i]);
    else if (key) throw new Error(`unknown option ${argv[i]}`);
    else folders.push(argv[i]);
  }
  if (folders.length !== 2 || folders.some((f) => !existsSync(f)) || Object.values(limit).some(Number.isNaN))
    throw new Error('usage: node tools/perf/pictures.mjs <before folder> <after folder> [--mean 0.5] [--share 0.001] [--pixel 8] [--only text]');
  const list = (f) => readdirSync(f).filter((n) => n.toLowerCase().endsWith('.png') && (!only || n.includes(only))).sort();
  const before = list(folders[0]), after = new Set(list(folders[1]));
  let failed = 0;
  console.log(`${'picture'.padEnd(40)} ${'mean'.padStart(7)} ${'worst'.padStart(6)} ${`over ${limit.pixel}`.padStart(9)}`);
  for (const name of before) {
    if (!after.delete(name)) { console.log(`${name.padEnd(40)} no partner in ${folders[1]}`); failed++; continue; }
    const d = difference(readPng(path.join(folders[0], name)), readPng(path.join(folders[1], name)), limit.pixel);
    const bad = d.sizeDiffers || d.mean > limit.mean || d.share > limit.share;
    if (bad) failed++;
    console.log(`${name.padEnd(40)} ${d.mean.toFixed(3).padStart(7)} ${String(d.worst).padStart(6)} ${(d.share * 100).toFixed(3).padStart(8)}%${d.sizeDiffers ? '  SIZE DIFFERS' : bad ? '  DIFFERENT' : ''}`);
  }
  for (const name of after) { console.log(`${name.padEnd(40)} no partner in ${folders[0]}`); failed++; }
  console.log(failed === 0 ? `\nSAME (${before.length} pictures; mean ≤ ${limit.mean}, over ${limit.pixel} on ≤ ${limit.share * 100}% of pixels)` : `\nDIFFERENT (${failed})`);
  return failed === 0 ? 0 : 1;
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'))) {
  try {
    process.exit(main(process.argv.slice(2)));
  } catch (e) {
    console.error(e.message);
    process.exit(2);
  }
}
