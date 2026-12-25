// Every place of the new pages for the runs of the tablet and the phone, as views.mjs has those of today: each view of src/testing/pageViews.ts, whole,
// with what lies over it. And beside them the locked page, and the four places as the example flight of the program feeds them.
import { pageViews } from '../src/testing/pageViews.ts';
import { doAll, guard, hasRead, openHeld } from './held.mjs';
import { sleep } from './edge.mjs';

/** The search of the address that shows the new pages. */
export const SEARCH = '?look=line';
/** Something of the page is drawn: a page, the lock, or that nothing answers. */
export const DRAWN = `!!document.querySelector('.wl-app-shell main, .wl-lock-card, .wl-page-first, .wl-sentence')`;
/** What lies over a page. */
export const OVER = '.wl-popover, .wl-bottom-sheet, .wl-dialog';

/** Opened by a press that the PC alone has, so in the tablet there is no such place: what is not there, and why. test:tablet-lock looks that it is not. */
const PIN = 'the PIN is set on the PC', REPORT = 'the report is written on the PC; the tablet has around/report-tablet';
export const PC_ONLY = {
  'first/name': ['[data-press="first.save.name"]', "the core tells the pilot's name to the PC's own window alone, so it is asked there alone"],
  'flows/add': ['[data-press="flows.add.open"]', 'an app is added on the PC'],
  'settings/phoneOff': ['[data-press="set.pin.open"]', PIN], 'settings/pin': ['[data-press="set.pin.open"]', PIN],
  'look/refused': ['input[type="file"]', 'own pictures are added on the PC'],
  'around/report': ['[data-press="report.remove"]', REPORT], 'around/opened': ['[data-press="report.remove"]', REPORT], 'around/toast': ['[data-press="report.remove"]', REPORT],
};
/** Another page in the tablet than a device is given, on purpose: by the places, and why. Their boxes and their words are not held beside the PC's; where a control is missing for the PC alone, test:tablet-lock looks at them. */
export const APART = [
  [/^flows\//, 'swapping, moving and adding programs is on the PC'], [/^first\/(apps?|device)$/, 'which programs are used is chosen on the PC'],
  [/^(settings|look)\//, 'the rows of the window, of phones, of backups, of updates and of own pictures say there that the PC changes them'],
  [/^lock/, 'the lock has its own keys in the tablet'],
  [/^standing\/(newer|notThrough|byHand|ready|several)$/, 'an update of wayPoint is told on the PC'],
  [/^around\/(question|report-tablet)$/, 'the question before something opens on the PC, and what stands in place of the report, are in the tablet alone'],
];

/** Drawn in one tall window, for a picture of the whole page: each is in its own scene as well. */
const TWICE = ['debrief-whole'];

const locked = (more) => () => ({ told: null, lock: { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 2, ...more }, until: '.wl-lock-card' });
const own = { lock: { '': locked({}), waits: locked({ waitSeconds: 40, messagesWaiting: 1 }) } };

const pressPlace = (name) => `(() => { const b = [...document.querySelectorAll('.wl-nav-rail__place')].find((e) => e.textContent.trim() === ${JSON.stringify(name)}); b?.click(); return !!b; })()`;
const SECTIONS = { Fly: '.wl-line', Flows: '.wl-step-list__step', Logbook: '[role="tabpanel"] > :not(:empty)', Settings: '[data-press^="plg."]' };

/** The places by their names, "scene/view": all of them, or those whose name is one of `only` or begins with it and "/". */
export function namesOf(only, tablet = false) {
  const all = [...Object.entries(pageViews).filter(([scene]) => !TWICE.includes(scene)), ...Object.entries(own)].flatMap(([scene, views]) => Object.entries(views).map(([view, make]) => [view ? `${scene}/${view}` : scene, make]));
  const live = Object.keys(SECTIONS).map((name) => [`live/${name.toLowerCase()}`, name]);
  const found = [...all, ...live].filter(([name]) => (!only || only.some((o) => name === o || name.startsWith(`${o}/`))) && !(tablet && name in PC_ONLY));
  const strange = only?.filter((o) => ![...all, ...live].some(([name]) => name === o || name.startsWith(`${o}/`))) ?? [];
  if (strange.length) throw new Error(`no place ${strange.join(', ')}`);
  return found;
}

/**
 * The places of the new pages, as [name, how to get there]; the page goes to the tablet's version where `page.url` is one, and is a device there.
 * `wrongs` holds what no page may do, since it was last emptied. `leaves`: a link
 * leads where it leads, for a run that looks at that. `through`: the addresses the program itself answers. `device`: the page is told that it is on a phone.
 */
export async function linePlaces(page, program, { only, tablet = false, leaves = false, device = false, through = [] } = {}) {
  const now = { answers: {}, count: new Map(), asking: new Map() }, wrongs = [];
  await guard(page, program.url, now, (why) => { if (!wrongs.includes(why)) wrongs.push(why); });
  const reachHeld = (make) => async () => {
    const inTablet = page.url.includes('/tablet/'), { flat, hides, only: _, needs, tiles, says, whole, ...held } = make();
    now.through = through;
    const here = inTablet || device ? 'device' : held.lock?.here ?? 'pc';
    const place = { ...held, tablet: inTablet, leaves, lock: { ...held.lock, here } };
    await openHeld(page, program.url, place, now);
    place.over = place.opens;
    now.held = place;
    await toPlace(page, place, true);
    await hasRead(page, now);
  };
  const reachLive = (name) => async () => {
    Object.assign(now, { through: true, held: null, asking: new Map() });
    await page.go(page.url.includes('/tablet/') ? `${program.url}tablet/${SEARCH}` : `${program.url}${SEARCH}`);
    await page.until(`!!document.querySelector('.wl-nav-rail__place:enabled')`, 'the places');
    await page.until(pressPlace(name), name);
    await page.until(`!!document.querySelector(${JSON.stringify(SECTIONS[name])})`, name);
    await sleep(500);
  };
  const reachOf = (how) => (typeof how === 'string' ? reachLive(how) : reachHeld(how)), places = namesOf(only, tablet).map(([name, how]) => [name, reachOf(how)]);
  /** One place by its name, whether it is among the asked ones or not. */
  const one = (name) => reachOf(namesOf([name]).find(([n]) => n === name)[1]);
  /** Again after the window has another size: a list that a size has closed is opened, and the page scrolled to where the place is. */
  const again = async () => {
    if (!now.held) return;
    if (now.held.anew && !await page.evaluate(`!!document.querySelector('${OVER}')`)) await openHeld(page, program.url, now.held, now);
    await toPlace(page, now.held, false);
  };
  return { places, wrongs, again, one, held: reachHeld };
}

async function toPlace(page, held, first) {
  if (held.opens && !await page.evaluate(`!!document.querySelector('${OVER}')`)) {
    // A pilot presses what is in sight: a list that opens as the page still scrolls is closed by that.
    const { press = held.opens[0], row } = typeof held.opens[0] === 'string' ? {} : held.opens[0];
    if (row === undefined) await page.evaluate(`(async () => { document.querySelector(${JSON.stringify(press)})?.scrollIntoView({ block: 'nearest' }); await new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 200); }); })()`);
    await doAll(page, held.opens);
    await sleep(100);
  }
  if (held.to && (first || !held.to.once)) await page.evaluate(`(${scrollTo})(${JSON.stringify(held.to)})`);
}
/** In the page. */
function scrollTo(to) {
  const main = document.querySelector('main');
  if (to === 'foot') { main.scrollTop = main.scrollHeight; return; }
  const at = to.at ? document.querySelector(to.at) : [...document.querySelectorAll('h2, h3')].find((h) => h.textContent === to.heading);
  if (at) main.scrollTop += at.getBoundingClientRect().top - main.getBoundingClientRect().top - to.gap;
}
