// The snow guns' map pins (task 4.16 commit 3; the owner approved the symbols and the white pin on 2026-12-06, symbol gate
// rounds 1 and 2): a white disc with the gun's side profile in dark, a ring in the status colour and a thin dark edge,
// 30 px across; a white badge with a red "!" at its upper right for a supply problem; 15 % larger with a white casing when
// hovered; and the far-away dot. The guns' profiles come from the mockup's m-gun-* symbols
// (docs/plans/prototypes/ui-layout.html: each drawn as it sits inside the 30 px pin).
//
// Every pin is baked whole, in its final colours, at twice its screen size: one 96 px cell per pin (48 screen pixels, the
// pin in the middle), 8 cells a row, in SnowGunIconsView.CellOf's order:
//   cell = symbol + 4 * light + 12 * alert + 24 * hovered     (symbol: stick, ground, fan on its carriage, fan on its tower;
//                                                              light: green, yellow, red)
//   then the three far dots (green, yellow, red),
//   then the three dots with a "!" badge (Bug Bash 2 BB123: Settings > Interface > Snow gun icons > Dots).
// Rendered by headless Edge (tools/brand/edge.mjs); imported sRGB with alpha as transparency, no compression.
// Re-run after changing a symbol or a number here: node tools/ui-parity/gun-icons.mjs
import { readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { evaluate, launch } from '../brand/edge.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const html = readFileSync(path.join(root, 'docs/plans/prototypes/ui-layout.html'), 'utf8');
const out = path.join(root, 'Assets/MountainPlanner/Art/UI/Icons/Resources/MapIcons/SnowGunIcons.png');

const body = (id) => {
  const m = html.match(new RegExp(`<symbol id="${id}" viewBox="0 0 30 30">([\\s\\S]*?)</symbol>`));
  if (!m) throw new Error(`no symbol ${id} (viewBox 0 0 30 30) in the mockup`);
  return m[1];
};
const SYMBOLS = ['m-gun-stick', 'm-gun-ground', 'm-gun-fan', 'm-gun-fan-tower'].map(body);
const LIGHTS = ['#3fbf5a', '#f2c230', '#e0483a'];           // SnowGunIconsView.ColourOf: green, yellow, red
const DARK = '#10161c', DISC = '#f4f6f8', WHITE = '#ffffff', ALERT = '#e0483a';
// The pin, screen pixels: its diameter, dark edge, status ring, the hovered growth and casing, and the badge.
const PIN = 30, EDGE = 1.5, RING = 2.5, GROW = 1.15, CASING = 1.6;
const BADGE_AT = 0.74, BADGE_R = 0.22, BADGE_EDGE = 1.2, BANG = 1.35;
const DOT = 7, DOT_EDGE = 1.25;
const CELL = 96, SCREEN = 48, COLUMNS = 8;                   // a cell holds 48 screen pixels at 2 texels each
const n = (v) => +v.toFixed(3);

const pin = (symbol, light, alert, hovered) => {
  const g = hovered ? GROW : 1, r = PIN * g / 2;
  const bx = r * BADGE_AT, by = -r * BADGE_AT, br = PIN * g * BADGE_R, bh = br * BANG, bw = bh * 0.26;
  let s = '';
  if (hovered) {
    s += `<circle r="${n(r + CASING)}" fill="${WHITE}"/>`;
    if (alert) s += `<circle cx="${n(bx)}" cy="${n(by)}" r="${n(br + BADGE_EDGE + CASING)}" fill="${WHITE}"/>`;
  }
  s += `<circle r="${n(r)}" fill="${DARK}"/><circle r="${n(r - EDGE)}" fill="${light}"/>`
    + `<circle r="${n(r - EDGE - RING * g)}" fill="${DISC}"/>`
    // The symbol is drawn for a 30 px pin about (15, 15): grown with the pin when hovered.
    + `<g transform="scale(${g}) translate(-15 -15)" fill="${DARK}" color="${DARK}">${symbol}</g>`;
  if (alert) {
    s += `<circle cx="${n(bx)}" cy="${n(by)}" r="${n(br + BADGE_EDGE)}" fill="${DARK}"/>`
      + `<circle cx="${n(bx)}" cy="${n(by)}" r="${n(br)}" fill="${WHITE}"/>`
      + `<rect x="${n(bx - bw / 2)}" y="${n(by - bh / 2)}" width="${n(bw)}" height="${n(bh * 0.62)}" rx="${n(bw / 2)}" fill="${ALERT}"/>`
      + `<circle cx="${n(bx)}" cy="${n(by + bh / 2 - bw / 2)}" r="${n(bw / 2)}" fill="${ALERT}"/>`;
  }
  return s;
};
const dot = (light) => `<circle r="${n(DOT / 2 + DOT_EDGE)}" fill="${DARK}" fill-opacity="0.92"/><circle r="${n(DOT / 2)}" fill="${light}"/>`;
// 48 screen pixels about the pin's centre, at 2 texels a pixel.
// A dot with the pin's "!" badge at its upper right, the badge small enough to leave the dot's colour showing.
const DOT_BADGE_R = 3.4, DOT_BADGE_AT = 4.6;
const dotAlert = (light) => {
  const bx = DOT_BADGE_AT, by = -DOT_BADGE_AT, bh = DOT_BADGE_R * BANG, bw = bh * 0.3;
  return dot(light) + `<circle cx="${n(bx)}" cy="${n(by)}" r="${n(DOT_BADGE_R + 0.9)}" fill="${DARK}"/>`
    + `<circle cx="${n(bx)}" cy="${n(by)}" r="${n(DOT_BADGE_R)}" fill="${WHITE}"/>`
    + `<rect x="${n(bx - bw / 2)}" y="${n(by - bh / 2)}" width="${n(bw)}" height="${n(bh * 0.62)}" rx="${n(bw / 2)}" fill="${ALERT}"/>`
    + `<circle cx="${n(bx)}" cy="${n(by + bh / 2 - bw / 2)}" r="${n(bw / 2)}" fill="${ALERT}"/>`;
};
const svg = (inner) => `<svg xmlns="http://www.w3.org/2000/svg" width="${CELL}" height="${CELL}" `
  + `viewBox="${-SCREEN / 2} ${-SCREEN / 2} ${SCREEN} ${SCREEN}">${inner}</svg>`;

const cells = [];
for (const hovered of [false, true]) for (const alert of [false, true]) for (const light of LIGHTS) for (const symbol of SYMBOLS)
  cells.push(svg(pin(symbol, light, alert, hovered)));
for (const light of LIGHTS) cells.push(svg(dot(light)));
for (const light of LIGHTS) cells.push(svg(dotAlert(light)));
const rows = Math.ceil(cells.length / COLUMNS);

const b = await launch();
try {
  const png = await evaluate(b, `(async () => {
    const cells = ${JSON.stringify(cells)};
    const load = (s) => new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = no;
      i.src = 'data:image/svg+xml;base64,' + btoa(s); });
    const out = new OffscreenCanvas(${CELL * COLUMNS}, ${CELL} * ${rows}); const o = out.getContext('2d');
    // Upright as drawn: Unity puts the PNG's top row at v = 1, and SnowGunIconsView maps a cell's top to its quad's top.
    for (let k = 0; k < cells.length; k++) o.drawImage(await load(cells[k]), (k % ${COLUMNS}) * ${CELL}, Math.floor(k / ${COLUMNS}) * ${CELL});
    const blob = await out.convertToBlob({ type: 'image/png' });
    const bytes = new Uint8Array(await blob.arrayBuffer());
    let bin = ''; for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
    return btoa(bin);
  })()`);
  writeFileSync(out, Buffer.from(png, 'base64'));
  console.log(`${cells.length} cells, ${COLUMNS} x ${rows} of ${CELL} px -> ${path.relative(root, out)}`);
} finally {
  await b.close();
}
