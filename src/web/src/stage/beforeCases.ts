// The cases that stand between the pilot and Dispatch: each has its sentence, one button and a way round it. What is said here and what
// holds Dispatch back is one list, and the form (form.ts) draws the first of it.
import { simAirport, simNear, simTells } from '../flyModel.ts';
import { hereRow, jumpseatOver, jumpseatSays, type HereRow, type JumpseatPress, type JumpseatSays } from '../jumpseat.ts';
import { UNTIL_TOLD } from '../oldNames.ts';
import { CHECK_AGAIN, readThere, SITE_UNREAD } from '../phrases.ts';
import type { JumpseatAt, ListsAt, Snapshot } from '../state.ts';
import { knownTool, roleOf, withRole } from '../tools.ts';
import { knowsWay } from '../viewModel.ts';
import { calledOf, say } from '../wire/names.ts';
import { shortDate } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { activityOf, type ActivityMap } from './activity.ts';
import type { StageButton } from './buttons.ts';
import type { FormFly, FormLink } from './form.ts';
import { foundCase, noticesSay, type FoundShown } from './found.ts';
import type { StageSentence } from './sentence.ts';
import { parkedOff } from './parkedOff.ts';
import type { SmallStep } from './step.ts';

export type CaseId = 'unknownWay' | 'account' | 'signedOut' | 'asks' | 'notices' | 'jumpseat' | 'found' | 'otherPlan' | 'unsent' | 'jump' | 'stillConnected' | 'byHand';
export interface BeforeCase {
  id: CaseId;
  /** Its row in the map of the values. */
  wire?: string;
  sentence: StageSentence;
  /** The one button, and the ways round it. Without a button Dispatch is the way on. */
  press: FormLink | null;
  links: FormLink[];
  /** There is no Dispatch while it stands. */
  holds: boolean;
  /** Only the way to fly can be chosen: nothing else of the form counts now. */
  bare?: true;
  /** What became of something that is over: a line under the boxes, never the sentence. */
  line?: true;
  /** The route it is about, in place of the one that was chosen. */
  route?: { from: string | null; to: string | null };
  /** The large words over it, in place of the route. */
  title?: string;
  /** What was found before the flight, with the lines under the question. */
  found?: FoundShown;
}

/** The airport for a jumpseat, while the pilot chooses another one than wayPoint offers. */
export interface JumpseatPick { opened: boolean; to: string }
export interface JumpseatStep { stop: 'book'; steps: SmallStep[]; work: boolean; look: 'working' | 'turn' | 'failed' | 'stopped' | 'done' }

const words = (old: string): string => say(old.replaceAll(UNTIL_TOLD.airline, '{airline}').replaceAll('*', ''));
const caution = (text: string, second?: string): StageSentence => ({ tone: 'caution', icon: 'needs-you', text, ...(second && { second }) });
const airlineOf = (f: FormFly): string => f.identity?.name ?? 'Your airline';
/** What the airline's site asks before its flights can be read. */
export const ASKS: Partial<Record<ListsAt, string>> = { chooseAirline: '{airline} asks which airline.', robotCheck: '{airline} asks whether you are a person.' };
/** What the airline's site asks now, for the flights or for the aircraft of one. */
export const asksOf = (f: FormFly): string | null => ASKS[f.at] ?? (f.fleet && ASKS[f.fleet.at]) ?? null;
/** The airline's site lists no flight before the pilot has read its notices. */
export const noticesOf = (f: FormFly): boolean => f.at === 'noticesFirst' || f.fleet?.at === 'noticesFirst';
export const signedOutOf = (f: FormFly): boolean => f.airlineOut || f.at === 'signedOut' || f.fleet?.at === 'signedOut';
/** The airline can't be read at all before that time. A press on the flights alone can come too early where the aircraft and a jumpseat may still be read. */
export const atLimit = (f: FormFly): boolean => !!f.waits.flights && (f.at === 'limited' || f.fleet?.at === 'limited');
/** While a jumpseat has the airline's window the core refuses every reading. */
const HAS_WINDOW: readonly (JumpseatAt | undefined)[] = ['working', 'signedOut', 'chooseAirline', 'robotCheck', 'noticesFirst'];
/** Reading the airline again can bring something: the pilot has nothing to do first, and the core would not refuse it. */
export const readable = (s: Snapshot, f: FormFly): boolean => !signedOutOf(f) && !asksOf(f) && !noticesOf(f) && f.at !== 'notInUse' && !atLimit(f) && !HAS_WINDOW.includes(live.jumpseatAt(s));
/** The same for the flights, which also keep some of the turns for a booking. One reading under way serves. */
export const flightsReadable = (s: Snapshot, f: FormFly): boolean => readable(s, f) && !f.waits.flights && f.at !== 'reading' && !f.waiting;
/** One of the cases has this press, so nothing else offers it. */
export const offers = (cases: readonly (BeforeCase | null)[], press: string): boolean => cases.some((c) => !!c && [c.press, ...c.links].some((l) => l?.press === press));
// Opening the airline's site has none: beside the large field for where to a tablet has no room for it.
const icons: Partial<Record<string, string>> = { 'fly.lists.show': 'external', 'fly.jumpseat': 'swap', 'fly.lists.read': 'refresh' };

