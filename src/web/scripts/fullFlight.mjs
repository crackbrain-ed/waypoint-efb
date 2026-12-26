// One whole flight in the built program and its stand-ins, as the pilot flies it: from the splash and the first screen through booking, plan, filing,
// the apps, the tracker and the network, off and back on the network in cruise, to the landing, the report, the closing and the debrief. Only what a
// pilot presses is pressed. It fails when an action on the way shows no step at work or no mark that it is done, when a stop of the flight is never done,
// when the sky is not the one of the sim's time, when an old page is drawn, or when the page throws. At the end each check is shown a planted fault.
//
//   npm run test:flight                        about nine minutes; the program must be built, and tests/WayPoint.WindowRounds too
//   npm run test:flight -- --shots <folder>    and a picture of each part, with what was seen as seen.json
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gone, sleep } from './edge.mjs';
import { found, openOwn } from './ownWindow.mjs';

const at = process.argv.indexOf('--shots'), shots = at < 0 ? null : process.argv[at + 1];
if (shots) mkdirSync(shots, { recursive: true });
const SPEED = 10;
/** Longer at the stand than the example flight has, for all wayPoint does there while the flight runs fast; and the sim stays open for the report. */
const STAND = 1500, OPEN = 1500;
/** The sun of the sim sets on the way, so its sky can't be the one of the PC's clock. */
const SIM_START = Date.parse('2026-01-10T20:05:00Z');

let track, started;
function flight() {
  const folder = mkdtempSync(join(tmpdir(), 'wp-flight-'));
  cpSync(fileURLToPath(new URL('../../../tests/fixtures', import.meta.url)), folder, { recursive: true });
  const lines = (file, change) => {
    const path = join(folder, file), all = readFileSync(path, 'utf8').split(/\r?\n/).filter(Boolean).map((l) => change(JSON.parse(l)));
    writeFileSync(path, `${all.map((l) => JSON.stringify(l)).join('\n')}\n`);
    return all;
  };
  const all = lines('example-flight.jsonl', (l) => (l.type === 'header' ? { ...l, startUtc: new Date(Date.parse(l.startUtc) - STAND * 1000).toISOString() }
    : { ...l, ...(l.t > 5 && { t: l.t + STAND }), ...(l.simTimeUtc && { simTimeUtc: new Date(SIM_START).toISOString() }) }));
  lines('pegasus/handled.jsonl', (l) => (l.at ? { ...l, at: l.at + STAND } : l));
  lines('closing/handled.jsonl', (l) => (l.at ? { ...l, at: l.at + STAND + OPEN } : l));
  started = Date.parse(all[0].startUtc);
  track = [];
  let spot = {};
  for (const l of all) if (l.lat !== undefined || l.lon !== undefined) track.push([l.t, spot = { ...spot, ...(l.lat !== undefined && { lat: l.lat }), ...(l.lon !== undefined && { lon: l.lon }) }]);
  return folder;
}

/** In the page: writes down what stands on it each time that changes. */
const WATCH = `(() => {
  const seen = window.__seen = [];
  let last = '';
  const look = () => {
    const all = (selector, say) => [...document.querySelectorAll(selector)].map(say), words = (e, selector) => e.querySelector(selector)?.textContent;
    const now = {
      act: document.querySelector('.wl-root')?.dataset.act ?? null, says: document.querySelector('.wl-sentence__words')?.textContent ?? null,
      steps: all('.wl-steps-under__step', (e) => [words(e, '.wl-steps-under__cut'), e.dataset.state]), stops: all('.wl-line-node', (e) => [words(e, '.wl-line-node__word'), e.dataset.state]),
      away: !!document.querySelector('.wl-away-mark'), old: !!document.querySelector('.wp-app, .wp-wizard'), banner: document.querySelector('.wl-banner [role="status"]')?.textContent ?? null,
    };
    const key = JSON.stringify(now);
    if (key !== last) { last = key; seen.push({ t: Date.now(), ...now }); }
  };
  new MutationObserver(look).observe(document, { childList: true, subtree: true, attributes: true, characterData: true });
})()`;

/** Every action on the way of this flight: where its steps stand, and the mark that says it is done, a stop of the line, a last step of its own or the mark of being away. */
const stop = (name) => (x) => x.stops.some(([word, state]) => word === name && state === 'done'), step = (name) => (x) => x.steps.some(([word, state]) => name.test(word) && state === 'done');
const works = (act) => (x) => x.act === act && x.steps.some(([, state]) => state === 'work');
const ACTIONS = {
  'the booking': [works('act.book'), stop('Book')], 'the plan': [works('act.read'), stop('Plan')], 'the filing': [works('act.file'), stop('File')], 'the tracker': [works('act.tracker'), stop('Start')],
  'the connection': [works('act.connect'), stop('Connect')], 'leaving the network': [works('act.leave'), (x) => x.away], 'coming back': [works('act.back'), step(/^Flight plan found/)],
  'the report': [works('act.report'), step(/^Report sent/)], 'the disconnection': [(x) => x.steps.some(([word, state]) => /^Disconnect/.test(word) && state === 'work'), step(/^Off /)],
};
const STOPS = ['Off blocks', 'Taxi out', 'Take-off', 'Top of climb', 'Top of descent', 'Landing', 'Taxi in', 'On blocks'];

