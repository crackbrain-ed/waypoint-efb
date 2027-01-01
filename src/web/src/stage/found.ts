// What the pilot has already, before a flight of the airline: the look while it runs, and the one question after it. What was found and what
// can be pressed is the core's; here are its words.
import { noticesFirst, OPEN_NOTICES, readThere, SITE_UNREAD } from '../phrases.ts';
import type { Found, FoundCase, FoundPlaceView, FoundPress, FoundRow, ListsAt, Snapshot } from '../state.ts';
import { roleOf, toolsOf } from '../tools.ts';
import { formatTime, shortDate } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { BeforeCase } from './beforeCases.ts';
import type { FormFly, FormLink } from './form.ts';
import type { StageSentence } from './sentence.ts';

export interface FoundLine { icon: string; name: string; text: string; quiet?: boolean; at?: string }
/** `looks`: the look still runs. `booked`, `planned`: how far the line is with the booking. */
export interface FoundShown { rows: FoundLine[]; looks: boolean; booked: boolean; planned: boolean }

const presses: Record<FoundPress, FormLink> = {
  flyBooking: { press: 'found.fly', text: 'Fly this booking', icon: 'play' }, itsPlan: { press: 'found.fly', text: 'Use this plan', icon: 'check' }, notItsPlan: { press: 'found.notItsPlan', text: 'Not this plan', icon: 'x' },
  anotherFlight: { press: 'found.other', text: 'Another flight', icon: 'search' }, openBookings: { press: 'fly.airline.open', text: 'Open bookings', icon: 'external' }, lookAgain: { press: 'found.look', text: 'Look again', icon: 'refresh' },
  goOn: { press: 'found.goOn', text: 'Go on', icon: 'arrow-right' }, signIn: { press: 'found.signIn', text: 'Sign in', icon: 'external' }, withoutAirline: { press: 'found.leave', text: 'Fly without the airline', icon: 'skipped' },
  answerEnd: { press: 'found.answer', text: 'Answer it', icon: 'arrow-right' }, endAsItIs: { press: 'dis.skip', text: 'End without a report', icon: 'skipped' },
};
/** The press of the core's word for it, with what it is about: the booking and the plan that are shown, or the last flight. */
function pressOf(id: FoundPress, row?: FoundRow): FormLink {
  const plan = id === 'itsPlan' || id === 'notItsPlan' ? row?.plan?.id : undefined, flight = id === 'endAsItIs' ? row?.flight : undefined;
  const route = (id === 'flyBooking' || id === 'itsPlan') && row?.from && row.to ? { from: row.from, to: row.to } : null;
  return { ...presses[id], ...(id === 'flyBooking' && row?.case === 'tracked' && { text: 'Fly this one' }), ...((plan || flight || route) && { args: { ...route, ...(plan && { plan }), ...(flight && { flight }) } }) };
}

const DOUBT = 'Not known';
const asks: Partial<Record<ListsAt, string>> = { signedOut: "You're signed out of {airline}.", chooseAirline: '{airline} asks which airline.', robotCheck: '{airline} asks whether you are a person.' };
/** Why the bookings were not read. */
export const whyUnread = (why?: ListsAt, count?: number): string | null => { const said = why === 'noticesFirst' ? noticesFirst(count) : asks[why!] ?? SITE_UNREAD[why!]; return said ? say(said) : null; };
const unread = (why?: ListsAt, count?: number): string => (whyUnread(why, count) ?? DOUBT).replace(/\.$/, '');
const readAt = (at?: string) => (at ? `read ${formatTime(at)}` : undefined);
const joined = (...parts: (string | false | undefined)[]) => parts.filter(Boolean).join(' ') || undefined;
/** A plan of another day has its day. */
const madeAt = (at: string, now: string) => (at.slice(0, 10) === now.slice(0, 10) ? formatTime(at) : `${shortDate(at)}, ${formatTime(at)}`);