/** Where the airline has the pilot, as read last. After a jumpseat the core has read it before the list is read again. */
const hereOf = (s: Snapshot, f: FormFly): string | null => (f.at !== 'ready' && ['done', 'alreadyThere'].includes(live.jumpseatAt(s) ?? '') ? live.jumpseat(s)!.icao : null) ?? (f.lists.view?.kept ? null : f.lists.view?.from) ?? (f.airline ? live.airlineAirport(s)?.icao : null) ?? null;
/** What is offered of the jumpseat: never beside an open booking, and only from the airport of a list that was read. */
export function jumpseatRow(s: Snapshot, f: FormFly, opened: boolean): HereRow & { here: string | null; ready: boolean; leaves: boolean } {
  const view = live.jumpseat(s), over = jumpseatOver(view), listFrom = f.lists.view?.from ?? null, here = hereOf(s, f), on = f.airline && f.listed && !f.airlineOut;
  const ready = on && f.at === 'ready' && !!listFrom && !f.openBooking && over, unsure = !on || !!f.openBooking || (f.at === 'ready' && !listFrom);
  const row = hereRow({
    ready, unsure, here, live: simAirport(s), near: simNear(s), simFlight: simTells(s), landed: f.offered?.source === 'lastFlight' ? f.offered.icao : null, opened, simOff: live.sim(s) === 'off', after: view?.at ?? null,
  });
  return { ...row, here, ready, leaves: view?.at === 'working' };
}

/** How far the jumpseat is. Only the core's own word for it says that the pilot is there. */
export function jumpseatStep(s: Snapshot, f: FormFly, map: ActivityMap): JumpseatStep | null {
  const view = live.jumpseat(s), act = view && f.airline && activityOf(map, view.at);
  if (!view || !act) return null;
  const names = [say('Jumpseat in {airline}'), say('Read where {airline} has you'), `You are at ${view.icao}`], { state } = act;
  const steps = [...act.steps.map((x, i): SmallStep => ({ name: names[i], state: x.state })), { name: names[2], state: state === 'done' ? 'done' as const : 'toCome' as const }];
  // The core still looks where the pilot is, though the site gave no answer.
  const works = state === 'work' || view.at === 'noAnswer';
  return { stop: 'book', look: works ? 'working' : state as JumpseatStep['look'], work: works, steps: view.at === 'noAnswer' ? steps.map((x, i) => ({ ...x, state: i === 1 ? 'work' : 'toCome' })) : works || state === 'done' ? steps : [] };
}

