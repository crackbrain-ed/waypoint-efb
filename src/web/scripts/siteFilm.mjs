// The film at the top of the website: its second half is the built program's own pages, on a flight from Sofia to Amsterdam (filmFlight.mjs). Each
// page is opened as for the pictures (held.mjs lets no request out and nothing be sent) and read as words, shapes and signs (filmRead.mjs), so it
// stays sharp at every size and the line can move. filmDraw.mjs writes them into docs/index.html, between two marks; the player stands there too.
//
//   node scripts/siteFilm.mjs                         writes the pages into docs/index.html
//   node scripts/siteFilm.mjs --exe <WayPoint.App.exe>  from a program built elsewhere
//   node scripts/siteFilm.mjs --shots <folder>        a picture of each page as the program draws it, to hold the film against; writes nothing else
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { startEdge } from './edge.mjs';
import { drawFilm } from './filmDraw.mjs';
import { PAGES, setup } from './filmFlight.mjs';
import { readPage } from './filmRead.mjs';
import { atSize, guard, hasRead, openHeld } from './held.mjs';
import { saidWrong } from './saidWrong.mjs';
import { startProgram } from './views.mjs';

const { values: { exe, shots } } = parseArgs({ options: { exe: { type: 'string' }, shots: { type: 'string' } } });
/** The window of the program for a wide page, for a tablet and for a phone. The film shows it down to `low`, and from
 * `from` to `to`, where the page's own words begin and end: so they stand on the column of the website. */
const CUTS = { wide: { size: [1200, 570], low: 570, to: 1160 }, mid: { size: [860, 640], low: 590, to: 832 }, small: { size: [760, 640], low: 600, to: 732 }, phone: { size: [350, 760], low: 570, from: 18, to: 332 } };

const wrongs = [], pages = {}, program = await startProgram({ exe });
let edge;
try {
  edge = await startEdge({ args: ['--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb'] });
  const { page: tab } = edge, now = { answers: {}, count: new Map(), asking: new Map() };
  await guard(tab, program.url, now, (why) => wrongs.push(why));
  await tab.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await tab.send('Emulation.setTimezoneOverride', { timezoneId: 'Europe/Amsterdam' });
  await tab.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: 'dark' }] });
  for (const [cut, { size: [width, height], low }] of Object.entries(CUTS)) for (const [name, make] of Object.entries(PAGES)) {
    const held = { ...make(cut === 'phone'), flat: undefined, hides: undefined };
    held.answers = { ...held.answers, setup: setup(held) };
    await tab.size(width, height, width <= 700);
    await openHeld(tab, program.url, held, now);
    await atSize(tab, program.url, held, now, true);
    await hasRead(tab, now);
    await tab.evaluate(`(async () => { await document.fonts.ready; await new Promise((ok) => setTimeout(ok, 1200)); for (const a of document.getAnimations()) { if (a.effect.getComputedTiming().endTime === Infinity) { a.pause(); a.currentTime = 400; } else a.finish(); } await new Promise((ok) => setTimeout(ok, 100)); })()`);
    wrongs.push(...saidWrong(await tab.evaluate('document.body.innerText')).map((why) => `${name}: ${why}`));
    if (shots) { mkdirSync(resolve(shots), { recursive: true }); writeFileSync(join(resolve(shots), `${cut}-${name}.png`), await tab.shot()); }
    (pages[cut] ??= {})[name] = await tab.evaluate(`(${readPage})(${JSON.stringify({ low, foot: ['ready', 'cruise'].includes(name), clock: ['ready', 'cruise'].includes(name) })})`);
    console.log(`ok   ${cut} ${name}: ${pages[cut][name].parts.length} parts`);
  }
} finally {
  await edge?.stop();
  await program.stop();
}
for (const why of new Set(wrongs)) console.log(`FAIL ${why}`);
if (wrongs.length) process.exit(1);
if (shots) writeFileSync(join(resolve(shots), 'pages.json'), JSON.stringify(pages));
else {
  const at = fileURLToPath(new URL('../../../docs/index.html', import.meta.url)), html = readFileSync(at, 'utf8');
  const [FROM, TO] = ['<!-- film: written by src/web/scripts/siteFilm.mjs -->', '<!-- /film -->'];
  if (!html.includes(FROM) || !html.includes(TO)) throw new Error('docs/index.html has no place for the film');
  const film = drawFilm(pages, readFileSync(new URL('../../../design-system/line/icons.js', import.meta.url), 'utf8'), CUTS);
  writeFileSync(at, html.slice(0, html.indexOf(FROM) + FROM.length) + film + html.slice(html.indexOf(TO)));
  console.log(`ok   the film: ${Math.round(film.length / 1024)} KB`);
}
