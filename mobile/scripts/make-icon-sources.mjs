// mobile/scripts/make-icon-sources.mjs
// Renders the store icon / adaptive icon / splash sources (mobile/assets/*.png) from the Finbuu mark
// (same geometry as public/img/finbuu-mark.svg). Then `npm run assets` generates every platform size.
import sharp from 'sharp';
import { mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const out = resolve(dirname(fileURLToPath(import.meta.url)), '..', 'assets');
mkdirSync(out, { recursive: true });
const NAVY = '#1d2b53', NIGHT = '#0a1029', GOLD = '#ffb703';

// coin + "F" glyph in a 64x64 box (no background)
const glyph = (fg = NAVY) => `
  <circle cx="32" cy="32" r="21" fill="${GOLD}"/>
  <circle cx="32" cy="32" r="17.2" fill="none" stroke="${fg}" stroke-opacity=".16" stroke-width="1.4"/>
  <rect x="25.5" y="19" width="6.6" height="26" rx="2.2" fill="${fg}"/>
  <rect x="25.5" y="19" width="17" height="6.6" rx="2.2" fill="${fg}"/>
  <rect x="25.5" y="29.4" width="12" height="6" rx="2.2" fill="${fg}"/>`;

// size: canvas px; scale: share of the canvas the 42px coin should cover; bg: null = transparent
const svg = (size, scale, bg) => {
  const s = (size * scale) / 42, off = size / 2 - 32 * s;
  return Buffer.from(`<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 ${size} ${size}">
    ${bg ? `<rect width="${size}" height="${size}" fill="${bg}"/>` : ''}
    <g transform="translate(${off} ${off}) scale(${s})">${glyph()}</g></svg>`);
};

const jobs = [
  ['icon-only.png', svg(1024, 0.72, NAVY)],          // iOS / legacy: full-bleed square, the OS rounds the corners
  ['icon-foreground.png', svg(1024, 0.50, null)],    // Android adaptive: keep inside the 66% safe zone
  ['icon-background.png', svg(1024, 0, NAVY).toString().replace(/<g[\s\S]*<\/g>/, '')],
  ['splash.png', svg(2732, 0.20, NAVY)],
  ['splash-dark.png', svg(2732, 0.20, NIGHT)]
];
for (const [name, src] of jobs) {
  await sharp(Buffer.isBuffer(src) ? src : Buffer.from(src)).png().toFile(resolve(out, name));
  console.log('wrote', name);
}