function ofJumpseat(s: Snapshot, f: FormFly, act: ActivityMap, again?: string): BeforeCase | null {
  const view = live.jumpseat(s);
  // Also where the lists can't be read: the jumpseat runs all the same, and the page says so.
  if (!view || !f.airline) return null;
  // The airline's name is put in last, so that nothing in it is taken for a place of a name.
  const NAME = '\u0001', said: JumpseatSays | undefined = jumpseatSays(view, hereOf(s, f), NAME, live.now(s), again), step = jumpseatStep(s, f, act);
  if (!said || !step) return null;
  const text = `${words(said.words)}${said.as ?? ''}`.replaceAll(NAME, () => airlineOf(f)).trim();
  const starts = (does: JumpseatPress) => does === 'jumpseat' || does === 'another', unsure = !f.listed || !!f.lacks || !!f.airlineOut || !!f.openBooking || (f.at === 'ready' && !f.lists.view?.from), over = jumpseatOver(view);
  const press: Record<JumpseatPress, Omit<FormLink, 'text'>> = {
    jumpseat: { press: 'fly.jumpseat', args: { icao: view.icao } }, another: { press: 'fly.jumpseat.other' }, read: { press: 'fly.lists.read' }, look: { press: 'fly.airline.open' }, show: { press: 'fly.lists.show' },
    notThrough: { press: 'fly.jumpseat', args: { icao: view.icao, notThrough: true } },
  };
  // With a booking open, signed out, or without the airport of a list that was read, nothing here starts a jumpseat.
  // Its words name the press that reads again, so it stays in sight while the airline can't be read.
  const may = readable(s, f), all = said.presses.filter((p) => !(unsure && starts(p.does)) && !(f.openBooking && p.does === 'look')).map((p): FormLink => ({ ...press[p.does], text: words(p.words), ...(p.does === 'read' && !may && { disabled: true as const }) }));
  if (may && unsure && f.listed && !f.airlineOut && !over && !all.some((p) => p.press === 'fly.lists.read')) all.push({ press: 'fly.lists.read', text: say('Check {airline} again') });
  const turn = step.look === 'turn', holds = step.work || turn, [first, ...rest] = all, filled = first && !(step.work && first.press === 'fly.lists.show') ? first : null;
  return {
    id: 'jumpseat', holds, ...(!f.listed && { bare: true as const }), ...(over && { line: true as const }), press: filled && { ...filled, icon: icons[filled.press] }, links: filled ? rest : all,
    sentence: step.work ? { tone: 'working', icon: null, text: text.replace(/\.$/, '') } : { tone: turn ? 'turn' : step.look === 'failed' ? 'failed' : step.look === 'done' ? 'plain' : 'caution', icon: turn ? 'hand' : step.look === 'failed' ? 'failed' : step.look === 'done' ? null : 'needs-you', text, ...(turn && { tag: 'Your turn' }) },
  };
}

/** The airline has the pilot elsewhere than the aircraft, or the pilot chooses an airport for a jumpseat. */
function ofElsewhere(s: Snapshot, f: FormFly, pick: JumpseatPick): BeforeCase | null {
  if (!f.airline) return null;
  const row = jumpseatRow(s, f, pick.opened), { here, offer, field } = row, by = hereWords(s, f), other: FormLink = { press: 'fly.jumpseat.other', text: field ? 'Not now' : 'Another airport' };
  if (field) {
    const to = pick.to || offer?.icao || null, there = to === here;
    return {
      id: 'jump', wire: 'pre.case.jump', holds: true, bare: true, press: { press: 'fly.jumpseat', text: to ? `Jumpseat to ${to}` : 'Jumpseat', icon: 'swap', ...(to && !there ? { args: { icao: to } } : { disabled: true }) }, links: [other],
      sentence: there ? caution(say('{airline} has you there already.')) : { tone: 'plain', icon: null, text: to ? `${airlineOf(f)} has you at ${here}.` : 'Jumpseat to which airport?', ...(!to && row.cantTell && { second: row.cantTell }) },
    };
  }
  // Only a whole list says that no flight is there. An empty one says it by itself, under the boxes.
  const view = f.lists.view, at = f.simElsewhere(here), none = f.at === 'ready' && !!view && !view.cut && view.flights.length > 0 && !view.flights.some((r) => (r.from ?? view.from) === at);
  if (!by || f.openBooking || !jumpseatOver(live.jumpseat(s))) return null;
  return {
    id: 'jump', wire: 'pre.case.jump', holds: false, sentence: { tone: 'caution', icon: 'pin', text: by, ...(none && { second: say(`No flight from ${at} in {airline}.`) }) }, press: offer && { press: 'fly.jumpseat', text: 'Jumpseat', icon: 'swap', args: { icao: offer.icao } }, links: offer ? [other] : [],
  };
}
/** That the two are not at the same airport. An airport near the aircraft is not another one. */
function hereWords(s: Snapshot, f: FormFly): string | null {
  const here = hereOf(s, f), at = f.simElsewhere(here);
  return here && at && !simNear(s).includes(here) ? `${airlineOf(f)} has you at ${here}, your aircraft is at ${at}.` : null;
}

