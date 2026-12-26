// Every place of the page and how to get there, with the program that shows it: shared by the responsive check and the
// check for stacked panels.
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { someApproaches } from '../src/testing/approaches.ts';
import { catalogueFor, cataloguePage, ownProfiles } from '../src/testing/plugins.ts';
import { ended, gone, sleep } from './edge.mjs';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', '..');

let dressed = (s) => s;

const freePort = () => new Promise((ok) => {
  const s = createServer();
  s.listen(0, '127.0.0.1', () => { const { port } = s.address(); s.close(() => ok(port)); });
});

const DRAWN = ['tokens.css', 'components.css', 'icons.js', 'skylines.js', 'wallpapers', 'fonts', 'line'].map((f) => `design-system/${f}`);
/** The newest of the files a build is made of. The scripts of this folder, the tests and the kept pictures are none of them. */
const newest = (...parts) => parts.flatMap((folder) => statSync(join(root, folder)).isFile() ? [join(root, folder)] : readdirSync(join(root, folder), { recursive: true, withFileTypes: true })
  .filter((f) => f.isFile() && !/[\\/](node_modules|dist|bin|obj|scripts|testing|gallery-shots)([\\/]|$)/.test(f.parentPath) && !/\.(test\.m?[jt]s|md)$/.test(f.name))
  .map((f) => join(f.parentPath, f.name))).reduce((last, file) => { const at = statSync(file).mtimeMs; return at > last.at ? { at, file } : last; }, { at: 0 });
/** A check of an older program says nothing of today's: it stops, and names the file that is newer. */
function current(folder) {
  for (const [made, ...from] of [
    ['WayPoint.App.dll', 'src/WayPoint.App'], ['WayPoint.Core.dll', 'src/WayPoint.Core'],
    ['wwwroot/index.html', 'src/web', ...DRAWN], ['wwwroot/tablet/index.html', 'src/web', ...DRAWN], ['tablet-package/waypoint-toolbar/manifest.json', 'tablet'],
  ]) {
    const { at, file } = newest(...from);
    if (!existsSync(join(folder, made)) || statSync(join(folder, made)).mtimeMs < at) throw new Error(`the built program is older than ${relative(root, file)}: run dotnet.exe build first`);
  }
}

/** The cores a run and what it starts may use: on the fast ones four starts of the program fell over, on these none. Why is not proven. */
export const CORES = 0xFFFF00;
let bound = false;
/** Puts this run on those cores; every program it starts from then on is on them too. A PC that has none of them stays as it is. */
export function onSmallCores() {
  if (bound) return;
  bound = true;
  const said = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command',
    `$p = Get-Process -Id ${process.pid}; $m = [int64]$p.ProcessorAffinity -band ${CORES}; if ($m) { $p.ProcessorAffinity = [IntPtr]$m }; 'done'`], { windowsHide: true, encoding: 'utf8' });
  if (!said.stdout?.includes('done')) throw new Error(`the run could not be put on the small cores: ${said.stderr}`);
}

/**
 * Starts the built program on the example flight. `settings` is added to the pilot's, `logbook` is full, or empty without one.
 * `dress` changes every recorded snapshot the page is fed, so it shows what the settings ask for. `port` starts it where one ran before.
 * `speed` and `from` say how fast the flight goes and at which second it starts, `fixture` which one it is, `more` what else the
 * program is started with. `settings` null: an empty profile, as on the first start. `seen`: its window is drawn on the screen, and answers DevTools.
 * `aside`: as `seen`, on a desktop no screen shows, so nothing comes over what the pilot does: its splash and its window are drawn there. `started` is told its process id at once.
 */