/** The height of the sun by the rule of thumb of any almanac, half a degree at most from the page's own: declination and equation of time by the day of the year. */
function sun({ lat, lon }, time) {
  const rad = Math.PI / 180, date = new Date(time), day = (time - Date.UTC(date.getUTCFullYear(), 0, 0)) / 86400000, b = ((360 / 365) * (day - 81)) * rad;
  const tilt = 23.44 * Math.sin(b), minutes = 9.87 * Math.sin(2 * b) - 7.53 * Math.cos(b) - 1.5 * Math.sin(b), hour = ((time % 86400000) / 3600000 - 12) * 15 + lon + minutes / 4;
  return Math.asin(Math.sin(lat * rad) * Math.sin(tilt * rad) + Math.cos(lat * rad) * Math.cos(tilt * rad) * Math.cos(hour * rad)) / rad;
}
const stops = JSON.parse(readFileSync(new URL('../../../design-system/line/sky.json', import.meta.url), 'utf8')).dark;
/** The heights of the sun, in tenths of a degree, at which the sky has this colour; empty for a colour no sky has. */
function heightsOf(colour) {
  const all = [];
  for (let h = -20; h <= 14; h += 0.1) {
    const i = Math.max(1, stops.findIndex((s) => h < s.sun)), [a, b] = h >= stops.at(-1).sun ? [stops.at(-1), stops.at(-1)] : [stops[i - 1], stops[i]], share = a === b || h < a.sun ? 0 : (h - a.sun) / (b.sun - a.sun);
    if (colour.every((n, c) => Math.abs(n - (a.sky[c] + (b.sky[c] - a.sky[c]) * share)) <= 1.01)) all.push(h);
  }
  return all;
}
/** Where the example aircraft is at a second of the flight, and the height of the sim's sun over it at a moment of the flight's clock. */
function sunAt(time, sample) {
  const t = (time - started) / 1000, i = Math.max(1, track.findIndex(([when]) => when > t)), [[from, a], [to, b]] = t >= track.at(-1)[0] ? [track.at(-1), track.at(-1)] : [track[i - 1], track[i]], share = to > from ? Math.min(1, Math.max(0, (t - from) / (to - from))) : 0;
  return sun({ lat: a.lat + (b.lat - a.lat) * share, lon: a.lon + (b.lon - a.lon) * share }, sample.sim + time - sample.now);
}
const NEAR = 2;
/** The middle of the picture is this far from the aircraft at most, in degrees of the sun: a quarter of an hour. */
const BESIDE = 4;
/** The left edge is the way behind, the right edge the way ahead: the sun of now stands between them. Before the flight and after it they are its two ends. */
function skyFaults(samples) {
  const wrong = [], middles = [], fits = (colour, height) => heightsOf(colour).some((h) => Math.abs(h - height) <= NEAR);
  for (const s of samples.filter((x) => x.sky && x.sim)) {
    const [left, middle, right] = s.sky, here = sunAt(s.now, s), said = `${new Date(s.sim).toISOString().slice(11, 16)}Z in the sim, sun at ${here.toFixed(1)}`;
    if (![left, middle, right].every((c) => heightsOf(c).length)) { wrong.push(`${said}: a colour no sky has`); continue; }
    if (s.over) {
      // The first screen again: the light of now where the aircraft stands.
      if (!fits(left, here)) wrong.push(`${said}: the sky of the first screen is not the one of now, ${left}`);
    } else if (s.off && s.now >= s.off && !s.on) {
      if (Math.max(...heightsOf(left)) < here - NEAR) wrong.push(`${said}: the sky behind is later than now, ${left}`);
      if (Math.min(...heightsOf(right)) > here + NEAR) wrong.push(`${said}: the sky ahead is earlier than now, ${right}`);
      if (!heightsOf(middle).some((h) => Math.abs(h - here) <= BESIDE)) wrong.push(`${said}: the sky in the middle is not the one around the aircraft, ${middle}`);
    } else if (!fits(left, sunAt(s.off ?? s.planned, s))) wrong.push(`${said}: the sky at the left is not the one of off blocks, ${left}`);
    middles.push([s.sim, Math.max(...heightsOf(middle))]);
  }
  if (middles.length < 100) return [...wrong, `only ${middles.length} looks at the sky`];
  // The middle is that of the part of the line in the picture, which goes on in steps and at off blocks is still the one before the flight: so it is taken from its highest.
  const flown = samples.filter((x) => x.sky && x.off && !x.on).map((x) => heightsOf(x.sky[1])).filter((h) => h.length), highest = Math.max(...flown.map((h) => h[0])), last = Math.max(...(flown.at(-1) ?? []));
  if (!(highest - last >= 5)) wrong.push(`the sun in the middle went down by less than 5 degrees over the flight: ${highest.toFixed(1)} to ${last.toFixed(1)}`);
  // With the aircraft on its stand and the sim's clock standing, the sky of the flight stands too.
  const stood = samples.filter((x) => x.sky && x.on && !x.over).map((x) => heightsOf(x.sky[0])).filter((h) => h.length), ends = [stood[0], stood.at(-1)].map((h) => (h ? (h[0] + h.at(-1)) / 2 : NaN));
  if (stood.length < 20) wrong.push(`only ${stood.length} looks at the sky after on blocks`);
  else if (Math.abs(ends[0] - ends[1]) > 1) wrong.push(`the sky of the flown flight went on, from a sun at ${ends[0].toFixed(1)} to ${ends[1].toFixed(1)}`);
  return wrong;
}