/** What the setup lacks for the way that is chosen. */
function ofAccount(f: FormFly): BeforeCase | null {
  if (!f.lacks) return null;
  const text = { airline: '{airline} is not set up yet.', planner: '{planner} is not set up yet.', network: '{network} is not set up yet.' }[f.lacks];
  return {
    id: 'account', holds: true, sentence: caution(say(text)), press: { press: 'plg.toPlugins', text: 'Add it in Settings', icon: 'settings', args: { plugin: withRole(f.lacks) } },
    // The way round is another choice in Fly with, or Offline.
    links: [], ...(f.lacks !== 'network' && { bare: true as const }),
  };
}

/** wayPoint can't choose for the pilot, or is not to: they book in the airline's window, and wayPoint goes on from their booking. */
function ofByHand(s: Snapshot, f: FormFly, others: BeforeCase[]): BeforeCase | null {
  if (!f.airline || f.listed) return null;
  const why = !f.cantList ? null : f.at === 'limited' ? f.waits.flights ?? 'Not read yet.' : f.off ?? say(SITE_UNREAD[f.at] ?? SITE_UNREAD.unreadable!);
  // It is so only where the airline's page opens in wayPoint's own window and its plugin reads it.
  const seen = !['noWindow', 'notInUse', 'limited'].includes(f.at), plans = !live.needs(s)?.[f.scenario]?.includes(withRole('planner')), opens = !offers(others, 'fly.airline.open');
  const how = [say(why ? 'Press Dispatch, then choose and book your flight in {airline}.' : 'Press Dispatch, then book it there.'), seen && (plans ? 'wayPoint sees the booking, reads its plan and goes on.' : 'wayPoint sees the booking and goes on.')].filter(Boolean).join(' '), again = f.cantList && f.at !== 'noWindow' && f.at !== 'notInUse' && !f.waits.flights && !offers(others, 'fly.lists.read');
  return {
    id: 'byHand', holds: false, bare: true, route: f.way ?? { from: hereOf(s, f), to: null }, press: null, sentence: why ? caution(why, how) : { tone: 'plain', icon: null, text: say('You choose the flight in {airline}.'), second: how },
    links: [...(again ? [{ press: 'fly.lists.read', text: CHECK_AGAIN }] : []), ...(opens ? [{ press: 'fly.airline.open', text: say('Open {airline}') }] : [])],
  };
}

/** What is left of the last flight. While its report was not seen as sent, looking in its tracker is the button and Dispatch the quiet one beside it. It stands whatever is chosen for the next one. */
export function ofLast(s: Snapshot): BeforeCase[] {
  const out: BeforeCase[] = [], unsent = live.unsentReport(s), flight = live.unsentReportFlight(s), still = live.stillConnected(s), tracker = live.unsentReportTracker(s);
  // The tracker of that flight, which may be another one than today's.
  const its = (text: string) => (tracker && knownTool(tracker) && roleOf(tracker) === 'tracker' ? text.replace('{tracker}', () => calledOf(tracker)) : say(text));
  if (unsent != null) {
    // Of several the newest is asked for, with its day: they may have one callsign.
    const count = live.unsentReportCount(s), at = live.unsentReportAt(s), which = [unsent, at && shortDate(at)].filter(Boolean).join(', ');
    const said = count ? (which ? `Report 1 of ${count} was not seen as sent: ${which}.` : `Report 1 of ${count} was not seen as sent.`) : unsent ? `The report for ${unsent} was not seen as sent.` : 'The last report was not seen as sent.';
    const stands = live.unsentReportStands(s), look = stands === 'notSent' ? 'It is not sent yet. Send it in {tracker}.' : stands ? 'wayPoint pressed Submit. Look in {tracker} whether it was sent.' : 'Look in {tracker} before you fly.';
    out.push({
      id: 'unsent', wire: 'pre.case.unsent', holds: false, sentence: caution(said, its(live.unsentReportElsewhere(s) ? 'That flight did not end at its planned airport, so wayPoint sends no report. Finish it in {tracker} yourself.' : look)),
      // Without a tracker that can be opened Dispatch is the button. The two answers put the reminder away, so they are the quietest.
      press: flight && tracker ? { press: 'fly.openTracker', text: its('Open {tracker}'), args: { flight } } : null, links: flight ? [{ press: 'fly.reportSent', text: "It's sent", args: { flight } }, ...(stands === 'goes' ? [] : [{ press: 'fly.withoutReport' as const, text: 'Finish without it', args: { flight } }])] : [],
    });
  }
  // The flight was ended with the client still connected: wayPoint disconnects it at its time, or has done it.
  const off = parkedOff(s, false), link = ({ press, label, icon, args }: StageButton): FormLink => ({ press, text: label, icon: icon ?? undefined, args: args as FormLink['args'] });
  // It has a time, so it comes before what can wait.
  if (off) out.unshift({ id: 'stillConnected', wire: 'pre.case.stillConnected', holds: false, sentence: off.sentence, ...(off.ways ? { press: link(off.ways.stay), links: [link(off.ways.now)] } : { press: null, links: [], line: true as const }) });
  else if (still) out.push({ id: 'stillConnected', wire: 'pre.case.stillConnected', holds: false, sentence: caution(`${still} is still connected.`, say('Disconnect it in {client}.')), press: null, links: [] });
  return out;
}