export async function startProgram({ exe: named, settings = {}, logbook = 'full', dress = (s) => s, port, speed = 20, from = 0, seen = false, fixture: flight = join(root, 'tests', 'fixtures', 'example-flight.jsonl'), more = [], aside = false, started } = {}) {
  dressed = dress;
  onSmallCores();
  const exe = named ?? join(root, 'src', 'WayPoint.App', 'bin', 'x64', 'Debug', 'net10.0-windows', 'win-x64', 'WayPoint.App.exe');
  if (!existsSync(exe)) throw new Error(`${exe} is not there: run dotnet.exe build first`);
  if (!named) current(dirname(exe));
  const data = mkdtempSync(join(tmpdir(), 'wp-responsive-'));
  // First run done, with example identities only: the places are what is checked, not the wizard.
  mkdirSync(join(data, 'replay'), { recursive: true });
  if (settings) writeFileSync(join(data, 'replay', 'settings.json'), JSON.stringify({
    stored: true, scenarios: ['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'simbriefOffline', 'justFly'], tools: {},
    simBrief: { kind: 'username', value: 'examplepilot' }, vatsim: { value: '1000001' }, airline: { address: 'https://va.example.com' },
    defaults: 1, ...settings,
  }));
  port ??= await freePort();
  const launcher = join(root, 'tests', 'WayPoint.WindowRounds', 'bin', 'Debug', 'net10.0-windows', 'win-x64', 'WayPoint.WindowRounds.exe');
  if (aside && !existsSync(launcher)) throw new Error(`${launcher} is not there: run dotnet.exe build tests/WayPoint.WindowRounds first`);
  const child = spawn(aside ? launcher : exe, [...(aside ? ['hidden', exe] : []), '--sim', 'fake', '--fixture', flight, '--speed', String(speed), '--from', String(from),
    '--port', String(port), '--data', data, ...(logbook ? ['--logbook', logbook] : []), ...more],
  { stdio: 'ignore', env: { ...process.env, ...((seen || aside) && { WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: '--remote-debugging-port=0' }), ...(!seen && { WAYPOINT_TEST_UNSEEN_WINDOWS: aside ? 'drawn' : '1' }) } });
  started?.(child.pid);
  const url = `http://127.0.0.1:${port}/`;
  for (let i = 0; i < 150; i++) {
    try { if ((await fetch(url)).ok) break; } catch { /* not up yet */ }
    await sleep(200);
  }
  return {
    url,
    folder: dirname(exe),
    data,
    pid: child.pid,
    stop: async () => {
      // The launcher's own program goes with it.
      if (aside && child.exitCode === null) spawnSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' });
      await ended(child);
      gone(data);
    },
  };
}

// In the page: press the control with this text (or aria-label), within the selector.
const press = (text, within = 'body') => `(() => {
  const want = ${JSON.stringify(text)};
  const el = [...document.querySelectorAll(${JSON.stringify(within)} + ' :is(button, a, [role="tab"], [role="button"])')]
    .find((e) => !e.disabled && (e.textContent.trim() === want || e.getAttribute('aria-label') === want));
  if (!el) return false;
  el.click();
  return true;
})()`;

const place = (name) => async (page) => {
  if (!await page.evaluate(press(name, '.wp-nav-rail'))) throw new Error(`no place ${name}`);
  await page.until(`document.querySelector('main h1')?.textContent.trim() === ${JSON.stringify(name)}`, name);
};
const then = (...steps) => async (page) => { for (const s of steps) await s(page); };
const tab = (name) => async (page) => {
  await page.until(press(name), `a tab ${name}`, 10000);
  await sleep(400);
};
const sheet = (label) => async (page) => {
  await page.until(press(label), `a control ${label}`, 10000);
  await page.until(`!!document.querySelector('dialog[open], [role="dialog"]')`, `sheet for ${label}`);
  await sleep(300);
};

const fixture = (path) => JSON.parse(readFileSync(new URL(`../../../tests/fixtures/${path}`, import.meta.url), 'utf8'));

// Feeds the page a recorded snapshot in place of every snapshot from the core, and waits for the selector. `change` sets
// what the recorded one lacks; `answers` are read in place of what the core says at those addresses.
export const fed = (file, selector, change = (s) => s, answers = {}) => async (page) => {
  const recorded = JSON.stringify(dressed(change(fixture(`snapshots/${file}`))));
  const feed = `(() => {
    const recorded = ${JSON.stringify(recorded)};
    // Fly looks at the sign-ins when it opens, and is answered with a snapshot.
    const answers = { '/api/sessions/check': JSON.parse(recorded), ...${JSON.stringify(answers)} };
    const real = window.fetch;
    window.fetch = (url, ...rest) => {
      const at = Object.keys(answers).find((a) => String(url).startsWith(a));
      return at ? Promise.resolve(new Response(JSON.stringify(answers[at]), { headers: { 'Content-Type': 'application/json' } })) : real(url, ...rest);
    };
    const Real = window.WebSocket;
    window.WebSocket = class extends Real {
      set onmessage(handler) {
        super.onmessage = (event) => {
          const message = JSON.parse(event.data);
          handler(message.stage ? { data: recorded } : event);
        };
      }
    };
  })();`;
  const { identifier } = await page.send('Page.addScriptToEvaluateOnNewDocument', { source: feed });
  try {
    await page.go(page.url);
    await page.until(`!!document.querySelector(${JSON.stringify(selector)})`, file, 30000);
    await sleep(500);
  } finally { await page.send('Page.removeScriptToEvaluateOnNewDocument', { identifier }); }
};

// Fly in each scenario, with the directory's names for the example airports.
const cities = { XEXA: 'Exampleton', XEXB: 'Sampleville', XEXC: 'Testford', XEXD: 'Demo Bay', XEXE: 'Mockham' };
const directory = { '/api/airports/names': Object.fromEntries(Object.entries(cities).map(([icao, city]) => [icao, { icao, iata: null, name: null, city, country: null }])) };
export const flyAs = (featured, offer = {}) => (s) => ({
  ...s,
  setup: { ...s.setup, featured, simbrief: 'saved', vatsim: 'saved', airline: 'saved', makePlan: true },
  sessions: { vatsim: 'signedIn' },
  offer: {
    ...s.offer, scan: 'read', lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' },
    aircraft: [{ registration: 'X-EXMP', aircraftType: 'A320', typeFrom: 'found', source: 'livery', livery: null, airline: null }],
    flown: [{ from: 'XEXA', to: 'XEXC', times: 4, last: '2025-12-12', blockMinutes: 85 }, { from: 'XEXA', to: 'XEXE', times: 1, last: '2025-12-02', blockMinutes: null }],
    plan: null,
    ...offer,
  },
});
const out = { state: 'newer', version: '1.0.7', build: 1, newBuild: false, inApp: true, prompt: true, failed: false, checkedAt: '2026-01-10T09:41:00Z', couldNotCheck: false };
/** What the press on "Check SimBrief for a plan" found. */
const found = {
  planLook: { state: 'found', message: null },
  plan: {
    id: '900000007', from: 'XEXA', to: 'XEXD', madeAt: '2026-01-10T09:52:00Z', callsign: 'XMP77', aircraftIcao: 'A320', registration: 'X-EXMP',
    departs: '2026-01-10T10:30:00Z', blockMinutes: 95,
  },
};
/** "Book for me in vAMSYS" is on: the airline's lists are read and shown. */
export const listed = (s) => ({ ...s, lists: { version: '1', at: null }, setup: { ...s.setup, bookForMe: true } });
/** SimBrief's profiles for two invented types, as the core sends them. */
const profiles = (type) => ({ ...directory, '/api/simbrief/profiles': type === 'XTWN'
  ? { state: 'ready', remembered: null, saved: [{ id: '9_9', name: 'My twin, heavier seats' }],
    listed: ['Example Works Twin (MSFS) - Passenger', 'Example Works Twin (MSFS) - Freighter, with a long name that says which engines and which weights', 'Hangar Nine Twin (MSFS) - Passenger',
      'Sample Studio Twin (MSFS 2024) - Passenger', 'Sample Studio Twin (MSFS 2024) - Executive', 'Open Twin Project'].map((name, i) => ({ id: `10_${i}`, name })) }
  : { state: 'ready', remembered: '20_1', saved: [], listed: [{ id: '20_0', name: 'Little Prop Co. (MSFS) - Utility' }, { id: '20_1', name: 'Little Prop Co. (MSFS) - Commuter' }] } });
const ofType = (aircraftType, registration, airline = null) => ({
  lastFlown: registration, kept: undefined,
  aircraft: [{ registration, aircraftType, typeFrom: 'found', source: 'livery', livery: null, airlineCode: airline }, { registration: 'X-OTHR', aircraftType: 'XONE', typeFrom: 'found', source: 'livery', livery: null, airlineCode: null }],
});
const openProfiles = async (page) => {
  await page.until(`!!document.querySelector('[aria-controls="fly-profile-list"]')`, 'the profile');
  await page.evaluate(`document.querySelector('[aria-controls="fly-profile-list"]').click()`);
  await page.until(`!!document.querySelector('#fly-profile-list')`, 'the profiles');
  await sleep(300);
};
/** After Dispatch, the flight still to be booked in vAMSYS: neither airport is known. */
const booking = (ask = {}, read = {}) => (s) => {
  const none = { value: null, source: null, reason: 'notRead' };
  const f = s.flight;
  return { ...s, flight: {
    ...f, start: { ...f.start, from: '', to: null }, values: Object.fromEntries(Object.entries(f.values).map(([k, v]) => [k, k === 'network' ? v : none])),
    planRead: { ...f.planRead, ...read },
    asks: f.asks.map((a) => (a.id === 'makePlan' ? { ...a, ...ask } : { ...a, title: a.title.replace('XEXA', 'your departure airport') })),
  } };
};
const making = (ask = {}, read = {}) => (s) => ({ ...s, flight: {
  ...s.flight, starting: { ...fixture('snapshots/starting-held-booking.json').flight.starting, heldFor: 'plan' }, planRead: { ...s.flight.planRead, ...read }, asks: s.flight.asks.map((a) => (a.id === 'makePlan' ? { ...a, ...ask } : a)),
} });
const notThere = (press) => ({
  title: "The new plan isn't there yet", line: `SimBrief's latest was made 08:12Z, before you pressed Dispatch. Press ${press} again in a moment.`, stalled: true,
  offers: { requestId: '900000004', from: 'XEXB', to: 'XEXC', madeAt: '2026-01-10T08:12:00Z' },
});
const reading = [{ title: 'Reading your plan', line: "wayPoint waits for SimBrief's answer. Nothing to press." }, { state: 'checking' }];
/** The ask with this id in one of wayPoint's window states, with the words the core sends for it. */
const asking = (id, ask, filing) => (s) => ({ ...s, flight: {
  ...s.flight, network: filing ? { ...s.flight.network, filing: { ...s.flight.network.filing, ...filing } } : s.flight.network,
  asks: s.flight.asks.map((a) => (a.id === id ? { ...a, ...ask } : a)),
} });
const takenAsk = { ...fixture('snapshots/vatsim-connect.json').flight.asks.find((a) => a.id === 'connect'),
  state: 'current', title: 'WPT101 is already online, flown by someone else', line: 'wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.', anyway: true };
const filed = { copy: [['callsign', 'XMP12'], ['aircraft type', 'XTWN'], ['departure', 'XEXA'], ['off block', '1030'], ['level', 'F350'], ['route', 'EXMPL UT12 SMPLE UM34 DEMOS'], ['destination', 'XEXB']]
  .map(([name, value]) => ({ name, value })) };
const airlineSays = { ...directory, '/api/airline/': fixture('airline/ready.json') };
export const invented = {
  id: '1', name: 'Invented Evening', kind: 'event', points: 2500, start: '2026-01-10T09:00:00Z', end: '2026-01-10T15:00:00Z',
  airports: ['XEXB'], connected: [], networks: ['VATSIM'], flightTime: null, link: null, vatsimRequired: false,
};
/** Fly with the airline's lists and its events in this state, and the panel open. */
export const events = (airline, networkAt = 'ready') => then(fed('start-recent.json', '#fly-to', both(flyAs('vamsysVatsim'), listed), { ...airlineSays, '/api/events': {
  now: '2026-01-10T10:05:00Z', airline, networkAt, networkReadAt: networkAt === 'ready' ? '2026-01-09T22:10:00Z' : null, network: [], atc: {}, places: { XEXA: [-35, -25], XEXB: [-30.5, -17] },
} }), async (page) => {
  await page.evaluate(`document.querySelector('.fx-events').click()`);
  await page.until(`!!document.querySelector('.wp-events .wp-events__state')`, 'the events panel');
  await sleep(300);
});
const keptRoute = (scenario, more = {}) => ({
  scenario, from: 'XEXA', to: 'XEXB', registration: 'X-EXMP', aircraftType: 'A320', callsign: 'XMP12', departureTime: null, row: null, planId: null, airframe: null, ...more,
});
const EARLY = 'wayPoint read vAMSYS a moment ago. It can read again at 10:06Z.';
/** The airline's lists as read, with what is changed in them. */
export const airlineWith = (change) => ({ ...directory, '/api/airline/': { ...fixture('airline/ready.json'), ...change } });
/** A pilot of several airlines, one with a long name: the pick list and its note stand inside the card, the note under the list. */
const airlines = { name: 'Example International Virtual Airlines', from: 'select', choices: 2, list: [
  { id: '901', name: 'Example International Virtual Airlines', prefix: 'XEXA', current: true }, { id: '902', name: 'Sample Air', prefix: 'XEXB', current: false }] };
const noteUnderList = (card, list) => `(() => { const at = (q) => document.querySelector(q)?.getBoundingClientRect(); const [card, list, note] = [at('${card}'), at('#${list}'), at('#${list}-note')];
  return !!note && note.top >= list.bottom && note.left >= card.left && note.right <= card.right && list.right <= card.right; })()`;
/** The sim linked, with a flight loaded and the aircraft standing at this airport. */
const simAt = (icao) => (s) => ({
  ...s, sim: { ...s.sim, state: 'running', flightLoaded: true, mainMenu: false }, offer: { ...s.offer, from: { icao, source: 'sim' } },
});
/** The first run at its step `presses` along, with the pilot's values saved. */
const firstRun = (...presses) => then(fed('start-empty.json', '.wp-wizard', (s) => ({ ...s, setup: { ...s.setup, stored: false } }),
  { '/api/setup': { ...fixture('setup/vatsim-done.json'), apps: fixture('setup/apps.json').apps }, '/api/history': { state: 'idle', hasId: true, kept: null } }), ...presses.map(tab));
/** Flows with every kind of line: one that can be swapped, and two whose program is not found. */
const everyLine = () => {
  const view = fixture('setup/apps.json');
  for (const line of Object.values(view.flows).flat()) {
    if (line.id === 'volanta') line.control = { kind: 'swap', on: true, enabled: true };
    if (line.id === 'activeSky' || line.id === 'vpilot') line.state = 'missing';
  }
  return view;
};
/** Its tab has the name of a place in the rail. */
const settingsLogbook = async (page) => {
  await page.until(press('Logbook', 'main'), 'the tab Logbook', 10000);
  await page.until(`!!document.querySelector('[aria-label="Backup"] .wp-list-row')`, 'the backup card');
};
const damaged = { state: 'damaged', at: '2026-01-09T21:52:00Z', flights: 41 };
const backups = (notice = null) => ({ on: true, state: 'idle', last: '2026-01-09T21:52:00Z', kept: 10, upgrade: true, notice });
export const both = (...changes) => (s) => changes.reduce((now, change) => change(now), s);
const without = (what) => (s) => ({ ...s, setup: { ...s.setup, [what]: 'none' } });
const pressRow = async (page) => {
  await page.until(`!!document.querySelector('.fx-list [role="radio"]')`, "the airline's flights");
  await page.evaluate(`document.querySelector('.fx-list [role="radio"]').click()`);
  await page.until(`!!document.querySelector('.fx-facts .fx-chip:not(:disabled)')`, 'the aircraft');
  await page.evaluate(`document.querySelector('.fx-facts .fx-chip').click()`);
  await page.until(`!!document.querySelector('.fx-ac')`, "the flight's aircraft");
  await page.evaluate(`document.querySelector('.fx-ac:not([aria-disabled])').click()`);
  await sleep(300);
};
/** Types into To on the pass, and waits for what comes of it. */
const typeTo = (text, selector) => async (page) => {
  await page.until(`!!document.querySelector('.fx-list [role="radio"]')`, 'something to pick');
  await page.evaluate(`document.querySelector('#fly-to').focus()`);
  await page.send('Input.insertText', { text });
  await page.until(`!!document.querySelector(${JSON.stringify(selector)})`, selector);
  await sleep(300);
};
const reportAbout = then(fed('start-empty.json', 'main h1', (s) => s, { '/api/report/facts?kind=problem': fixture('report/facts.json'), '/api/report/facts?kind=idea': fixture('report/facts.json').slice(0, 1) }),
  place('Settings'), tab('About'));
const reported = ['The booking stops', 'I pressed Dispatch. wayPoint opened the booking page and then nothing happened for five minutes.', 'Chose a flight on Fly.'];
/** What the pilot writes into the report's fields, as the page hears it. */
const write = (...texts) => async (page) => {
  await page.evaluate(`(() => {
    document.querySelector('.wp-sheet').addEventListener('click', (e) => { if (e.target.closest('a')) e.preventDefault(); });
    for (const [i, text] of ${JSON.stringify(texts)}.entries()) {
      const field = document.querySelectorAll('.wp-sheet .wp-input')[i];
      Object.getOwnPropertyDescriptor(field.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype, 'value').set.call(field, text);
      field.dispatchEvent(new Event('input', { bubbles: true }));
    }
  })()`);
  await sleep(200);
};
/** The end of a sheet that scrolls, at every width. */
const atEnd = async (page) => {
  await page.evaluate("(() => { const down = () => { const s = document.querySelector('.wp-sheet'); s.scrollTop = s.scrollHeight; }; down(); addEventListener('resize', () => setTimeout(down, 100)); })()");
};
/** The flight on its stand with its Pegasus report open. */
const standing = (report, until = '.ol-open--parked') => fed('plan-on-stand.json', until, (s) => ({ ...s, flight: { ...s.flight, report } }),
  { '/api/flights/': fixture('debriefs/example-vatsim.json') });
/** The logbook with its newest flight's debrief and the last approaches, which the example logbook has no recording for. */
const booked = (name) => (page) => {
  const view = fixture(`insights/${name}.json`);
  view.home.latest = { ...fixture('debriefs/scored.json'), id: view.logbook[0].id };
  return fed('start-recent.json', 'main h1', (s) => s, { '/api/insights/approaches': someApproaches(name === 'one' ? 1 : 10, name === 'one' ? 0 : 2), '/api/insights': view })(page);
};
/** Flows with apps of the pilot's, as the core of a PC and of a phone sends them. */
const withApps = fed('start-recent.json', 'main h1', flyAs('vamsysVatsim'), { '/api/setup': fixture('setup/apps.json') });
const onDevice = (view) => ({ ...view, apps: { ...view.apps, canChange: false, groups: view.apps.groups.map((g) => ({ ...g, apps: g.apps.map(({ options, ...a }) => a) })) } });
/** The app the pilot added, taken off every flow. */
const takenOff = (view) => ({
  ...view, apps: { ...view.apps, groups: view.apps.groups.map((g) => (g.id === 'own' ? { ...g, apps: g.apps.map((a) => ({ ...a, on: false })) } : g)) },
  flows: Object.fromEntries(Object.entries(view.flows).map(([id, lines]) => [id, lines.filter((l) => l.group !== 'own')])),
});
const ownTakenOff = fed('start-recent.json', 'main h1', flyAs('vamsysVatsim'), { '/api/setup': takenOff(fixture('setup/apps.json')) });
/** Opens a line of Flows. In the tablet each has Details, as on a phone. */
const openLine = (name, word = 'Change') => async (page) => {
  await page.until(`${press(`${word} ${name}`)} || ${press(`Details ${name}`)}`, `the line of ${name}`, 10000);
  await page.until(`!!document.querySelector('.wp-flow-step__panel')`, `${name} open`);
  await sleep(300);
};
/** wayPoint with this setup, and the catalogue the core makes of it. */
const accounts = { ...fixture('setup/vamsys-connections.json'), vatsim: 'saved', vatsimId: '9000001', fileForMe: true, bookForMe: true, makePlan: true };
const plugins = (view = {}, sessions = {}, device = false, featured = 'vamsysVatsim') => {
  const setup = { ...accounts, ...view }, signedIn = { vamsys: 'signedIn', vatsim: 'signedIn', simbrief: 'signedIn', ...sessions };
  return fed('start-recent.json', 'main h1', both(flyAs(featured), (s) => ({ ...s, sessions: signedIn, lists: { ...s.lists, version: '1', at: null, airline: airlines } })),
    { '/api/setup': setup, '/api/plugins': catalogueFor(setup, signedIn, device) });
};
/** Settings, Plugins, with this row open. */
const settingsPlugins = async (page) => {
  await page.until(press('Plugins', 'main'), 'the tab Plugins', 10000);
  await page.until(`!!document.querySelector('.wp-conn-group .wp-flow-step')`, 'the plugins');
};
const openRow = (name) => async (page) => {
  await page.until(`(() => { const b = [...document.querySelectorAll('.wp-conn-group .wp-flow-step__toggle')].find((e) => e.getAttribute('aria-label')?.endsWith(${JSON.stringify(name)})); b?.click(); return !!b; })()`, `the row of ${name}`);
  await page.until(`!!document.querySelector('.wp-conn-group .wp-flow-step__panel')`, `${name} open`);
  await sleep(300);
};
const pluginRow = (name, ...how) => then(plugins(...how), place('Settings'), settingsPlugins, openRow(name));
const key = (more = {}) => ({ hasKey: true, last4: 'WXYZ', ceiling: 2000, monthUsed: 60, left: 1940, fr24Last30Days: 60, usageReadAt: null, source: 'fr24', ...more });
export const views = [
  // Locked, with two asks waiting; and the first run where it speaks of this PC.
  ['lock', fed('start-recent.json', '#unlock-pin', (s) => s, { '/api/lock': { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 2, here: 'pc' } })],
  ['first-found', firstRun('Set up', 'Continue')],
  ['first-pin', firstRun('Set up', 'Continue', 'Continue', 'Continue')],
  ['first-done', firstRun('Set up', 'Continue', 'Continue', 'Continue', 'Continue')],
  ['fly-app-changed', fed('app-changed-start.json', '.wp-app__banner')],
  ['flight', async () => {}],
  ['flight-tools', async (page) => {
    await page.evaluate(`document.querySelector('.wp-tool-strip')?.click()`);
    await page.until(`!!document.querySelector('dialog[open], [role="dialog"]')`, 'the tools');
  }],
  // Every stage of the flight with a plan and on VATSIM, and without a plan.
  ...['vatsim-connected', 'plan-loading', 'vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in', 'vatsim-on-stand', 'cruise', 'prepare', 'resume-waiting', 'sim-silent']
    .map((name) => [`stage-${name}`, fed(`${name}.json`, '.ol-open')]),
  // The flight's header with both its links, and the pass after Dispatch with three presses.
  ['flight-online', fed('vatsim-cruise.json', '.wp-flight-header__callsign')],
  ['flight-atc-messages', fed('vatsim-cruise.json', '.wp-atc', (s) => ({ ...s, flight: { ...s.flight, offSince: s.now, messages: [
    { n: 5, kind: 'selcal', from: 'EDGG_CTR', frequency: '136.130', at: s.now },
    { n: 4, kind: 'radio', from: 'EDDF_TWR', frequency: '120.805', at: s.now, text: 'WPT101 contact me on 120.805 please' },
    { n: 3, kind: 'private', from: 'EDDF_APP', at: s.now, text: `WPT101, ${'you have passed the boundary, please call. '.repeat(6)}`.slice(0, 280) },
    { n: 2, kind: 'private', from: 'EDDF_N_APP', at: s.now, text: `https://example.com/${'x'.repeat(90)}` },
    { n: 1, kind: 'private', from: 'EDDF_DEL', at: s.now, text: 'WPT101, hello' },
  ] } }))],
  ['flight-atc-ahead', fed('vatsim-cruise.json', '.ol-rest', (s) => ({ ...s, flight: { ...s.flight, atc: {
    state: 'ok', why: null, hereKnown: true,
    here: [{ callsign: 'EDGG_CTR', name: 'Langen', frequency: '136.130', distanceNm: null, minutes: null, atArrival: false }],
    next: [
      { callsign: 'EDMM_RDG_CTR', name: 'Muenchen ACC (Roding)', frequency: '132.555', distanceNm: 64, minutes: 8.4, atArrival: false },
      { callsign: 'LOVV_CTR', name: 'Wien', frequency: '134.350', distanceNm: 120, minutes: 16.2, atArrival: false },
    ], nearUnplaced: ['EDUU_Z_CTR'] } } }))],
  ['flight-atc-none', fed('vatsim-cruise.json', '.ol-rest', (s) => ({ ...s, flight: { ...s.flight,
    atc: { state: 'none', why: null, hereKnown: true, here: [], next: [], nearUnplaced: [] } } }))],
  ['flight-end', then(fed('vatsim-cruise.json', '.ol-more'), sheet('More'), sheet('End this flight'))],
  ['ask-vpilot-again', fed('vatsim-connect.json', '.ol-ask, .ol-step__ask', asking('connect', { title: 'wayPoint connects vPilot', line: "vPilot says the sim isn't ready. wayPoint tries again in 24 s.", said: true, canRetry: true, window: 'working' }))],
  ['ask-vpilot-waits', fed('vatsim-connect.json', '.ol-ask, .ol-step__ask', asking('connect', { title: 'wayPoint connects vPilot', line: "VATSIM doesn't show a filing that matches your plan. wayPoint connects vPilot once it does.", said: true }))],
  ['flight-step-away', fed('vatsim-cruise.json', '.ol-more', (s) => ({ ...s, flight: { ...s.flight, asks: [], canStepAway: true } }))],
  ...Object.entries({
    askLeave: { here: { callsign: 'LOVV_CTR', frequency: '134.350' } }, leaveByHand: {}, away: {}, checking: {}, taken: {}, connectedAs: { observer: 'WPT205' },
    coordinate: { here: { callsign: 'LOVV_CTR', frequency: '134.350' } },
    observer: { here: { callsign: 'LOVV_CTR', frequency: '134.350' }, observer: 'WPT101_OBS' }, cantTellAtc: {}, connecting: {},
    connectByHand: { line: "vPilot says the sim isn't ready: connect in vPilot." }, lookingForPlan: { byHand: true }, planUnread: {}, planWaits: {},
    planChanged: { mine: 'XEXA1A XAAAB UZ100 XAAAC DCT XZZZZ XEXB1B', theirs: 'XEXA1A XAAAB UZ100 XAAAC UZ200 XAAAD UZ300 XAAAE XEXB1B' },
    planGone: { mine: 'XEXA1A XAAAB UZ100 XAAAC DCT XZZZZ XEXB1B', theirs: 'XEXA1A XAAAB UZ100 XAAAC UZ200 XAAAD UZ300 XAAAE XEXB1B' }, planByHand: {},
    filing: { line: 'You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.', button: 'Sign in to VATSIM' },
    filingUnknown: {}, back: { squawk: '4521', online: [{ callsign: 'LOVV_CTR', frequency: '134.350' }] },
  }).map(([step, more]) => [`flight-away-${step}`, fed('vatsim-cruise.json', '#away, .ol-net__word', (s) => ({ ...s, flight: { ...s.flight, asks: [],
    start: { ...s.flight.start, scenario: 'vamsysVatsim' },
    atc: { state: 'ok', why: null, hereKnown: true, here: [], nearUnplaced: [],
      next: [{ callsign: 'LOVV_CTR', name: 'Wien', frequency: '134.350', distanceNm: 180, minutes: 25.2, atArrival: false }] },
    away: { step, since: s.now, offline: !['askLeave', 'leaveByHand', 'lookingForPlan', 'planChanged', 'planGone', 'back'].includes(step), callsign: 'WPT101', type: 'A320',
      here: null, online: null, observer: null, squawk: null, mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false, ...more } } }))]),
  ['flight-online-twin', fed('vatsim-cruise.json', '.wp-flight-header__twin', (s) => ({ ...s, flight: { ...s.flight, twin: fixture('snapshots/twin-taxi-out.json').flight.twin } }))],
  ['flight-pass', fed('vatsim-ready.json', '.ol-tk')],
  // The minute ticks to off blocks at the stand, at their most (an hour) and near: drawn at every width, nothing over them.
  ...[['hour', 75], ['near', 12]].map(([name, minutes]) => [`flight-ticks-${name}`, fed('plan-ready.json', '.ol-open__ticks',
    (s) => ({ ...s, now: new Date(Date.parse(s.flight.plan.times.offBlocks) - minutes * 60000).toISOString() }))]),
  ['flows', place('Flows')],
  // The accounts' switches on their lines, SimBrief's off an airline flight, and what connects vPilot, with an older plugin too.
  ['flows-accounts', then(plugins(), place('Flows'), openLine('vAMSYS'))],
  ['flows-simbrief', then(plugins({}, {}, false, 'simbriefVatsim'), place('Flows'))],
  ['flows-vpilot', then(plugins(), place('Flows'), openLine('vPilot'))],
  ['flows-pegasus', then(plugins({ pegasus: { ...accounts.pegasus, on: true } }), place('Flows'), openLine('Pegasus'), async (page) => {
    await page.evaluate("document.querySelector('.wp-flow-step__panel').scrollIntoView({ block: 'center', behavior: 'instant' })");
    await sleep(300);
  })],
  ['flows-vpilot-older', then(plugins({ vPilot: { on: true, state: 'waits', older: true } }), place('Flows'), openLine('vPilot'))],
  // With apps of the pilot's: the lines, one open on its controls, the foot, and what "Add an app" found.
  ['flows-row', then(withApps, place('Flows'), openLine('Example Tool'))],
  ['flows-row-forget', then(withApps, place('Flows'), openLine('Example Tool'), tab('Forget this app'))],
  ['flows-row-left', then(fed('start-recent.json', 'main h1', both(flyAs('vamsysVatsim'), (s) => ({ ...s, closing: fixture('snapshots/closing-left-open.json').closing })), { '/api/setup': fixture('setup/apps.json') }),
    place('Flows'), openLine('Active Sky'))],
  ['flows-row-device', then(fed('start-recent.json', 'main h1', flyAs('vamsysVatsim'), { '/api/setup': onDevice(fixture('setup/apps.json')) }), place('Flows'), openLine('Example Tool', 'Details'))],
  ['flows-foot', then(withApps, place('Flows'), async (page) => { await page.until(`!!document.querySelector('.wp-flow-mains, .wp-flow-steps--lines ~ .wp-list-row')`, 'the main switches'); })],
  ['flows-every-line', then(fed('start-recent.json', 'main h1', flyAs('vamsysVatsim'), { '/api/setup': everyLine() }), place('Flows'),
    async (page) => { await page.until(`!!document.querySelector('.wp-flow-cap')`, 'the lines'); })],
  ['flows-apps', then(withApps, place('Flows'), sheet('Add an app'))],
  ['flows-apps-own', then(ownTakenOff, place('Flows'), sheet('Add an app'))],
  ['flows-apps-own-forget', then(ownTakenOff, place('Flows'), sheet('Add an app'), tab('Forget this app'))],
  ['flight-record', then(fed('vatsim-cruise.json', '.ol-more'), sheet('More'), sheet('Flight record'))],
  ...['Flights', 'You', 'Aircraft', 'Airports', 'Evenings'].map((t) => [`logbook-${t.toLowerCase()}`, then(place('Logbook'), tab(t))]),
  ['logbook-insights', then(booked('full'), place('Logbook'), tab('Insights'))],
  ['logbook-insights-one', then(booked('one'), place('Logbook'), tab('Insights'))],
  ['logbook-approach', then(booked('full'), place('Logbook'), tab('Insights'), tab('Approach, in depth'))],
  ['debrief', then(place('Logbook'), async (page) => {
    // The second row, not a loading one: the first is the example flight that is still flying.
    await page.until(`document.querySelectorAll('.wp-logbook__row:not([data-skeleton] *)').length > 1`, 'the logbook rows');
    await page.evaluate(`document.querySelectorAll('.wp-logbook__row:not([data-skeleton] *)')[1].click()`);
    await page.until(`document.querySelector('main h1')?.textContent.trim() === 'Debrief'`, 'debrief');
    await sleep(500);
  })],
  ...['Appearance', 'Window', 'Notifications', 'Phone and tablet'].map((t) => [`settings-${t.split(' ')[0].toLowerCase()}`, then(place('Settings'), tab(t))]),
  // The page Plugins: as it opens, a row of each kind, and what needs the pilot.
  ['settings-plugins', then(plugins({ realWorld: key() }), place('Settings'), settingsPlugins)],
  ['settings-plugins-unset', then(plugins({ simbrief: 'none', identifier: null, proof: null, airline: 'none', airlineSite: null, vatsim: 'none', vatsimId: null }), place('Settings'), settingsPlugins, openRow('SimBrief'))],
  ['settings-plugin-vamsys', then(pluginRow('vAMSYS'), (page) => page.until(noteUnderList('.wp-conn-group .wp-flow-step__panel', 'airline-pick'), 'the note under the pick list, inside the row'))],
  ['settings-plugin-vatsim', pluginRow('VATSIM', {}, { vatsim: 'signedOut' })],
  ['settings-plugin-simbrief', pluginRow('SimBrief')],
  ['settings-plugin-fr24', pluginRow('Flightradar24', { realWorld: key() })],
  ['settings-plugin-fr24-none', pluginRow('Flightradar24', { realWorld: key({ hasKey: false, last4: null, monthUsed: null, left: null, fr24Last30Days: null, source: 'adsblol' }) })],
  ['settings-plugin-fr24-phone', pluginRow('Flightradar24', { realWorld: key() }, {}, true)],
  ['settings-plugin-vpilot', pluginRow('vPilot')],
  ['settings-plugin-aircraft', pluginRow('Fenix A320')],
  // The pilot's own aircraft profiles: one off, one on and one not used; and on a phone.
  ...[['settings-plugin-own', false], ['settings-plugin-own-phone', true]].map(([name, device]) => [name, then(fed('start-recent.json', 'main h1', flyAs('vamsysVatsim'), { '/api/setup': accounts,
    '/api/plugins': { page: cataloguePage(), plugins: [...catalogueFor(accounts, {}, device).plugins, ...ownProfiles(device)] },
    ...(device && { '/api/lock': { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'device' } }) }), place('Settings'), settingsPlugins, openRow('Example XTWN'))]),
  // One that failed, with its reason on the row.
  ['settings-plugin-failed', then(fed('start-recent.json', 'main h1', flyAs('vamsysVatsim'), { '/api/setup': accounts, '/api/plugins': { page: cataloguePage(), plugins: catalogueFor(accounts).plugins.map((p) => (p.id === 'simbrief'
    ? { ...p, state: 'failed', reason: 'SimBrief stopped answering. It is off until wayPoint restarts.' } : p)) } }), place('Settings'), settingsPlugins, openRow('SimBrief'))],
  // The list read once and not again since, and one with nothing in it.
  ['settings-plugins-unread', then(plugins({ realWorld: key() }), place('Settings'), settingsPlugins, async (page) => {
    await page.evaluate(`(() => { const real = window.fetch; window.fetch = (url, ...rest) => (String(url).startsWith('/api/plugins') ? Promise.reject(new Error()) : real(url, ...rest)); })()`);
    await page.evaluate("document.querySelector('.wp-conn-group .wp-flow-step__toggle').click()");
    await page.until("!!document.querySelector('.wp-settings__panel [role=\"alert\"]')", 'the line that it is not read');
  })],
  ['settings-plugins-empty', then(fed('start-recent.json', 'main h1', flyAs('vamsysVatsim'), { '/api/setup': accounts, '/api/plugins': { page: cataloguePage(), plugins: [] } }), place('Settings'), tab('Plugins'))],
  // The card "In the sim's tablet": waiting for MSFS to close, added, without a folder, and refused by Windows. In the tablet's version it is a line.
  ...[['waits', { state: 'adds', wanted: true, unsure: false }], ['added', { state: 'added', wanted: true, unsure: false }],
    ['nofolder', { state: 'notFound', wanted: false, unsure: false, removing: true }],
    ['failed', { state: 'failed', wanted: true, unsure: false, reason: 'Access is denied.' }]].map(([name, view]) =>
    [`settings-sim-tablet-${name}`, then(fed('start-recent.json', 'main h1', (s) => s, { '/api/tablet': view }), place('Settings'), tab('Phone and tablet'))]),
  // The backups: how they stand, and the offer when the flights file can't be read, in Settings and as the line on Fly.
  ['settings-logbook', then(fed('start-recent.json', 'main h1', (s) => s, { '/api/backup': backups() }), place('Settings'), settingsLogbook)],
  ['settings-logbook-damaged', then(fed('start-recent.json', 'main h1', (s) => ({ ...s, backup: damaged }), { '/api/backup': backups(damaged) }), place('Settings'), settingsLogbook)],
  ['fly-backup-damaged', fed('start-recent.json', '.wp-app__banner', both(flyAs('simbriefVatsim'), (s) => ({ ...s, backup: damaged })), directory)],
  // A newer wayPoint: the line on Fly and About, for a higher version and for a newer build of the same one.
  ...[['version', out], ['build', { ...out, version: '1.0.6', build: 3, newBuild: true, inApp: false }]].flatMap(([name, update]) => [
    // The tablet's version has no line for it: the PC is what is updated.
    [`fly-update-${name}`, fed('start-recent.json', '#fly-to', both(flyAs('simbriefVatsim'), (s) => ({ ...s, update })), directory)],
    [`settings-update-${name}`, then(fed('start-recent.json', 'main h1', (s) => ({ ...s, update })), place('Settings'), tab('About'))],
  ]),
  ['settings-pin', then(place('Settings'), tab('Phone and tablet'), tab('Set'))],
  // With a PIN on, and a phone let in.
  ['settings-pin-on', then(fed('start-recent.json', 'main h1', (s) => s, {
    '/api/lock': { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'pc' }, '/api/settings/pin': { pinSet: true, lockAfterMinutes: 5 },
    '/api/settings/phone': { on: true, listening: true, pinSet: true, here: 'pc', port: 9318, addresses: [{ address: '192.0.2.10', name: 'Wi-Fi' }], address: '192.0.2.10',
      url: 'http://192.0.2.10:9318/', firewall: 'open', fix: null, devices: 1, problem: null, cantTell: false },
  }), place('Settings'), tab('Phone and tablet'))],
  ['settings-reset', then(place('Settings'), tab('Reset'))],
  ['flight-key-refused', fed('vatsim-cruise.json', '.wp-flight-header__fix', (s) => ({ ...s, flight: { ...s.flight,
    twin: { ...fixture('snapshots/twin-taxi-out.json').flight.twin, outcome: 'failed', why: 'badKey', number: null, type: null, offAt: null } } }))],
  // Fly before a flight, and Dispatch with its asks and the apps starting, need states the fake core never reaches: the page is
  // fed a recorded snapshot (tests/fixtures/snapshots) in place of every snapshot.
  // The debrief of the flight just flown, its report not seen as sent and vPilot still connected; and Fly after "Fly on from here".
  ['debrief-own', then(fed('plan-on-stand.json', '.ol-open--parked', (s) => ({ ...s, flight: {
    ...s.flight, disconnectsOnNext: true,
    asks: [{ ...fixture('snapshots/vamsys-complete.json').flight.asks[0], id: 'completePegasus', state: 'waiting' }],
  } }), { '/api/flights/': fixture('debriefs/example-vatsim.json') }), tab('Open the debrief'))],
  // Done with its report open asks: wayPoint may press it, and after a restart only the pilot can.
  ['debrief-report-send', then(standing({ canSend: true, mayBeSent: false, afterRestart: false }), tab('Open the debrief'), tab('Done'))],
  ['debrief-report-restart', then(standing({ canSend: false, mayBeSent: true, afterRestart: true }, 'main h1'))],
  ['fly-flown-on', fed('start-recent.json', '#fly-to', (s) => ({ ...flyAs('simbriefVatsim')(s), unsentReport: 'WPT101', unsentReportFlight: 'example', stillConnected: 'WPT101' }), directory)],
  ['dispatch-still-connected', fed('starting-held-filing.json', '.ol-step', asking('submitFiling', { window: 'waiting', open: undefined,
    line: 'You are still connected as WPT101. Disconnect in vPilot: wayPoint files after that.' }))],
  // Another pilot is online with the callsign.
  ['dispatch-atc-message', fed('starting-held-filing.json', '.wp-atc', (s) => ({ ...s, flight: { ...s.flight, messages: [{ n: 1, kind: 'private', from: 'EDDF_DEL', at: s.now, text: 'WPT101, hello' }] } }))],
  ['dispatch-callsign-taken', fed('starting-held-filing.json', '.ol-step', (s) => ({ ...s, flight: { ...s.flight, asks: [
    ...s.flight.asks.map((a) => (a.id === 'submitFiling' ? { ...a, state: 'seen', closedAt: s.now, fact: 'Filed on VATSIM as WPT101, 09:58Z' } : a.state === 'current' ? { ...a, state: 'waiting' } : a)),
    takenAsk] } }))],
  ['ask-callsign-taken', fed('vatsim-connect.json', '.ol-ask, .ol-step__ask', asking('connect', takenAsk))],
  ['fly', fed('start-recent.json', '#fly-from')],
  ['fly-vamsys-online', fed('start-recent.json', '.fx-book', flyAs('vamsysVatsim'), { ...directory, '/api/setup': fixture('setup/vamsys-connections.json') })],
  ['fly-vamsys-offline', fed('start-recent.json', '.fx-book', flyAs('vamsysOffline'), { ...directory, '/api/setup': fixture('setup/vamsys-connections.json') })],
  // With "Book for me in vAMSYS" on: the flights, and where the airline has the pilot.
  ['fly-airline-agree', then(fed('start-recent.json', '#fly-to', both(flyAs('vamsysVatsim'), simAt('XEXA'), listed), airlineSays), pressRow)],
  ['fly-airline-differs', then(fed('start-recent.json', '#fly-to', both(flyAs('vamsysVatsim'), simAt('XEXC'), listed), airlineSays), pressRow)],
  ['fly-airline-old', fed('start-recent.json', '#fly-to', both(flyAs('vamsysVatsim'), listed), airlineWith({ readAt: '2026-01-08T09:58:00Z' }))],
  ['fly-airline-several', then(fed('start-recent.json', '#fly-airline-note', both(flyAs('vamsysVatsim'), simAt('XEXA'), listed, (s) => ({ ...s, lists: { ...s.lists, airline: airlines } })), airlineWith({ airline: airlines })),
    (page) => page.until(noteUnderList('.fx-here', 'fly-airline'), 'the note under the pick list, inside the card'))],
  ['fly-airline-unread', fed('start-recent.json', '#fly-to', both(flyAs('vamsysVatsim'), listed), { ...directory, '/api/airline/': fixture('airline/reading.json') })],
  // An airport typed on the pass: the list under the field, and a code nobody knows.
  ['fly-airline-typing', then(fed('start-recent.json', '#fly-to', both(flyAs('vamsysVatsim'), listed), airlineSays), typeTo('samp', '.wp-airport-suggest'))],
  ['fly-typing', then(fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim'), { ...directory, '/api/airports?': Object.values(directory['/api/airports/names']) }), typeTo('ex', '.wp-airport-suggest'))],
  ['fly-typing-unknown', then(fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim'), { ...directory, '/api/airports?': [] }), typeTo('zzzz', '.wp-airport-field[data-invalid]'))],
  ['fly-not-connected', fed('start-recent.json', '.fx-connect', both(flyAs('vamsysVatsim'), without('airline')), directory)],
  ['fly-own-from', fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim', { kept: keptRoute('simbriefVatsim', { from: 'XEXC' }) }), directory)],
  ['fly-unknown-from', fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim', { from: null }), directory)],
  ['fly-simbrief-online', fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim'), directory)],
  ['fly-simbrief-offline', fed('start-recent.json', '#fly-to', flyAs('simbriefOffline'), directory)],
  // The SimBrief profile of two types, one with many and one with few.
  ['fly-profile-many', then(fed('start-recent.json', '#fly-to', flyAs('simbriefOffline', ofType('XTWN', 'X-EXMP')), profiles('XTWN')), openProfiles)],
  ['fly-profile-few', then(fed('start-recent.json', '#fly-to', flyAs('simbriefOffline', ofType('XPRP', 'X-PROP')), profiles('XPRP')), openProfiles)],
  // The livery of another airline than the callsign's.
  ['fly-aircraft-mismatch', fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim', { ...ofType('XTWN', 'X-EXMP', 'YMP'), kept: keptRoute('simbriefVatsim', { aircraftType: 'XTWN' }) }), profiles('XTWN'))],
  // The plan is looked for on a press only: while it is read, none found, found, and used.
  ['fly-simbrief-checking', fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim', { planLook: { state: 'checking', message: null } }), directory)],
  ['fly-simbrief-no-answer', fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim', { planLook: { state: 'failed', message: 'No answer from SimBrief.' } }), directory)],
  ['fly-simbrief-found', fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim', found), directory)],
  ['fly-simbrief-plan', then(fed('start-recent.json', '#fly-to', flyAs('simbriefVatsim', found), directory), tab('Use this plan'))],
  ['fly-free', fed('start-recent.json', '#fly-to', flyAs('justFly'), directory)],
  // What was typed for a flight that was cancelled, back in its scenario.
  ['fly-cancelled', fed('start-recent.json', '#fly-to', flyAs('justFly', { kept: keptRoute('simbriefVatsim') }), directory)],
  ['start-order', then(fed('start-recent.json', '#fly-from', flyAs('simbriefVatsim'), { ...directory, '/api/setup': fixture('setup/apps.json') }), place('Flows'),
    async (page) => { await page.until(`!!document.querySelector('.wp-flow-cap')`, 'the start order'); })],
  // The run held until the filing, held by a skipped step, and waiting for MSFS.
  ['run-held', fed('starting-held-filing.json', '.ol-step', (s) => ({ ...s, lists: undefined }), directory)],
  ['run-skipped', fed('starting-held-skipped.json', '.ol-step')],
  ['run-waits-sim', fed('starting-waits-sim.json', '.ol-step')],
  // Every mark and word an app's row can have, GSX and Any2GSX included.
  ['run-every-state', fed('starting-one-failed.json', '.ol-tools', (s) => ({ ...s, lists: undefined,
    flight: { ...s.flight, asks: [], starting: { ...s.flight.starting, live: true, sim: 'waiting', next: 'REX Atmos Core', up: 2, of: 9, tools: [
      { id: 'volanta', name: 'Volanta', state: 'wasRunning', why: null }, { id: 'activeSky', state: 'running', why: null },
      { id: 'little-navmap', name: 'Little Navmap', state: 'didntStart', why: 'needsAdmin' }, { id: 'x-old', name: 'An example app with a long name', state: 'didntStart', why: 'notSeen' },
      { id: 'x-tell', name: 'Example app', state: 'cantTell', why: null }, { id: 'x-left', name: 'Closed example', state: 'left', why: 'gone' },
      { id: 'msfs2024', state: 'starting', why: null }, { id: 'rex-atmos-core', name: 'REX Atmos Core', state: 'waiting', why: null, afterSim: true },
      { id: 'vpilot', state: 'waiting', why: null, afterSim: true },
    ] } } }))],
  ['run-not-ready', fed('starting-sim-not-ready.json', '.ol-step')],
  // Mid-Dispatch: the booking is still to be made, and every app waits for it.
  ['dispatch-book-online', fed('starting-held-booking.json', '.ol-step', booking(), directory)],
  ['dispatch-book-offline', fed('vamsys-book-offline.json', '.ol-step', booking(), directory)],
  ['dispatch-book-reading', fed('starting-held-booking.json', '.ol-step', booking(...reading), directory)],
  ['dispatch-book-not-there', fed('starting-held-booking.json', '.ol-step', booking(notThere("I've booked it")), directory)],
  ['dispatch-simbrief', fed('vatsim-make-plan.json', '.ol-step', making(), directory)],
  ['dispatch-simbrief-window', fed('vatsim-make-plan.json', '.ol-step', making({
    title: 'Making your plan', line: "wayPoint fills in SimBrief's form, checks it and presses Generate Flight once. Nothing to press.", window: 'working',
  }), directory)],
  ['dispatch-simbrief-reading', fed('vatsim-make-plan.json', '.ol-step', making(...reading), directory)],
  ['dispatch-simbrief-not-there', fed('vatsim-make-plan.json', '.ol-step', making(notThere("I've generated it")), directory)],
  ['dispatch-differs', fed('starting-held-filing.json', '.fx-compare', asking('submitFiling', { window: 'stopped', open: 'Look at the form',
    line: 'wayPoint did not file: the form shows level F330, not F350. Press Look at the form to check it and file it there.',
    differs: { said: 'wayPoint did not file: the level differs.', then: 'Check it on the form and file it there.', here: { name: 'Your plan', value: 'F350' }, there: { name: 'The form', value: 'F330' } } }, filed), directory)],
  ['dispatch-limited', fed('starting-held-filing.json', '.ol-step', asking('submitFiling', { window: 'limited', until: '2026-01-10T10:20:00Z',
    line: 'wayPoint has asked myVATSIM 10 times this hour, which is its own limit. It can ask again at 10:20Z. Then wayPoint files by itself.' }), directory)],
  ['dispatch-sign-in', then(fed('starting-held-filing.json', '.ol-step', asking('submitFiling', { window: 'waiting', open: 'Sign in to VATSIM',
    line: 'You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.' }, filed), directory), tab('Other ways'))],
  // The ask bar in every state of wayPoint's own window: one filled button at most, and every button the same size.
  ['ask-filing-robot', fed('vamsys-submit.json', '.ol-ask, .ol-step__ask', asking('submitFiling', { window: 'waiting', open: 'Do the security check',
    line: "VATSIM asks for a security check. Press Do the security check: wayPoint goes on by itself after that." }))],
  ['ask-filing-sign-in', fed('vatsim-submit.json', '.ol-ask, .ol-step__ask', asking('submitFiling', { window: 'waiting', open: 'Sign in to VATSIM',
    line: 'You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.' }))],
  ['ask-filing-works', fed('vamsys-submit.json', '.ol-ask, .ol-step__ask', asking('submitFiling', { window: 'working', line: 'wayPoint is filing your plan on VATSIM. Nothing to press.' }))],
  ['ask-filing-stopped', fed('vamsys-submit.json', '.ol-ask, .ol-step__ask', asking('submitFiling', { window: 'stopped', open: 'Look at the form',
    line: 'wayPoint did not file: the form shows level F330, not F350. Press Look at the form to check it and file it there.' }, filed))],
  ['ask-filing-limited', fed('vamsys-submit.json', '.ol-ask, .ol-step__ask', asking('submitFiling', { window: 'stopped', open: 'File it myself', canRetry: true,
    line: 'wayPoint did not file. wayPoint has asked myVATSIM as often as it may for now. Try again at 10:54Z. Press File it myself to file it now, or Look at the form after that time.' }))],
  ['ask-filing-by-hand', fed('vamsys-submit.json', '.ol-ask, .ol-step__ask')],
  ['ask-booking-stopped', fed('vamsys-window-stopped.json', '.ol-ask, .ol-step__ask', asking('makePlan', { window: 'stopped', open: 'Choose the flight', canRetry: true,
    line: 'vAMSYS lists more than one flight XEXA to XEXB. Press Choose the flight and open the one you want; wayPoint goes on from its form.' }))],
  ['ask-booking-works', fed('vamsys-window-working.json', '.ol-ask, .ol-step__ask')],
  ['ask-simbrief-sign-in', fed('plan-sign-in.json', '.ol-ask, .ol-step__ask')],
  ['ask-pegasus-amber', fed('vamsys-pegasus-amber.json', '.ol-ask, .ol-step__ask')],
  // Layout only: scenes put together for their widest content, with apps already let go before the filing is seen.
  ['layout-one-failed', fed('starting-one-failed.json', '.ol-step')],
  ['layout-ask', fed('dispatch-booking-ask.json', '.ol-step')],
  ['layout-tools', fed('starting-tools.json', '.ol-step')],
  // The events panel where the list says nothing: none on now, signed out, and a reading that failed with the old list kept.
  ['fly-events-none', events({ at: 'ready', readAt: '2026-01-10T10:02:00Z', events: [] })],
  ['fly-events-signed-out', events({ at: 'signedOut', readAt: null, events: [] })],
  ['fly-events-failed', events({ at: 'noAnswer', readAt: '2026-01-10T09:02:00Z', events: [invented] }, 'noAnswer')],
  // The plane in the picture of the leg: the booked type's own shape, a general one, and today's for a type nobody knows.
  ...[['climb-a320', 'plan-climb.json', 'A320'], ['approach-turboprop', 'plan-approach.json', 'C208'],
    ['cruise-unknown-type', 'plan-cruise.json', 'ZZZZ']].map(([name, file, type]) => [`flight-${name}`,
    fed(file, '.ol-instr', (s) => ({ ...s, flight: { ...s.flight, values: { ...s.flight.values, aircraftType: { value: type, source: 'plan', reason: null } } } }))]),
  // The jumpseat in Fly's row: offered, at work, and pressed with the result not known.
  ['fly-jumpseat', fed('start-recent.json', '.fx-here__acts', both(flyAs('vamsysVatsim'), simAt('XEXC'), listed), airlineSays)],
  ...['working', 'unknown', 'refused', 'otherAirline'].map((at) => [`fly-jumpseat-${at}`,
    fed('start-recent.json', '.fx-here__says', both(flyAs('vamsysVatsim'), simAt('XEXC'), listed, (s) => ({ ...s, jumpseat: { at, icao: 'XEXC', ...(at === 'refused' && { says: 'An invented refusal.' }) } })), airlineSays)]),
  // A booking is open in vAMSYS: with its route, without, and one of the flights picked.
  ['fly-open-booking', fed('start-recent.json', '.fx-here__acts', both(flyAs('vamsysVatsim'), simAt('XEXC'), listed), { ...directory, '/api/airline/': fixture('airline/open-booking.json') })],
  ['fly-open-booking-no-route', then(fed('start-recent.json', '.fx-here__acts', both(flyAs('vamsysVatsim'), listed),
    { ...directory, '/api/airline/': { ...fixture('airline/open-booking.json'), open: { from: null, to: null, listName: 'Example Coast Airport', listCode: null } } }), async (page) => {
    await page.until(`!!document.querySelector('.fx-list [role="radio"]')`, "the airline's flights");
    await page.evaluate(`document.querySelector('.fx-list [role="radio"]').click()`);
    await sleep(300);
  })],
  // The reading sign: the airline's flights, its events; in a button it is fly-simbrief-checking.
  ['fly-reading', fed('start-recent.json', '.fx-row--connect .wp-reading__ring', both(flyAs('vamsysVatsim'), listed), airlineWith({ at: 'reading', readAt: null, from: null, flights: [] }))],
  // The flight's aircraft were not given, and nothing reads them: the press that does.
  ['fly-aircraft-unread', then(fed('start-recent.json', '#fly-to', both(flyAs('vamsysVatsim'), listed), airlineWith({ fleet: null })), async (page) => {
    await page.until(`!!document.querySelector('.fx-list [role="radio"]')`, "the airline's flights");
    await page.evaluate(`document.querySelector('.fx-list [role="radio"]').click()`);
    await page.until(`!!document.querySelector('.fx-facts .fx-chip:not(:disabled)')`, 'the aircraft');
    await page.evaluate(`document.querySelector('#fly-aircraft-list') || document.querySelector('.fx-facts .fx-chip').click()`);
    await page.until(`[...document.querySelectorAll('#fly-aircraft-list button')].some((b) => b.textContent === 'Read again')`, 'Read again');
  })],
  ['fly-events-reading', events({ at: 'reading', readAt: null, events: [] })],
  // The read line, and its too-early state in the place of Read again.
  ...[['ready', {}], ['reading', { at: 'reading' }], ['early', { at: 'limited', limit: EARLY, limitSeconds: 3600 }]].map(([name, more]) => [`fly-read-${name}`,
    fed('start-recent.json', '.fx-here .wp-read-line', both(flyAs('vamsysVatsim'), listed), airlineWith({ readAt: '2026-01-10T10:02:00Z', ...more }))]),
  ['fly-read-events', events({ at: 'limited', readAt: '2026-01-10T10:02:00Z', events: [], limit: EARLY, limitSeconds: 3600 })],
  ['fly-read-profiles', fed('start-recent.json', '.fx-facts .wp-read-line', flyAs('simbriefOffline', { ...ofType('XPRP', 'X-PROP'), kept: keptRoute('simbriefOffline', { aircraftType: 'XPRP', registration: 'X-PROP' }) }),
    { ...directory, '/api/simbrief/profiles': { ...profiles('XPRP')['/api/simbrief/profiles'], readAt: '2026-01-10T10:02:00Z' } })],
  ['fly-read-plan', fed('start-recent.json', '.fx-plan .wp-read-line', flyAs('simbriefVatsim', { ...found, planLook: { ...found.planLook, readAt: '2026-01-09T23:50:00Z' } }), directory)],
  // The flight's brief at every stage that has one, as text and as figures, and the setting in More.
  ...[['ready', 'vatsim-ready'], ['cruise', 'vatsim-cruise'], ['descent', 'vatsim-descent'], ['approach', 'vatsim-approach'], ['stand', 'vatsim-on-stand']].flatMap(([name, file]) =>
    [['', {}], ['-figures', { briefFigures: true }]].map(([more, setup]) => [`flight-brief-${name}${more}`,
      fed(`${file}.json`, '.ol-open', (s) => ({ ...s, setup: { ...s.setup, ...setup } }))])),
  ['flight-brief-more', then(fed('vatsim-ready.json', '.ol-open'), tab('More'))],
  ['flight-vatsim-read', fed('vatsim-cruise.json', '.ol-read')],
  // A report to GitHub: its link is only looked at, and the press on it goes nowhere here.
  ['settings-about', reportAbout],
  ['report-problem', then(reportAbout, sheet('Report a problem'))],
  ['report-problem-filled', then(reportAbout, sheet('Report a problem'), write(...reported))],
  ['report-problem-removed', then(reportAbout, sheet('Report a problem'), write(...reported), tab('Remove wayPoint'), tab('Remove Flight'), atEnd)],
  ['report-problem-long', then(reportAbout, sheet('Report a problem'), write(reported[0], 'It stopped at the second step, and nothing came after that. '.repeat(16), reported[2]), atEnd)],
  ['report-after', then(reportAbout, sheet('Report a problem'), write(...reported), tab('Open on GitHub'))],
  ['report-by-hand', then(reportAbout, sheet('Report a problem'), write(...reported), async (page) => { await page.evaluate("Object.defineProperty(navigator, 'clipboard', { value: undefined })"); }, tab('Copy the details'), atEnd)],
  ['report-idea', then(reportAbout, sheet('Suggest an improvement'))],
  ['dispatch-failed-ways', then(fed('starting-failed-sim-closed.json', '.ol-step'), tab('Other ways'))],
  ['start-crashed', fed('start-empty.json', '.wp-banner', (s) => ({ ...s, crashedLastTime: true }))],
  // The plan in use, and SimBrief's newer one for another flight; and a plan that differs, read again too early.
  ['fly-plan-other-flight', fed('start-recent.json', '.fx-plan [role="status"]', flyAs('simbriefVatsim', { ...found, kept: keptRoute('simbriefVatsim', { to: 'XEXB', planId: '900000001' }) }), directory)],
  ['flight-differs-early', then(fed('plan-differs.json', '.wp-differ__actions'), (page) => page.evaluate(`(() => {
    const real = window.fetch;
    const body = JSON.stringify({ error: { code: 'too-early', message: ${JSON.stringify('SimBrief asked wayPoint to wait. It can ask again at 10:15Z.')} }, waitSeconds: 3600 });
    window.fetch = (url, ...rest) => (String(url).endsWith('/plan/read') ? Promise.resolve(new Response(body, { status: 409, headers: { 'Content-Type': 'application/json' } })) : real(url, ...rest));
  })()`), tab('Read the plan again'))],
  // No plan: every figure that is missing says why, in its own tile.
  ['flight-on-stand-no-plan', fed('on-stand.json', '.wp-vital__flag', (s) => ({ ...s, flight: { ...s.flight, figures: { ...s.flight.figures, offBlocksAt: null, takeOffAt: null, fuelUsedKg: null, touchdown: null } } }))],
];
// Opened by a press that the tablet's version leaves to the PC, and the fields of a report, which is written on the PC.
const PC_ONLY = ['flows-apps', 'flows-apps-own', 'flows-apps-own-forget', 'flows-row-forget', 'settings-pin', 'report-problem-filled', 'report-problem-removed', 'report-problem-long', 'report-after', 'report-by-hand'];
/** These places, or all; `tablet`: those its version has. */
export const chosen = (only, tablet = false) => views.filter(([name]) => (!only || only.some((o) => name === o || name.startsWith(`${o}-`))) && !(tablet && PC_ONLY.includes(name)));
