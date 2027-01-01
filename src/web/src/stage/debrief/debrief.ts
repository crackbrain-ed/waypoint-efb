// The debrief of one flight: its landing, one finding, the whole line, and what is left to do. A flight from the Logbook has the same page
// without anything that could send its report or end a connection.
import { callsignOf } from '../../flightPage.ts';
import { answers, homeNotes } from '../../insightsHome.ts';
import type { Debrief, Snapshot } from '../../state.ts';
import { storedFlight } from '../../storedFlight.ts';
import { isOnline } from '../../viewModel.ts';
import { formatNumber, formatTime } from '../../wire/format.ts';
import { CHECK_AGAIN } from '../../phrases.ts';
import { say } from '../../wire/names.ts';
import { live } from '../../wire/select.ts';
import type { ActivityId } from '../../wire/rows.ts';
import type { Step } from '../activity.ts';
import { ofLast } from '../beforeCases.ts';
import type { StageButton, StageButtons } from '../buttons.ts';
import { endedSay } from '../ended.ts';
import { endNote, timesFlown, type EndNote } from '../ending.ts';
import { headOf } from '../head.ts';
import { touchOf } from '../insights/touch.ts';
import { drawnAt, neverFlew } from '../fork.ts';
import { gateAt, type LineModel, type LineStretch } from '../linePlace.ts';
import { measured, planRow, planWeight, row, type StageList, type StageRow } from '../more.ts';
import { netOf, type StageNet } from '../net.ts';
import { pictureOf, type StagePicture } from '../picture.ts';
import { planSource } from '../planPart.ts';
import { mostUrgent, notAnswering, type StageSentence } from '../sentence.ts';
import { stopsOf } from '../stops.ts';
import { trouble } from '../trouble.ts';
import { touchdown } from '../taxi.ts';
import type { StageValue } from '../values.ts';
import { waysOf, type StageWays } from '../ways.ts';
import { parkedOff, untimed } from '../parkedOff.ts';
import { pathOf } from './path.ts';
import { slewLine } from './sim.ts';
import { ASK } from '../../oldNames.ts';
import { reportSaid, reportSeen, type EndAbove } from './endSaid.ts';
import { disconnectOf, MAY_BE_SENT, reportOf, reportWord, type Left, type Maps } from './report.ts';

export interface Asked {
  lost: boolean;
  /** Done was pressed while the report was not seen as sent. */
  asked: boolean;
  /** "Send it" was pressed and taken. */
  sent: boolean;
  /** Why the recording could not be read. */
  unread: string | null;
  maps: Maps;
}
export interface DebriefQuestion { key: 'trouble' | 'slew' | 'report' | 'disconnect' | 'parked' | 'question' | 'rest' | 'unread' | 'said'; sentence: StageSentence; presses: (StageButton & { kind: 'filled' | 'quiet' | 'link' })[] }
export interface DebriefTop {
  /** The flight as a snapshot has it: the open one, or the stored one put into its shape. */
  told: Snapshot;
  /** What "How it ended" need not say again. */
  above: EndAbove;
  sentence: StageSentence | null;
  values: StageValue[];
  buttons: StageButtons;
  /** The question at the end, or the wait for the report after it: the sentence and the buttons are its own. */
  ending: EndNote | null;
  /** The report's question is on the page: "Finish without it" stands there. */
  asking: boolean;
  /** The report is not seen as sent: Done asks first. */
  unsent: boolean;
  /** The pilot has chosen the figures without the notes. */
  figures: boolean;
  line: LineModel;
  picture: StagePicture;
  list: StageList;
  planSource: string | null;
  stops: Record<string, StageList>;
  net: StageNet;
  ways: StageWays;
  /** What is at work or waits, with its small steps under the landing. */
  act: ActivityId | null;
  steps: { steps: Step[]; work: boolean } | null;
  moves: { kind: 'run' | 'ask'; from: number; to: number; work: boolean; doneAt: null } | null;
  /** Where more than one stands at once: each with its own presses beside it. The more urgent first. */
  questions: DebriefQuestion[] | null;
  /** The same rows also where only one stands, and the buttons beside them: for the moment after a countdown. */
  rows: { questions: DebriefQuestion[]; buttons: StageButtons };
  /** What the pilot can still say of the asks that are open. */
  open: NonNullable<Left['ask']>[];
}