/** Every case that stands now, the first in front. `act`: the row of the jumpseat in the map of the activities. Those that hold Dispatch back come before those that do not. */
export function casesOf(s: Snapshot, f: FormFly, pick: JumpseatPick, act: ActivityMap): BeforeCase[] {
  if (!knowsWay(f.scenario)) {
    // The box under the sentence is lit and holds the ways it knows: a button that opens it too would be the same press twice.
    return [{ id: 'unknownWay', holds: true, bare: true, route: { from: null, to: null }, sentence: caution("wayPoint doesn't know this way of flying yet.", 'Choose one it knows.'), press: null, links: [] }, ...ofLast(s)];
  }
  const out: BeforeCase[] = [], add = (c: BeforeCase | null | false) => { if (c) out.push(c); }, account = ofAccount(f), jumpseat = ofJumpseat(s, f, act), found = account ? null : foundCase(s, f);
  add(account);
  if (jumpseat?.holds) add(jumpseat);
  // While a jumpseat has the airline's window the core takes none of its presses.
  add(found && jumpseat?.holds ? { ...found, press: null, links: [] } : found);
  if (!account && f.airline && !found) {
    const asks = asksOf(f), signedOut = signedOutOf(f);
    // A jumpseat that waits for the same answer has said so already, with its press.
    const said = jumpseat?.holds ? live.jumpseat(s)?.at : null;
    if (f.listed && signedOut) add(said !== 'signedOut' && { id: 'signedOut', wire: 'pre.case.signedOut', holds: true, sentence: caution(say("You're signed out of {airline}.")), press: { press: 'fly.signIn', text: 'Sign in', icon: 'external', args: { airline: true } }, links: [] });
    else if (f.listed && asks) add(!(said && said in ASKS) && { id: 'asks', wire: 'pre.case.blocked', holds: true, sentence: { ...caution(say(asks), 'Answer it there. wayPoint goes on by itself.'), tone: 'turn', icon: 'hand', tag: 'Your turn' }, press: { press: 'fly.lists.show', text: 'Open the window', icon: 'external' }, links: [] });
    // Once they are read the pilot presses Dispatch: nothing starts by itself.
    else if (f.listed && noticesOf(f)) add(said !== 'noticesFirst' && { id: 'notices', wire: 'pre.case.blocked', holds: true, ...noticesSay(f.lists.view?.notices, `${readThere(f.lists.view?.notices)}, then press Dispatch.`), links: [] });
  }
  const plan = f.otherFlight && f.madePlan;
  if (plan && !account) {
    const was = f.otherFlight!.before;
    add({
      id: 'otherPlan', wire: 'pre.case.otherplan', holds: true, bare: true, sentence: caution(say(`{planner}'s latest plan is ${plan.from} to ${plan.to}.`)), ...(was && { route: was }), press: { press: 'fly.plan.use', text: 'Generate a new plan', icon: 'route-plane', args: { use: false } },
      links: [{ press: 'fly.plan.use', text: 'Fly that plan', args: { use: true } }],
    });
  }
  ofLast(s).forEach(add);
  // What became of a jumpseat is said also to who is signed out by now.
  const elsewhere = !account && !f.airlineOut && !found?.holds ? ofElsewhere(s, f, pick) : null, row = jumpseatRow(s, f, pick.opened);
  const again = elsewhere ? elsewhere.press?.text : !out.some((c) => c.holds) && row.opener && !row.offer && !row.field ? row.opener : undefined;
  if (!jumpseat?.holds) add(jumpseat && ofJumpseat(s, f, act, again));
  add(elsewhere);
  // It says to press Dispatch, which is not there while a case holds.
  if (!out.some((c) => c.holds)) add(ofByHand(s, f, out));
  return [...out.filter((c) => c.holds), ...out.filter((c) => !c.holds)];
}
