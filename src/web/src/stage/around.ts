// The lines about wayPoint itself over the head of every page: a lost core, a countdown, the apps that close, an app or a backup that needs
// the pilot, the run before, a newer wayPoint, and newer versions of the pilot's apps. Pure, like the stages: what is asked, when and in which order is today's.
import { backupWords } from '../backupWords.ts';
import type { PageId } from '../page.ts';
import { flightOpen } from '../flightEnd.ts';
import { TRY_AGAIN } from '../phrases.ts';
import type { ClosingView, Snapshot } from '../state.ts';
import { DOWNLOAD, newerName, updateLine, updateWords } from '../update.ts';
import { appBanner, banners, closingBanner, countdownBanner, leftOpenReason, listed, windowsAsks, type BannerText } from '../viewModel.ts';
import { nameOf, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { countdownOf } from './dialogs.ts';
import { interrupted } from './interrupted.ts';
import { ON_THE_PC as CHANGE_ON_THE_PC, settingsUnread } from './settings.ts';
import { notSaved, UNREAD } from './trouble.ts';

type Place = 'pc' | 'device';
/** `press` is its id in the maps, `args` what it is sent with. `href`: it leads out, and the browser follows it. */
export interface LinePress { label: string; press: string; args?: object; href?: string; /** What is told once it is done. */ done?: { title: string; body: string } }
/** An app that is being closed, or was left open with why. One that has closed is not told any more. */
export interface LineApp { label: string; text: string }
export interface AroundLine {
  id: 'leftOff' | 'lost' | 'count' | 'gate' | 'closing' | 'app' | 'backup' | 'recorder' | 'settings' | 'crash' | 'update' | 'apps' | 'hand';
  /** Its rows in the maps. */
  wire?: string; act?: 'act.closing' | 'act.update';
  tone: 'plain' | 'caution'; icon: string;
  /** What it is about, and what follows from it. What the core said to a press takes the place of the second. */
  title: string; body?: string;
  /** What ticks after the words. It is not read out. */
  count?: string;
  /** wayPoint is at work. */
  work?: true;
  actions: LinePress[];
  apps?: LineApp[];
}
export interface AroundPage { lost: boolean; place: Place; page: PageId; /** The sim's tablet, which updates nothing: its page says nothing of a newer wayPoint. */ tablet?: boolean; /** The flow chosen on Fly; without one nothing is said of its apps. */ scenario?: string | null; /** The page is on its way, so nothing of it says that the settings can't be read. */ waits?: boolean }

/** The words of a line. */
export const lineText = ({ title, body }: Pick<AroundLine, 'title' | 'body'>): string => both(title, body);
const both = (title: string, body?: string) => (body ? `${title}${/[.?]$/.test(title) ? '' : '.'} ${body}` : title);
const caution = { tone: 'caution', icon: 'needs-you' } as const;
const ON_THE_PC = 'Answer on the PC.';
const ONLY_SHOWS = 'This one only shows your flight. It starts and sends nothing.', TAKE_OVER = 'Take over on the PC.';
/** So many apps are named in the line about their newer versions; the others are a figure. */
const NAMED = 3;

/** An app of the pilot's brings its own name. */
const called = ({ id, name }: ClosingView['tools'][number]): string => name ?? nameOf(id);
export const appsOf = ({ tools }: Pick<ClosingView, 'tools'>, asks: boolean): LineApp[] => tools.map((t) => ({ ...t, label: called(t) })).map(({ label, state, ...t }) => ({
  label: label[0].toUpperCase() + label.slice(1), text: state === 'closing' ? 'Closing' : state === 'waiting' ? `Waits: ${leftOpenReason(t, asks)}` : `Left open: ${leftOpenReason(t, asks)}`,
}));

const COUNTING = ['countdown', 'held'];
/** The countdown that can be stopped. On the page of a flight only the one that closes the apps: the others stand at their own steps there. */
function countdown(s: Snapshot, { lost, page }: AroundPage): AroundLine | null {
  const c = countdownOf(s, lost);
  if (!c || (c.press !== 'close.keep' && page === 'flight')) return null;
  const { title, body, count } = countdownBanner(s, lost, () => {}, () => {}, () => {})!, closing = c.press === 'close.keep' ? live.closing(s) : null;
  return {
    id: 'count', ...(closing && { wire: 'close.count', act: 'act.closing' }), ...caution, title: say(title), ...(body && { body }), count, actions: [{ label: c.label, press: c.press, args: c.args }], ...(closing?.tools.length && { apps: appsOf(closing, live.closesAdministrators(s) === true) }),
  };
}

/** What there is to say once of the apps left open: the helper that didn't start, or the setting that is off. One without a window, or that asks something, it would not close. */
function offered(s: Snapshot, { tools }: ClosingView, here: boolean): Pick<AroundLine, 'body' | 'actions'> | null {
  const those = live.closesAdministrators(s) ? [] : tools.filter((t) => t.administrator && t.why === 'refused'), one = those.length === 1, names = listed(those.map(called));
  if (tools.some((t) => t.why === 'noHelper')) return { body: "wayPoint's helper for closing apps is missing or was changed. Install wayPoint again.", actions: [] };
  if (!those.length) return null;
  const run = those.length === tools.length ? (one ? 'It runs as administrator.' : 'They run as administrator.') : one ? `${names} runs as administrator.` : `${names} run as administrator.`;
  // The setting is the PC's.
  return here ? { body: `${run} ${one ? 'wayPoint can close it too.' : 'wayPoint can close them too.'}`, actions: [{ label: 'Show the setting', press: 'close.setting' }] } : { body: run, actions: [] };
}

/** After "Stop for tonight": only what is known to stay is named, and what the press ends. */
function stopped(s: Snapshot, { round, stays }: ClosingView): AroundLine {
  const { booking, flightPlan, disconnects } = stays ?? {};
  const left = booking && flightPlan ? 'Your booking and your flight plan on {network} stay.' : booking ? 'Your booking stays.' : flightPlan ? 'Your flight plan on {network} stays.' : null;
  return {
    id: 'closing', wire: 'close.count', act: 'act.closing', ...caution, title: 'Stopped for tonight.',
    body: [say([left, disconnects && 'Closing the apps also disconnects {client}.'].filter(Boolean).join(' ')), windowsAsks(s)].filter(Boolean).join(' ') || undefined,
    actions: [{ label: 'Close the apps', press: 'close.now', args: { round } }, { label: 'Keep them open', press: 'close.keep', args: { round } }],
  };
}

/** MSFS went before off blocks. The page of the flight has the press at its step, and an interrupted one has "End as incomplete". */
function gate(s: Snapshot, { page }: AroundPage): AroundLine | null {
  const at = live.atGate(s), here = page === 'flight', cut = interrupted(s), said = here && (cut || live.startingSim(s) === 'closed');
  // The page of the flight has "Stop for tonight" beside it.
  if (at === 'longAgo') return {
    id: 'gate', wire: 'gate.kept', ...caution, title: 'This flight is more than 12 hours old.', body: 'wayPoint does nothing for it until you press Go on.',
    actions: [{ label: 'Go on', press: 'more.goOn', args: { flight: live.flightId(s) } }, ...(here ? [] : [{ label: 'Stop for tonight', press: 'more.tonight', args: { flight: live.flightId(s) } }])],
  };
  // What of it a restart found gone stands at its step.
  if (!at || at === 'stands' || (at === 'allGone' && here)) return null;
  return {
    id: 'gate', wire: 'gate.kept', tone: 'plain', icon: 'info',
    title: at === 'allGone' ? 'Your flight is kept.' : said ? 'Your flight and your apps are kept.' : 'MSFS closed. Your flight and your apps are kept.',
    actions: here || cut ? [] : [{ label: 'Stop for tonight', press: 'more.tonight', args: { flight: live.flightId(s) } }],
  };
}

function closing(s: Snapshot, { place, tablet }: AroundPage): AroundLine | null {
  const c = live.closing(s);
  if (!c || COUNTING.includes(c.state)) return null;
  if (c.state === 'asks') return stopped(s, c);
  const said = closingBanner(s, false, () => {}), at = { id: 'closing', wire: 'close.count', act: 'act.closing', tone: 'plain' } as const, actions: LinePress[] = [], apps = appsOf(c, live.closesAdministrators(s) === true);
  if (!said) return null;
  if (c.state === 'left') return { ...at, actions, icon: 'info', title: `Still open: ${c.tools.map(called).join(', ')}.`, apps, ...offered(s, c, place === 'pc' && !tablet) };
  return { ...at, actions, icon: c.state === 'closing' ? 'power' : 'info', title: said.title, ...(c.state === 'closing' && { work: true }), ...(apps.length && { apps }) };
}

/** Several wayPoints on the PC: which of them acts. */
function hand(s: Snapshot, { place }: AroundPage): AroundLine | null {
  const has = live.hand(s), at = { id: 'hand', wire: 'hand.line' } as const, here = place === 'pc';
  switch (has) {
    case 'other': return {
      ...at, ...caution, title: 'Another wayPoint is at work on this PC.', body: here ? ONLY_SHOWS : `${ONLY_SHOWS} ${TAKE_OVER}`,
      actions: here ? [{ label: 'Take over here', press: 'hand.take' }] : [],
    };
    case 'takenInFlight': return { ...at, ...caution, title: 'This wayPoint follows your flight now.', body: 'Close your apps and send any report yourself.', actions: [] };
    case 'taken': return { ...at, tone: 'plain', icon: 'info', title: 'This wayPoint is at work on this PC now.', actions: [] };
    default: return null;
  }
}

/** A program is started by the pilot at the PC only. */
function app(s: Snapshot, { lost, place }: AroundPage): AroundLine | null {
  let args: object | undefined;
  const said = appBanner(s, lost, (key, start) => { args = { key, start }; });
  if (!said) return null;
  // The banner's own presses only say here what they send.
  const press = (p: BannerText['action']): LinePress[] => { args = undefined; p?.run(); return p && args ? [{ label: p.label, press: 'app.answer', args }] : []; };
  const here = place === 'pc';
  return {
    id: 'app', wire: 'app.notice', ...caution, title: said.title, body: said.offer ? `${said.body} ${here ? said.offer : ON_THE_PC}` : said.body,
    actions: here ? [...press(said.action), ...press(said.second)] : [],
  };
}

function backup(s: Snapshot, { lost, page, place }: AroundPage): AroundLine | null {
  const n = live.backupNotice(s);
  if (!n || lost || page === 'flight') return null;
  const { title, body } = backupWords(n), here = place === 'pc', asks = n.state === 'failed' || n.state === 'damaged', leave = (label: string): LinePress => ({ label, press: 'set.backup.leave' });
  return {
    id: 'backup', wire: 'backup.notice', ...caution, title, body: asks && !here ? `${body} ${ON_THE_PC}` : body, ...(n.state === 'replacing' && { work: true }),
    actions: !here ? [] : n.state === 'failed' ? [{ label: TRY_AGAIN, press: 'set.backup.again' }, leave('Not now')]
      : n.state === 'damaged' ? [...(n.at ? [{ label: 'Use it', press: 'set.backup.use', args: { at: n.at }, done: { title: 'Your flights are back', body: `${n.flights} from the backup. The damaged file is kept.` } }] : []), leave('Close')] : n.state === 'beside' ? [leave('Close')] : [],
  };
}

/** Names of several words: an "and" between two would read as one of theirs. */
const apart = (names: string[]) => (names.length > NAMED ? listed(names) : names.join(', '));
const DAMAGED = 'Your settings file was damaged.';
/** On Fly and Settings, and on the first start that may come of it. What is off is the core's word; of many the rest stand in its list. */
function leftOff(s: Snapshot, { page, place, tablet }: AroundPage): AroundLine | null {
  const off = live.leftOff(s), here = place === 'pc' && !tablet;
  if (off && page === 'firstRun') return { id: 'leftOff', wire: 'set.leftOff', ...caution, title: DAMAGED, actions: [] };
  if (!off?.length || !['start', 'flight', 'settings'].includes(page)) return null;
  const names = apart(off.map((o) => o.name));
  return {
    id: 'leftOff', wire: 'set.leftOff', ...caution, title: DAMAGED, body: [off.length > 1 ? `wayPoint switched these off: ${names}.` : `wayPoint switched this off: ${names}.`, !here && CHANGE_ON_THE_PC].filter(Boolean).join(' '),
    actions: here ? [{ label: 'Show the setting', press: 'set.leftOff.show', args: off[0] }, { label: 'Close', press: 'set.leftOff.close' }] : [],
    ...(off.length > NAMED && { apps: off.map(({ name }) => ({ label: name, text: 'Off' })) }),
  };
}

/** On Start alone: the run before this one. */
function crash(s: Snapshot): AroundLine | null {
  // The core offers a start exactly while no flight is open.
  if (!live.crashedLastTime(s) || !live.offer(s)) return null;
  return { id: 'crash', wire: 'crash.ask', tone: 'plain', icon: 'info', title: 'wayPoint stopped unexpectedly last time.', actions: [{ label: 'Report it', press: 'report.crash' }, { label: 'Not now', press: 'report.crashSeen' }] };
}

/** Everywhere else a newer wayPoint is only named. Never while a flight is open. */
function named(s: Snapshot): AroundLine | null {
  const title = flightOpen(s) ? null : updateLine(live.update(s) ?? undefined);
  return title ? { id: 'update', wire: 'update.line', tone: 'plain', icon: 'info', title, actions: [] } : null;
}

/** On Start of the PC alone: the PC is what is updated. */
function update(s: Snapshot, place: Place): AroundLine | null {
  const u = live.update(s), at = { id: 'update', wire: 'update.line', tone: 'plain', icon: 'refresh' } as const;
  if (!u || place !== 'pc' || flightOpen(s)) return null;
  if (u.state === 'installing') return { ...at, act: 'act.update', work: true, title: `Getting wayPoint ${newerName(u)}`, body: 'It closes and starts again by itself.', actions: [] };
  if (u.state === 'ready') return { ...at, title: `Version ${newerName(u)} is ready.`, body: 'Restart to update.', actions: [{ label: 'Restart', press: 'update.press', args: { press: 'install' } }] };
  if (u.state !== 'newer' || !u.prompt) return null;
  const { title, body } = updateWords(u);
  return {
    ...at, ...(u.failed ? caution : { icon: 'info' }), title, body,
    actions: [u.inApp ? { label: 'Update and restart', press: 'update.press', args: { press: 'install' } } : { label: 'Open the download page', press: 'update.page', href: DOWNLOAD }, { label: 'Later', press: 'update.press', args: { press: 'later' } }],
  };
}

/** On Start alone: the apps of the chosen flow with a newer version, but for those the pilot said "Not now" to. Nothing of a flight waits for it. */
function apps(s: Snapshot, { place, tablet, scenario }: AroundPage): AroundLine | null {
  const told = live.appUpdates(s);
  if (!told || !scenario || flightOpen(s)) return null;
  const flow = Object.hasOwn(told.flows, scenario) ? told.flows[scenario] : [], newer = flow.flatMap((id) => told.apps.filter((a) => a.id === id && !a.told));
  if (!newer.length) return null;
  const [first] = newer, more = newer.length - NAMED, names = newer.slice(0, NAMED).map((a) => (more > 0 ? a.name : `${a.name} ${a.newest}`));
  return {
    id: 'apps', wire: 'apps.line', tone: 'plain', icon: 'info',
    ...(newer.length === 1 ? { title: `${first.name} ${first.newest} is out`, body: `You have ${first.installed}.` }
      : { title: more > 0 ? `Newer versions are out: ${names.join(', ')} and ${more} more.` : `Newer versions are out: ${names.slice(0, -1).join(', ')} and ${names.at(-1)}.` }),
    actions: [...(place === 'pc' && !tablet ? [{ label: 'Show in Flows', press: 'fly.apps.show', args: { scenario, app: first.id } }] : []), { label: 'Not now', press: 'fly.apps.later', args: { scenario } }],
  };
}

/** An open flight's own sentence says that it is not saved. One that was interrupted has no such sentence, and no line of a backup. */
function recorder(s: Snapshot, { page }: AroundPage): AroundLine[] {
  if (page === 'flight' && !interrupted(s)) return [];
  return banners(page === 'flight' ? { ...s, backup: undefined } : s, false, false).map(plain('recorder'));
}

const plain = (id: 'lost' | 'recorder') => (b: BannerText): AroundLine => ({ id, ...(id === 'recorder' && { wire: 'rec.line' }), ...caution, title: b.title, body: b.body, actions: [] });
/** Where no sentence of a flight says it: on Start, on the first questions, which are asked again while nobody can read the answers, while the page of a flight is on its way, and on one that was interrupted. */
const saysNot = (s: Snapshot, { page, waits }: AroundPage): boolean => page === 'start' || page === 'firstRun' || (page === 'flight' && (!!waits || interrupted(s)));
const unread = (s: Snapshot, at: AroundPage): AroundLine[] => (saysNot(s, at) && settingsUnread(s) ? [{ id: 'settings', wire: 'set.unread', tone: 'caution', icon: 'failed', ...UNREAD, actions: [] }] : []);
/** Under it that the flight was not being saved, by the last that was told. */
const lostLines = (s: Snapshot): AroundLine[] => banners(null, true, false).map(plain('lost')).map((l) => ({ ...l, body: [l.body, notSaved(s)].filter(Boolean).join(' ') }));
const NEWS: readonly PageId[] = ['flows', 'logbook', 'settings'];
/**
 * The first is the one that shows; the others are one press behind it. Without the core only that is said, once: a flight's own sentence says
 * it on its page, a debrief that is drawn takes the line away for its own (Debrief.tsx), and nothing else is of now.
 */
export function linesOf(s: Snapshot, at: AroundPage): AroundLine[] {
  if (at.page === 'firstRun') return at.lost ? [] : [...unread(s, at), leftOff(s, at)].filter((l) => l !== null);
  if (at.lost) return at.page === 'flight' ? [] : lostLines(s);
  if (live.emergency(s)) return [...unread(s, at), ...recorder(s, at)];
  // One of the two: a newer wayPoint goes first. The tablet does not show that one, so there it does not stand in the way either.
  const news = () => (at.tablet ? null : update(s, at.place) ?? (at.place === 'pc' ? null : named(s))) ?? apps(s, at);
  return [
    ...unread(s, at), countdown(s, at), hand(s, at), app(s, at), backup(s, at), ...recorder(s, at), closing(s, at), gate(s, at), leftOff(s, at), ...(at.page === 'start' ? [news(), crash(s)] : NEWS.includes(at.page) && !at.tablet ? [named(s)] : []),
  ].filter((l) => l !== null);
}