const startedAgain = (at: string): StageSentence => ({ tone: 'plain', icon: 'info', text: `wayPoint started again at ${formatTime(at)}.`, second: 'Nothing is sent or pressed twice.' });
const SAVED = 'The flight is saved.', NO_LANDING = 'The landing was not recorded.', NOT_FLOWN = "This flight didn't take off.", NONE = 'Nothing was recorded for it.';
/** The landing: G with its word and the rate, else the rate and where it stands in the pilot's band. Null: none was recorded, so there is no large figure. */
function landing(s: Snapshot, d: Debrief | null): StageValue | null {
  const v = touchdown(s, 'deb.land'), rate = live.touchdownRate(s) ?? null;
  if (!v || v.state === 'sign') return null;
  const touch = live.touchdownG(s) == null && rate !== null && d?.band ? touchOf({ g: null, word: null, rate }, d.band) : null;
  return touch ? { ...v, tag: { wire: 'deb.land', text: touch.word, muted: !touch.held } } : v;
}

function stable(d: Debrief | null): StageValue | null {
  const at = d && answers(d)[1];
  if (!at?.value) return null;
  return { wire: 'deb.stable', label: /^\d/.test(at.value) ? 'Stable at' : 'Stable', figure: at.value, state: 'ok', more: { title: 'Stable', rows: [...(at.flag ? [row('deb.stable', 'Gates', at.flag)] : []), measured('Speed, sink rate, flaps, gear and path at 1,000 and at 500 ft. The approach below has each of them.')] } };
}

/** The page's one finding, from the notes of the core: what went well, then the one thing to try. */
function finding(d: Debrief | null, recorded: boolean, flew: boolean): StageSentence | null {
  if (!d) return null;
  const notes = homeNotes(d), text = notes.map((n) => n.text).join(' ');
  if (!flew) return { tone: 'plain', icon: 'takeoff', text: NOT_FLOWN, ...(text && { second: text }) };
  if (d.ended) return { tone: 'plain', icon: 'landing', text: `${endedSay(d.ended)}.`, ...(text && { second: text }) };
  if (!recorded) return { tone: 'plain', icon: 'landing', text: NO_LANDING, ...(text && { second: text }) };
  return text ? { tone: 'plain', icon: notes[0].kind === 'good' ? 'award' : 'target', text } : null;
}

/** The connection of a flight that is over. That it was there is said where it was seen, and the core's own state where it still is. */
function netAfter(s: Snapshot, own: boolean, lost: boolean): StageNet {
  const now = netOf(s, { lost });
  if (!own) return isOnline(live.start(s)?.scenario) ? { state: 'unknown', text: say('{network}?'), stale: false } : { state: 'offline', text: 'Offline', stale: false };
  const asks = live.asks(s) ?? [], end = asks.find((a) => a.id === 'disconnect'), was = end ? end.state !== 'current' && end.state !== 'waiting' : asks.some((a) => a.id === 'connect' && a.state === 'seen');
  // The core saw the pilot leave: that the network gives no fresh answer after it takes nothing from that.
  const left = end?.state === 'seen' && now.state === 'unknown';
  if ((!left && !['notYet', 'lost', 'offline'].includes(now.state)) || (now.state === 'offline' && !was)) return now;
  return { state: 'notYet', text: was ? say('Was on {network}') : 'Not online', ...(was && { short: 'Not online' }), stale: lost };
}