function faultsOf({ seen, samples, came, thrown, flown }) {
  const wrong = [];
  if (came.join() !== 'splash,window') wrong.push(`the program did not come through its splash: ${came.join() || 'nothing seen'}`);
  for (const [name, [work, done]] of Object.entries(ACTIONS)) {
    const from = seen.findIndex(work);
    if (from < 0) wrong.push(`${name}: no step was at work`);
    else if (!seen.slice(from).some(done)) wrong.push(`${name}: no mark that it is done`);
  }
  for (const name of STOPS) if (!seen.some(stop(name))) wrong.push(`${name} was never done`);
  if (!seen.some((x) => /Closing your apps/.test(x.banner)) || /Closing/.test(seen.at(-1).banner ?? '')) wrong.push('the closing of the apps was not told to its end');
  if (seen.some((x) => x.old)) wrong.push('an old page was drawn');
  if (!flown) wrong.push('the flight was not finished: no first screen again');
  return [...wrong, ...skyFaults(samples), ...thrown.map((e) => `the page threw: ${e}`)];
}

const folder = flight();
let own;
const seen = [], samples = [];
try {
  own = await openOwn({ before: WATCH, speed: SPEED, fixture: join(folder, 'example-flight.jsonl'), logbook: null, more: ['--pegasus', 'handled', '--book-page', 'airlines'], settings: {
    scenarios: ['vamsysVatsim', 'justFly'], tools: { msfs2024: true, activeSky: true, vpilot: true, pegasus: true }, defaults: 4, vatsim: { value: '9000001' },
    makePlan: true, bookForMe: true, handlePegasus: true, submitReport: true, closeTools: true,
  } });
  const { page, program } = own;
  let looked = 0, over = false;
  /** Takes what the page wrote down, and every two seconds a look at the sky beside what the program tells of the flight. */
  const look = async () => {
    seen.push(...await page.evaluate('window.__seen.splice(0)'));
    if (Date.now() - looked < 2000) return;
    looked = Date.now();
    const drawn = await page.evaluate(`(() => { const s = document.querySelector('.wl-sky-ground')?.style; return s && ['left', 'middle', 'right'].map((at) => s.getPropertyValue('--wl-sky-ground-' + at)); })()`);
    const told = await (await fetch(`${program.url}api/state`)).json(), time = (x) => (x ? Date.parse(x) : null);
    samples.push({ over, now: time(told.now), sim: time(told.values?.simTime?.value), planned: time(told.flight?.plan?.times?.offBlocks), off: time(told.flight?.stages?.find((x) => x.id === 'taxiOut')?.at), on: told.stage?.id === 'onStand' ? time(told.stage.since) : null,
      sky: drawn?.every(Boolean) && told.flight?.plan ? drawn.map((c) => c.match(/\d+/g).slice(0, 3).map(Number)) : null });
  };
  const until = async (what, expression, seconds) => {
    for (const end = Date.now() + seconds * 1000; Date.now() < end; await sleep(300)) { await look(); if (await page.evaluate(`!!(${expression})`)) return; }
    throw new Error(`${what}: not there after ${seconds} s. The page says: ${(await page.evaluate("document.querySelector('.wl-root')?.innerText") ?? 'nothing').replace(/\s+/g, ' ').slice(0, 400)}`);
  };
  const press = async (what, selector, seconds, text) => { await until(what, found(selector, text), seconds); await page.evaluate(`${found(selector, text)}.click()`); };
  const picture = async (name) => { if (shots) writeFileSync(join(shots, `${name}.png`), await page.shot()); };
  const by = (id) => `[data-press="${id}"]`;

  await until('the flights of the airline', found(by('fly.pick.where'), 'XEXB'), 40);
  await picture('1-first-screen');
  await press('the list of flights', by('fly.lists.aircraft'), 10);
  await press('a flight', by('fly.lists.aircraft'), 10, 'XAMPLE101');
  await press('the list of aircraft', by('fly.pick.craft'), 10);
  await press('an aircraft', by('fly.pick.craft'), 40, 'X-');
  await press('Dispatch', by('fly.dispatch'), 10);
  await until('the booking at work', `document.querySelector('.wl-root[data-act="act.book"] .wl-steps-under__step[data-state="work"]')`, 10);
  await picture('2-booking');
  await until('ready to push back', `document.querySelector('.wl-root:not([data-act])') && ${found('.wl-sentence', 'Push back')}`, 200);
  await picture('3-ready');
  await press('Leave in cruise', by('away.leave'), 260);
  await picture('4-leave');
  await press('Leave now', by('away.now'), 10);
  await until('away', `document.querySelector('.wl-away-mark')`, 30);
  await picture('5-away');
  await press('back again', by('away.back'), 10);
  await until('on the stand, the report open', found(by('deb.done'), ''), 300);
  await picture('6-landed');
  await until('the report sent and the network left', `['Report sent', 'Off '].every((name) => [...document.querySelectorAll('.wl-steps-under__step[data-state="done"]')].some((e) => e.textContent.includes(name)))`, 120);
  await picture('7-report');
  await until('the closing told', `/Closing your apps/.test(document.querySelector('.wl-banner [role="status"]')?.textContent)`, 260);
  await picture('8-closing');
  await until('the closing over', `!/Closing/.test(document.querySelector('.wl-banner [role="status"]')?.textContent ?? '')`, 120);
  await picture('9-debrief');
  await press('Done', by('deb.done'), 10);
  over = true;
  await until('the first screen again', `document.querySelector('.wl-where-to__field')`, 20);
  await sleep(3000);
  await look();
  await picture('10-done');

  const run = { seen, samples, came: own.came, thrown: own.faults, flown: true }, wrong = faultsOf(run);
  // Each check, shown the fault it is there for.
  const without = (change) => seen.map((x) => ({ ...x, ...change(x) })), planted = {
    'no splash': { came: ['window'] }, 'an old page': { seen: without((x) => ({ old: x === seen[3] })) }, 'the page throws': { thrown: ['a planted fault'] },
    'no steps': { seen: without(() => ({ steps: [] })) }, 'no done marks': { seen: without((x) => ({ away: false, stops: x.stops.map(([w]) => [w, 'ahead']), steps: x.steps.map(([w, s]) => [w, s === 'done' ? 'work' : s]) })) },
    'the sky of the PC clock': { samples: samples.map((s) => ({ ...s, sim: s.now })) }, 'a sun an hour late that goes down as it should': { samples: samples.map((s) => ({ ...s, sim: s.sim && s.sim - 3600_000 })) }, 'a sun an hour early': { samples: samples.map((s) => ({ ...s, sim: s.sim && s.sim + 3600_000 })) }, 'a sky that stands still': { samples: samples.map((s) => ({ ...s, sky: s.sky && samples.find((x) => x.sky).sky })) },
  };
  for (const [name, change] of Object.entries(planted)) {
    const found = faultsOf({ ...run, ...change }).filter((w) => !wrong.includes(w));
    // An hour beside the sun is found by the middle of the sky itself, whatever else sees it too.
    if (!(/^a sun an hour/.test(name) ? found.some((w) => /the sky in the middle/.test(w)) : found.length)) wrong.push(`the check did not see the planted fault: ${name}`);
  }
  for (const w of new Set(wrong)) console.log(`  ${w}`);
  console.log(`${Object.keys(ACTIONS).length} actions, ${STOPS.length} stops, ${samples.filter((s) => s.sky).length} looks at the sky, ${Object.keys(planted).length} planted faults: ${wrong.length ? `${wrong.length} wrong` : 'all right'}`);
  if (wrong.length) process.exitCode = 1;
} finally {
  if (shots) {
    writeFileSync(join(shots, 'seen.json'), JSON.stringify({ seen, samples, came: own?.came, thrown: own?.faults }));
    const log = own && join(own.program.data, 'replay', 'logs', 'waypoint.log');
    if (log && existsSync(log)) writeFileSync(join(shots, 'program.log'), readFileSync(log));
  }
  await own?.stop();
  gone(folder);
}