/** One place while the look runs. */
function placeLine({ place, at, why, readAt: when }: FoundPlaceView, noBooking: boolean, count?: number): FoundLine {
  const name = say(`{${place}}`), icon = at === 'read' ? 'check' : at === 'notRead' ? 'minus' : 'hourglass';
  if (at === 'waiting') return { icon, name, text: 'Not read yet', quiet: true };
  if (at === 'notRead') return { icon, name, text: place === 'airline' ? unread(why, count) : DOUBT, quiet: true };
  if (at === 'reading') return { icon, name, text: why ? unread(why, count) : { airline: 'Reading your bookings', tracker: 'Reading your flight', planner: 'Reading your plan' }[place] };
  return place === 'airline' ? { icon, name, text: noBooking ? 'No booking open' : 'You have a booking', at: readAt(when) } : { icon, name, text: `Read ${formatTime(when!)}` };
}

const BOOKED: readonly FoundCase[] = ['staysBooked', 'routeUnread', 'flown', 'planProven', 'planAsked', 'planMissing', 'planUnread'];
/** The booking and its plan, when each was read or made. */
function lines({ rows, places }: Found, now: string): FoundLine[] {
  const its = rows.find((r) => BOOKED.includes(r.case)), none = rows.find((r) => r.case === 'unread');
  const why = places.find((p) => p.place === 'airline')?.why;
  // The sentence above says how many there are.
  if (!its) return none ? [{ icon: 'minus', name: 'Booking', text: why === 'noticesFirst' ? 'Not known until the NOTAMs are read' : unread(why), quiet: true, at: readAt(none.readAt) }] : [];
  const { plan } = its, from = (role: string, when?: string) => [say(role), when].filter(Boolean).join(', '), read = places.find((p) => p.place === 'planner')?.readAt;
  const booking: FoundLine = { icon: 'ticket', name: 'Booking', text: its.from && its.to ? `${its.from} to ${its.to}` : DOUBT, ...(!its.from && { quiet: true }), at: from('{airline}', readAt(its.readAt)) };
  const one: Partial<Record<FoundCase, FoundLine>> = {
    ...(plan && { planProven: { icon: 'route-plane', name: 'Plan', text: `${plan.from} to ${plan.to}`, at: from('{planner}', `made ${madeAt(plan.madeAt, now)}`) } }), ...(plan && { planAsked: { icon: 'unknown', name: 'Plan', text: `${plan.from} to ${plan.to}`, at: from('{planner}', `made ${madeAt(plan.madeAt, now)}`) } }),
    planMissing: { icon: 'minus', name: 'Plan', text: 'None for this booking', quiet: true, at: from('{planner}', readAt(read)) }, planUnread: { icon: 'minus', name: 'Plan', text: DOUBT, quiet: true, at: say('{planner}') },
  };
  return [booking, ...(one[its.case] ? [one[its.case]!] : [])];
}

/** The words of the question. */
function says({ case: id, from, to, plan, flownAt }: FoundRow, f: FormFly, now: string): [string, string?] {
  const have = `You have a booking, ${from} to ${to}.`, tracks = toolsOf(f.scenario).some((x) => roleOf(x) === 'tracker'), latest = plan && `{planner}'s latest plan is ${plan.from} to ${plan.to}`;
  switch (id) {
    case 'endNotOver': return [to ? `The report for ${to} waits for your answer.` : 'The last report was not seen as sent.'];
    case 'endInTracker': return ['End the flight in {tracker} first.', 'wayPoint presses nothing there.'];
    case 'tracked': return [from && to ? `{tracker} is tracking ${from} to ${to}.` : '{tracker} is tracking a flight.', plan && `${latest}, made ${madeAt(plan.madeAt, now)}. Is it this booking's?`];
    case 'staysBooked': return [`${from} to ${to} stays booked.`, joined(tracks && '{tracker} takes your oldest booking first, so it will show that flight.', 'To fly something else, change the booking in {airline} yourself.')];
    case 'routeUnread': return ['You have a booking in {airline}.', "wayPoint doesn't know which."];
    case 'flown': return [flownAt ? `This booking was flown on ${shortDate(flownAt)} and its report was sent.` : have, '{airline} still shows it.'];
    case 'planProven': return [have, plan && `Its plan is ready, made ${madeAt(plan.madeAt, now)}.`];
    case 'planAsked': return [have, plan && `${latest}, made ${madeAt(plan.madeAt, now)}. Is it this booking's?`];
    case 'planMissing': return [have, joined('Its plan is not in {planner}.', plan && `${latest}.`)];
    case 'planUnread': return [have];
    case 'signedOut': return ["You're signed out of {airline}, so your bookings were not read."];
    case 'unread': return ["wayPoint doesn't know if you have a booking."];
  }
}
const icons: Partial<Record<FoundCase, string>> = { endNotOver: 'info', tracked: 'flight', endInTracker: 'flight', signedOut: 'needs-you', unread: 'unknown' };