export function debriefTop(s: Snapshot, d: Debrief | null, own: boolean, { lost, asked, sent, unread, maps }: Asked, offline: readonly LineStretch[] = []): DebriefTop | null {
  if (!own && !d) return null;
  const told = own ? s : storedFlight(s, d!), page = { lost }, flight = live.flightId(told)!, f = live.figures(told), off = own ? parkedOff(s, lost) : null, warns = off?.ways ? off : null;
  const path = pathOf(told, d, lost, offline), line = warns ? { ...path, nodes: untimed(path.nodes, warns.sentence) } : path;
  const flew = !neverFlew(told), lead = landing(told, d), recorded = lead !== null || (!d && !f?.landedAt), callsign = callsignOf(told);
  // Until it is answered the report and the connection have no words of their own.
  const end = own ? endNote(s, lost) : null, report = own && !end ? reportOf(s, lost, maps) : null, asksOff = own && !end ? disconnectOf(s, lost, maps) : null;
  // The warning says all that the ask of the disconnect would, until the client goes.
  const leave = warns && !asksOff?.stop ? null : asksOff, left = [report, leave].filter((x) => x !== null);
  const first = left.find((x) => x.stop) ?? left.find((x) => x.state !== 'done') ?? null;

  const may = own ? live.report(s) : null, sending = !!may?.canSend && sent, asking = !!may && !end && !sending && (asked || may.afterRestart), counts = first?.stop ?? null;
  const press = (id: string, label: string, icon: string | null, args: object = {}): StageButton => ({ press: id, label, icon, args: { flight, ...args }, disabled: lost });
  const openTracker = report?.opens ?? press('fly.openTracker', say('Open {tracker}'), 'external'), finish = press('deb.done', 'Finish without it', null, { without: true });
  // Where wayPoint sends nothing the pilot may have, and says so.
  const itsSent = may && (may.mayBeSent || !may.canSend) ? press('dis.done', "It's sent", 'check', { ask: ASK.complete }) : null;
  const online = own && live.disconnectsOnNext(s) && callsign ? callsign : null, on = press('deb.flyOn', 'Fly on from here', 'route-plane', { disconnect: online !== null }), done = press('deb.done', 'Done', 'check');
  // Where the report waits for the pilot, or nobody can tell how it stands, the tracker is what they need next.
  const trackers = !asking && !counts && (report?.state === 'turn' || report?.state === 'stopped' || report?.state === 'failed');
  // While something is left for the pilot, Done is not the button that stands out.
  const waits = left.find((x) => !x.stop && x.state !== 'done' && x.sentence && !(asking && x === report)), yours = !!waits && waits.state !== 'work';
  const read: StageSentence | null = unread && !d ? { tone: 'failed', icon: 'failed', text: "The debrief was not read.", second: unread } : null, again = press('deb.again', CHECK_AGAIN, 'refresh');
  const notOff = (b: StageButton | null) => (warns && b?.press === 'end.disconnect' ? null : b);
  // Alone, the warning has the place of the question at the end: its time is short, and nothing else may be pressed in its stead.
  const ending: EndNote | null = end ? { ...end, quiet: notOff(end.quiet), ways: [...end.ways.filter(notOff), ...(end.folded ? [on] : [])] }
    : warns && { sentence: warns.sentence, filled: warns.ways!.stay, quiet: null, answers: [], ways: [warns.ways!.now], folded: false };
  const buttons: StageButtons = ending ? { filled: ending.filled, quiet: ending.quiet, link: null } : !own ? { filled: null, quiet: null, link: null }
    : asking ? { filled: may.canSend ? press('deb.reportSend', 'Send it', null) : openTracker, quiet: counts ? finish : itsSent, link: counts ?? finish }
      : trackers ? { filled: openTracker, quiet: on, link: done } : yours && !counts ? { filled: null, quiet: on, link: done } : { filled: done, quiet: on, link: counts ?? (read && again) };

  const question: StageSentence | null = asking ? { tone: 'turn', icon: null, text: may.mayBeSent ? say(MAY_BE_SENT) : callsign ? say('The {tracker} report for {callsign} is not sent yet.').replace('{callsign}', callsign) : say('The {tracker} report is not sent yet.'), ...(may.held && { second: may.held }) } : null;
  const sends: StageSentence | null = sending && !end && !first?.stop ? { tone: 'working', icon: null, text: say('Sending the report in {tracker}. Press Done once it is sent.') } : null;
  const restarted = own ? live.startedAgainAt(s) : null, found = restarted ? startedAgain(restarted) : finding(d, recorded, flew), gone = off && !off.ways ? off.sentence : null;
  // What was found stays under it.
  const rest = gone ? { ...gone, ...(found && { second: [found.text, found.second].filter(Boolean).join(' ') }) } : found ?? (own ? { tone: 'plain' as const, icon: null, text: SAVED } : null);
  // A question, and a countdown, come before what else there is to say.
  const now = counts ? { ...first!.sentence!, ...(question && { second: question.text }) } : question ?? sends ?? mostUrgent(read, first?.sentence ?? null, rest);
  const second = online && !asking && (!ending || ending.folded) ? say('Fly on from here also disconnects {callsign} from {network}.').replace('{callsign}', online) : null;
  const under = (said: StageSentence): StageSentence => {
    const more = [said === rest ? null : gone?.text, second].filter(Boolean);
    return more.length ? { ...said, second: [said.second, ...more].filter(Boolean).join(' ') } : said;
  };
  // What is wrong with wayPoint itself comes first, then what counts down, the question, and what waits for the pilot. None hides the press of another.
  const wrong = own ? trouble(s) : null;
  // Before the report goes out by itself the pilot can still stop it.
  const slew = report?.stop && f ? slewLine(f) : null;
  const several: DebriefQuestion[] = lost ? [] : [
    ...(wrong ? [{ key: 'trouble' as const, sentence: wrong, presses: [] }] : []),
    ...(slew ? [{ key: 'slew' as const, sentence: { tone: 'caution' as const, icon: 'needs-you', text: slew }, presses: [] }] : []),
    ...left.flatMap((x): DebriefQuestion[] => (x.stop && x.sentence ? [{ key: x === report ? 'report' : 'disconnect', sentence: x.sentence, presses: [{ ...x.stop, kind: 'quiet' }] }] : [])),
    ...(end && warns ? [{ key: 'parked' as const, sentence: warns.sentence, presses: [{ ...warns.ways!.stay, kind: end.filled ? 'quiet' as const : 'filled' as const }, { ...warns.ways!.now, kind: 'link' as const }] }] : []),
    ...(question && may ? [{ key: 'question' as const, sentence: question, presses: [{ ...(may.canSend ? press('deb.reportSend', 'Send it', null) : openTracker), kind: 'filled' as const }, ...(itsSent ? [{ ...itsSent, kind: 'quiet' as const }] : []), { ...finish, kind: 'link' as const }] }] : []),
  ];
  // Where only the pilot's word is missing the tracker is the next thing to open, as it is where it stands alone.
  const toTracker = !asking && !sends && waits === report && yours, also = sends ?? waits?.sentence ?? null;
  // What is left to do comes before a debrief that can't be read.
  if (!lost && also) several.push({ key: 'rest', sentence: also, presses: toTracker ? [{ ...openTracker, kind: 'filled' }] : [] });
  // A flight that another one began over: on Fly its report has no place while that one flies.
  const open = !own && live.unsentReportFlight(s) === flight ? ofLast(s).find((x) => x.id === 'unsent') : undefined;
  if (!lost && open) several.push({ key: 'report', sentence: open.sentence, presses: [open.press, ...open.links].flatMap((l, i) => (l ? [{ press: l.press as StageButton['press'], label: l.text, icon: null, args: l.args ?? {}, disabled: lost, kind: i === 0 ? 'filled' as const : 'quiet' as const }] : [])) });
  if (!lost && read) several.push({ key: 'unread', sentence: read, presses: [{ ...again, kind: 'link' }] });
  // A countdown has little time: its press stands beside its sentence, also where it is the only one.
  const beside = warns && !end ? several.map((q) => ({ ...q, presses: q.presses.map((p) => (p.kind === 'filled' ? { ...p, kind: 'quiet' as const } : p)) })) : several;
  const each = beside.map((q, i) => (i === beside.length - 1 && !ending ? { ...q, sentence: under(q.sentence) } : q)), questions = each.length > (counts || ending || open ? 0 : 1) ? each : null;
  const besideRows: StageButtons = own && each.length && !ending ? { filled: asking || yours ? null : done, quiet: asking ? null : on, link: yours && !asking ? done : null } : buttons;
  const sentence = lost ? notAnswering(s, page) : ending ? under(ending.sentence) : questions ? null : wrong ? under(wrong) : now && under(now);

  const saved = own ? [row('deb.report', 'Flight', SAVED)] : [], corrected = reportSaid(d?.end), word = own ? corrected ? { figure: corrected === 'sent' ? 'Sent' : 'None', under: 'you said so', why: reportSeen(d!.end!) } : reportWord(s) : null;
  const all = [
    lead, flew ? stable(d) : null,
    ...timesFlown(told),
    word && ({ wire: 'deb.report', label: 'Report', figure: word.figure, state: 'ok', ...(word.under && { under: { wire: 'deb.report', text: word.under } }), more: { title: 'Report', rows: [row('deb.report', [word.figure, word.under].filter(Boolean).join(' '), word.why), ...saved] } } satisfies StageValue),
  ].filter((v) => v !== null);
  const distance = live.flown(told), rows: StageRow[] = [
    ...(word ? [] : saved), ...(distance == null ? [] : [row('more.flown', 'Flown', `${formatNumber(distance)} NM`)]),
    ...planRow('more.fuel.landing', 'Landing fuel', planWeight(told, live.planLandingFuel(told))),
  ];
  // The list of the flight hangs on the large value, and on the first one where no landing was recorded.
  const list: StageList = { title: 'Debrief', rows }, values = all.map((v, i) => (v === lead ? { ...v, lead: true as const, more: { title: list.title, rows: [...rows, ...v.more.rows] } } : i === 0 ? { ...v, more: { ...v.more, rows: [...v.more.rows, ...rows] } } : v));
  const above: EndAbove = { own, end: !!d?.ended && !ending && !questions && !wrong && (now?.text === `${endedSay(d.ended)}.` || (now === rest && gone !== null && found?.text === `${endedSay(d.ended)}.`)) };
  const drawn = left.flatMap((x) => x.steps), picture = pictureOf(line, headOf(told), null), lands = drawnAt(line.fork)(gateAt.ld);
  return {
    told, above, sentence, buttons: questions ? besideRows : buttons, rows: { questions: each.length || ending || !sentence ? each : [{ key: 'said', sentence, presses: [] }], buttons: besideRows }, ending, asking, unsent: !!may, figures: !!live.figuresBrief(told), line, picture, list, planSource: planSource(told), questions, stops: stopsOf(told, page, line.nodes, line.aircraft.at),
    values: values.length ? values : [{ wire: 'deb.land', label: 'Flight', figure: null, state: 'sign', sign: d || !own ? NONE : 'not read yet', lead: true, more: { title: list.title, rows } }],
    net: netAfter(told, own, lost), ways: own ? waysOf(s, page) : { outs: [], menu: [] },
    act: first?.act ?? null, steps: drawn.length ? { steps: drawn, work: !lost && left.some((x) => x.state === 'work') } : null,
    moves: !lost && first?.state === 'work' ? { ...(first.act === 'act.report' ? { kind: 'run', from: lands, to: picture.model.aircraft.at } : { kind: 'ask', from: lands, to: lands }), work: true, doneAt: null } : null,
    open: left.flatMap((x) => (x.ask && !x.stop && x.state !== 'work' ? [x.ask] : [])),
  };
}
