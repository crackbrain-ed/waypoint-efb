// The pictures of the website and the README, taken from the built program with its example flight, in headless Edge. No other picture belongs there.
// They show the flight of the film at the top of the website, from Sofia to Amsterdam (filmFlight.mjs).
// It only reads: scripts/held.mjs lets no request out and nothing be sent. The program runs with a folder and a port of its own.
// The greeting never has a name, and no path of this PC and no sign-in is on any page: what is shown is the invented data of src/testing.
//
//   node scripts/sitePictures.mjs                       every picture into docs/img
//   node scripts/sitePictures.mjs --only cruise [flows]  only these
//   node scripts/sitePictures.mjs --exe <WayPoint.App.exe>  from a program built elsewhere
//   node scripts/sitePictures.mjs --out <folder>         to look at first
//
// The new pages are asked for with ?look=line, in one place: openHeld in scripts/held.mjs. Once they are the only ones, that line changes and nothing here.
// Take them again right before a release: they show the pages as they were on the day they were taken.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { pageViews } from '../src/testing/pageViews.ts';
import { catalogueFor } from '../src/testing/plugins.ts';
import { load, loadSetup } from '../src/testing/snapshots.ts';
import { aircraftSeen } from '../src/ui/gallery/readable.ts';
import { startEdge } from './edge.mjs';
import { before, cruising, flownAlready, named, ready } from './filmFlight.mjs';
import { atSize, guard, hasRead, openHeld } from './held.mjs';
import { saidWrong } from './saidWrong.mjs';
import { startProgram } from './views.mjs';

/** The sizes the page has them in: a window on the PC, and a phone. */
const SIZES = { wide: [1280, 800], phone: [390, 844] };
const place = (name) => ({ press: '.wl-nav-rail__place', text: name });
/** The page as the program draws it: with its sky, and with nothing hidden, which some scenes have for their own reasons. */
const real = (held, more = {}) => ({ ...held, flat: undefined, hides: undefined, tiles: undefined, says: undefined, ...more });
/** The accounts and apps of an airline flight, all set up, as the core answers. */
const setUp = () => {
  const view = loadSetup('vamsys-connections-pegasus');
  Object.assign(view, { bookForMe: true, makePlan: true });
  for (const line of Object.values(view.flows).flat()) if (['vamsys', 'simbrief'].includes(line.id)) { line.byWayPoint = true; line.control.on = true; }
  return view;
};
/** The apps start, booked for the plan's own time, with the network's answer: the snapshot of that moment has a later time of the pilot's and no answer. */
const starting = () => {
  const held = real(pageViews.starting.start()), { flight } = held.told, { network } = pageViews.dispatch.filed().told.flight;
  flight.values.departureTime.value = flight.plan.times.offBlocks;
  flight.network = { ...network, filing: { ...network.filing, differences: [] } };
  return held;
};
const signedIn = { vamsys: 'signedIn', simbrief: 'signedIn', vatsim: 'signedIn' };
/** Flows before a flight, with everything switched on. */
const flows = () => {
  const setup = setUp(), told = load('start-empty');
  return { told: { ...told, flight: null, sessions: signedIn, setup: { ...told.setup, featured: 'vamsysVatsim' } }, until: '.wl-nav-rail', presses: [place('Flows'), { wait: '.wl-step-list__step' }],
    answers: { setup, 'plugins?with=page': catalogueFor(setup, signedIn) } };
};
/** Settings during the example flight, scrolled to this heading. The plugins are those the program itself has. */
const settings = (heading) => {
  const { told, until } = cruising(372);
  return { told: { ...told, sessions: signedIn }, until, presses: [place('Settings'), { wait: '[data-press^="plg."]' }], to: { heading, gap: 24 }, answers: { setup: setUp() } };
};

const PICTURES = {
  ready: () => real(ready()),
  dispatch: () => named(starting()),
  cruise: () => real(cruising(before('RDG'), pageViews.cruise.flying(), true)),
  away: () => real(cruising(151, pageViews.away.away())),
  debrief: () => real(flownAlready(pageViews.debrief.done())),
  flows,
  insights: () => real(flownAlready(pageViews.insights.last())),
  plugins: () => settings('Plugins'),
  notifications: () => settings('Notifications'),
};

const { values: { exe, out, only } } = parseArgs({ allowPositionals: false, options: { exe: { type: 'string' }, out: { type: 'string' }, only: { type: 'string', multiple: true } } });
const names = only ?? Object.keys(PICTURES), strange = names.filter((n) => !PICTURES[n]);
if (strange.length) { console.log(`no picture ${strange.join(', ')}: there are ${Object.keys(PICTURES).join(', ')}`); process.exit(1); }
const folder = out ? resolve(out) : fileURLToPath(new URL('../../../docs/img/', import.meta.url));
mkdirSync(folder, { recursive: true });

/** Everything that moves is brought to its end, or to one moment of what never ends. */
const stand = `(async () => {
  await document.fonts.ready;
  const drawn = () => new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); });
  await drawn();
  for (const a of document.getAnimations()) { if (a.effect.getComputedTiming().endTime === Infinity) { a.pause(); a.currentTime = 400; } else a.finish(); }
  await drawn();
})()`;

const wrongs = [], program = await startProgram({ exe });
let edge;
try {
  edge = await startEdge({ args: ['--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb'] });
  const { page } = edge, now = { answers: {}, count: new Map(), asking: new Map() };
  await guard(page, program.url, now, (why) => wrongs.push(why));
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await page.send('Emulation.setTimezoneOverride', { timezoneId: 'Europe/Amsterdam' });
  await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: 'dark' }] });
  for (const name of names) for (const [kind, [width, height]] of Object.entries(SIZES)) {
    const held = PICTURES[name]();
    // The program's own answer has the PC's setup; a page always gets one from here, with no name in it.
    held.answers = { ...held.answers, setup: { ...(held.answers?.setup ?? loadSetup('done')), callMe: null } };
    await page.size(width, height, width <= 700);
    await openHeld(page, program.url, held, now);
    await atSize(page, program.url, held, now, true);
    await hasRead(page, now);
    await page.evaluate(stand);
    wrongs.push(...saidWrong(await page.evaluate('document.body.innerText')).map((why) => `${name}: ${why}`));
    wrongs.push(...(await page.evaluate(`(${aircraftSeen})()`)).map((why) => `${name} ${width} by ${height}: ${why}`));
    if (wrongs.length) break;
    writeFileSync(join(folder, `${name}${kind === 'phone' ? '-phone' : ''}.png`), await page.shot());
    console.log(`ok   ${name} ${width} by ${height}`);
  }
} finally {
  await edge?.stop();
  await program.stop();
}
for (const why of new Set(wrongs)) console.log(`FAIL ${why}`);
process.exit(wrongs.length ? 1 : 0);
