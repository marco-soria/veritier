// Renders the icons that browsers and phones ask for, and the picture that GitHub shows with a link, from public/favicon.svg.
// Run it after a change of that file: `node scripts/render-icons.mjs`. It uses the Chromium of Playwright (see scripts/e2e.ps1).
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = dirname(dirname(fileURLToPath(import.meta.url)));
const web = join(root, 'src/frontend/veritier-web');
const { chromium } = createRequire(join(web, 'package.json'))('@playwright/test');

const svg = readFileSync(join(web, 'public/favicon.svg'), 'utf8');
const background = '#09090b';
const icon = (size) => `<style>body{margin:0}svg{display:block;width:${size}px;height:${size}px}</style>${svg}`;

const browser = await chromium.launch();
const page = await browser.newPage();

/** The corners of the tile are transparent, or filled when there is a background: iOS cuts its own. */
async function render(html, width, height, filled) {
  await page.setViewportSize({ width, height });
  await page.setContent(filled ? `<style>html{background:${background}}</style>${html}` : html);
  return page.screenshot({ omitBackground: !filled });
}

/** An .ico is a directory of PNG files: 6 bytes, then 16 for each one, then the files. */
function ico(images) {
  const directory = Buffer.alloc(6 + 16 * images.length);
  directory.writeUInt16LE(1, 2);
  directory.writeUInt16LE(images.length, 4);
  let offset = directory.length;
  images.forEach(({ size, png }, index) => {
    const entry = 6 + 16 * index;
    directory.writeUInt8(size, entry);
    directory.writeUInt8(size, entry + 1);
    directory.writeUInt16LE(1, entry + 4);
    directory.writeUInt16LE(32, entry + 6);
    directory.writeUInt32LE(png.length, entry + 8);
    directory.writeUInt32LE(offset, entry + 12);
    offset += png.length;
  });
  return Buffer.concat([directory, ...images.map(({ png }) => png)]);
}

const images = [];
for (const size of [16, 32, 48]) {
  images.push({ size, png: await render(icon(size), size, size, false) });
}
writeFileSync(join(web, 'public/favicon.ico'), ico(images));
writeFileSync(join(web, 'public/apple-touch-icon.png'), await render(icon(180), 180, 180, true));

const preview = `<style>
  body { margin: 0; height: 640px; display: flex; flex-direction: column; justify-content: center; gap: 40px; padding: 0 110px;
    box-sizing: border-box; color: #fafafa; font-family: system-ui, sans-serif }
  div { display: flex; align-items: center; gap: 36px; font-size: 128px; font-weight: 700 }
  svg { width: 150px; height: 150px }
  p { margin: 0; font-size: 38px; color: #9f9fa9 }
</style><div>${svg}<span>VeriTier</span></div>
<p>KYC/AML onboarding, four-eyes approval, verifiable audit trail</p>`;
mkdirSync(join(root, 'docs/images'), { recursive: true });
writeFileSync(join(root, 'docs/images/social-preview.png'), await render(preview, 1280, 640, true));

await browser.close();