/** The notices the airline wants read first, and the press that shows them. */
export const noticesSay = (count: number | undefined, second: string): Pick<BeforeCase, 'press' | 'sentence'> => ({
  press: { press: 'fly.notices', text: OPEN_NOTICES, icon: 'external' }, sentence: { tone: 'turn', icon: 'hand', tag: 'Your turn', text: say(noticesFirst(count)), second },
});

/** Null: nothing is asked, and the form stands as it is. */
export function foundCase(s: Snapshot, f: FormFly): BeforeCase | null {
  const found = live.found(s), now = live.now(s);
  // A look that was begun on another page of wayPoint is asked here too, whatever way to fly is chosen here.
  if (!found || (!f.airline && !found.places.length)) return null;
  const all = { id: 'found' as const, wire: 'pre.case.found', bare: true as const };
  if (found.since) {
    const why = found.until ? undefined : found.places.find((p) => p.place === 'airline')?.why, ask = why && asks[why];
    const shown: FoundShown = { rows: found.places.map((p) => placeLine(p, !!found.noBooking, f.lists.view?.notices)), looks: true, booked: false, planned: false }, sentence: StageSentence = ask
      ? { tone: 'turn', icon: 'hand', tag: 'Your turn', text: say(ask), second: 'Answer it there. wayPoint goes on by itself.' } : { tone: 'working', icon: 'hourglass', text: 'wayPoint looks at what you have.', second: '90 seconds at most. Nothing is booked meanwhile.' };
    return { ...all, holds: true, title: 'Looking', route: { from: f.leaves, to: null }, sentence, press: ask ? { ...pressOf('signIn'), ...(why !== 'signedOut' && { text: 'Open the window' }) } : null, links: ask ? [...(found.goesOn ? [pressOf('goOn')] : []), pressOf('withoutAirline')] : [], found: shown };
  }
  const [row] = found.rows, places = (why: ListsAt) => found.places.some((p) => p.place === 'airline' && p.why === why);
  if (!row) return null;
  const ids = [row.main, ...row.links], its = found.rows.find((r) => BOOKED.includes(r.case) && r.from && r.to);
  // Without a Dispatch that waits there is nothing to go on with, and the form is the way on: a Dispatch looks first.
  const free = row.case === 'unread' && !ids.includes('goOn'), notices = row.case === 'unread' && places('noticesFirst');
  // The form says them by itself where it lists the flights.
  if (free && (!f.airline || (notices && f.listed))) return null;
  const [text, second] = says(row, f, now).map((x) => x && say(x)), again = ids.includes('lookAgain') && row.again && row.again > now && `wayPoint can look again at ${formatTime(row.again)}.`;
  // Why it was not read comes with its time.
  const limit = places('limited') && f.lists.view?.limit, more = joined(second, again && (limit || again));
  const count = f.lists.view?.notices;
  return {
    id: 'found', wire: all.wire, holds: !free, ...(!free && { bare: true as const, route: its ? { from: its.from!, to: its.to! } : { from: f.leaves, to: null } }), press: row.main && pressOf(row.main, row), links: row.links.map((id) => pressOf(id, row)),
    sentence: { tone: 'plain', icon: icons[row.case] ?? 'ticket', text: text!, ...(more && { second: more }) }, found: { rows: lines(found, now), looks: false, booked: !free && found.rows.some((r) => BOOKED.includes(r.case)), planned: row.case === 'planProven' },
    ...(notices && { ...noticesSay(count, joined(`${readThere(count)}.`, again)!), links: ids.flatMap((id) => (id ? [pressOf(id, row)] : [])) }),
  };
}
