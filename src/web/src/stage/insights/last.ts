// The top of Insights: how the last flight went, its score, its profile and two notes; and what stands there before the first flight. The
// verdicts are the core's; here they become figures and sentences. What the recording does not hold says so.
import { dayText, plural, RUN_RULE } from '../../insights.ts';
import { against, answers, homeNotes, PARTS, planNodes } from '../../insightsHome.ts';
import { REASON_WORDS } from '../../score.ts';
import type { Debrief, ImportedView, Insights, Score } from '../../state.ts';
import { isOnline, networkOf } from '../../viewModel.ts';
import { altitudeText, formatNumber, formatTime } from '../../wire/format.ts';
import { flownRoute } from '../logbook.ts';
import { measuredBy } from './measured.ts';
import { G_METHOD, limitSay, runText, touchOf } from './touch.ts';

export interface Small { id: string; label: string; figure: string | null; unit?: string; sign?: string; under?: { text: string } }
export interface LastPart { id: string; name: string; points: string | null; of: string; why?: string; max: number; got: number | null }
export interface LastScore { number?: { figure: string; of: string }; none: string; label: string; head: readonly [string, string, string]; parts: LastPart[] }
export interface LastMark { id: string; flown: number; height: number; text: string; words?: string; side: 'start' | 'end' }
export interface LastProfile {
  label: string;
  /** Minutes from take-off. */
  scale: { from: number; to: number };
  flown: { at: number; height: number | null }[];
  plan: { at: number; height: number }[];
  gaps: { from: number; to: number; words: string }[];
  marks: LastMark[];
  from: string; to: string; lineWords: string;
}
export interface LastFlight {
  id: string; head: string;
  lead: { figure: string | null; unit?: string; sign?: string };
  /** The run, where there is one. */
  say: string | null;
  small: Small[];
  score: LastScore | null;
  profile: LastProfile | null;
  /** In the place of the profile. */
  noProfile: string | null;
  notes: { kind: 'good' | 'try'; name: string; text: string }[];
  /** The two ends, for the drawings. */
  ends: { from: string | null; to: string | null };
}

export const lastWords = { open: 'Open debrief', unread: "The recording of this flight can't be read.", noHeight: 'The altitude of this flight was not recorded.' };
const none = 'Not recorded';

function scoreOf(score: Score | null): LastScore | null {
  if (!score) return null;
  const scored = score.state === 'scored' && score.number !== null;
  return {
    ...(scored && { number: { figure: `${score.number}`, of: score.counted < score.of ? `landing score, from ${score.counted} of ${score.of} parts` : 'landing score' } }),
    none: 'No landing score yet', label: 'The parts of the landing score', head: ['Part', 'Points', 'Why'],
    // The centreline goes with the touchdown point: what one is left out for, the other is too.
    parts: score.parts.filter((p) => p.id !== 'centreline' || p.points !== null).map((p, i, all) => ({
      id: p.id, name: PARTS[p.id] ?? 'Centreline', points: p.points === null ? null : formatNumber(Math.round(p.points)), of: `of ${p.max}`, max: p.max, got: p.points,
      // One reason for several in a row is said once, at the first of them.
      ...(p.points === null && !(all[i - 1]?.points === null && all[i - 1].reason === p.reason) && { why: p.reason === 'noRunwayData' ? 'no runway data' : REASON_WORDS[p.reason ?? 'notRecorded'] }),
    })),
  };
}

function smallOf(d: Debrief): Small[] {
  const [, stable, air] = answers(d), told = (key: string) => { const value = d.metrics[key]?.value ?? null; return value === null ? null : Math.round(value); };
  const time = against(told('flight.airTime'), told('flight.airTimePlan')), { flight } = d;
  return [
    { id: 'stable', label: 'Stable', figure: stable.value && (/^\d/.test(stable.value) ? `by ${stable.value}` : stable.value), sign: stable.value ? undefined : stable.none, ...(stable.flag && { under: { text: stable.flag } }) },
    { id: 'air', label: 'Air time', figure: air.value, unit: air.unit, sign: air.value ? undefined : air.none, ...(air.value && time && { under: { text: time } }) },
    flight?.state === 'scored' && flight.number !== null ? { id: 'score', label: 'Flight score', figure: `${flight.number}` } : { id: 'score', label: 'Flight score', figure: null, sign: flight?.state === 'partsOnly' ? 'No total yet' : 'No score' },
  ];
}

/** Height over the time in the air, over the plan's from its own take-off. Null: no height between take-off and landing. */
function profileOf(d: Debrief, from: string | null, to: string | null): LastProfile | null {
  const { takeOffAt, landedAt, distanceNm } = d.figures;
  if (!takeOffAt || !landedAt) return null;
  const start = Date.parse(takeOffAt), minute = (at: string) => (Date.parse(at) - start) / 60_000, end = minute(landedAt), { points } = d.profile;
  if (!(end > 0)) return null;
  const flown = points.map((p) => ({ at: minute(p.at), height: p.heightFt })).filter((p) => p.at >= 0 && p.at <= end), known = flown.flatMap((p) => (p.height === null ? [] : [{ at: p.at, height: p.height }]));
  if (known.length < 2) return null;
  // The plan's heights are over the sea and the flown ones over the field.
  const field = points.find((p) => p.altitudeFt !== null && p.heightFt !== null), ground = field ? field.altitudeFt! - field.heightFt! : 0;
  const plan = d.plan ? planNodes(d.plan).map(([at, feet]) => ({ at, height: Math.max(0, feet - ground) })) : [];
  const gaps = d.profile.gaps.map((g) => ({ from: Math.max(0, minute(g.from)), to: Math.min(end, minute(g.to)), words: `Not recorded ${formatTime(g.from)} to ${formatTime(g.to)}.` })).filter((g) => g.to > g.from);
  const level = d.flownLevelFt == null ? null : altitudeText(d.flownLevelFt, d.flownLevelFt), reached = level && [level.text, level.unit].filter(Boolean).join(' ');
  const mark = (id: string, at: string | null, name: string, key: string, planKey: string, side: LastMark['side']): LastMark[] => {
    if (at === null || minute(at) < 0 || minute(at) > end) return [];
    // The point stands on the line: at the last height that was recorded before it.
    const height = known.filter((p) => p.at <= minute(at)).at(-1)?.height, words = against(d.metrics[key]?.value ?? null, d.metrics[planKey]?.value ?? null);
    return height === undefined ? [] : [{ id, flown: minute(at), height, text: `${name} ${formatTime(at)}`, ...(words && { words }), side }];
  };
  const marks = [...mark('climb', d.topOfClimbAt, reached ?? 'Top of climb', 'flight.topOfClimb', 'flight.topOfClimbPlan', 'start'), ...mark('descent', d.topOfDescentAt, 'Down', 'flight.topOfDescent', 'flight.topOfDescentPlan', 'end')], planned = plan.length > 1;
  const distance = distanceNm === null ? 'flown' : `flown ${formatNumber(Math.round(distanceNm))} NM`;
  return {
    label: `${planned ? 'The altitude that was flown, over the plan' : 'The altitude that was flown'}${reached ? `: up to ${reached}` : ''}.`,
    scale: { from: 0, to: Math.max(end, ...plan.map((p) => p.at)) }, flown, plan: planned ? plan : [], gaps, marks, from: from ?? none, to: to ?? none, lineWords: planned ? `${distance}, with the plan dotted` : distance,
  };
}

/** Null without a flight. The recording may be missing: then the row of the logbook still says the landing. */
export function lastFlight(view: Insights): LastFlight | null {
  const row = view.logbook[0], d = view.home.latest;
  if (!row) return null;
  const touch = touchOf(row, view.band), byG = touch?.by === 'g';
  const profile = d?.figures.readable ? profileOf(d, row.from, row.to) : null;
  return {
    id: row.id, head: [`Last flight, ${dayText(row.date, view.today)}, ${flownRoute(row)}`, ...(isOnline(d?.start?.scenario) ? [`on ${networkOf(d?.start?.scenario)}`] : [])].join(', '),
    lead: touch ? { figure: touch.figure, unit: byG ? `G, a ${touch.word} landing` : `ft/min, ${touch.word}` } : { figure: null, sign: 'Landing not recorded' },
    say: byG && touch.held ? runText(view.home.run) : null,
    small: [...(byG ? [touch.rate ? { id: 'rate', label: 'Landing rate', figure: touch.rate.split(' ')[0], unit: 'ft/min' } : { id: 'rate', label: 'Landing rate', figure: null, sign: none }] : []), ...(d ? smallOf(d) : [])],
    score: d ? scoreOf(d.landing) : null, profile, noProfile: profile ? null : d?.figures.readable ? lastWords.noHeight : lastWords.unread,
    notes: d ? homeNotes(d).map(({ kind, text }) => ({ kind, name: kind === 'good' ? 'Went well.' : 'To try.', text })) : [], ends: { from: row.from, to: row.to },
  };
}

/** Before the first flight: what the scores will show, and what comes when. */
export const firstPage = {
  scores: { title: 'Your scores', none: 'Fly once and your landing, your approach and your flight against the plan show up here.' },
  coming: { title: 'Milestones', rows: [{ name: 'First flight in your logbook', when: 'After your first flight' }, { name: 'Trends', when: 'After 5 flights' }, { name: 'Goals and your own range', when: 'After 20 flights' }] },
};
/** With an import and no flight of its own. */
export const importedSay = ({ onlineMinutes }: ImportedView) =>
  `${plural(Math.round(onlineMinutes / 60), 'hour')} online before your first flight with wayPoint. Imported history fills the calendar and the airport list; landings start with your first flight.`;

/** How the whole page is measured. */
export const howHome = (view: Insights) => ({
  link: 'How this is measured', title: 'Insights',
  measure: measuredBy(view, 'The last flight is as its debrief has it. The form is your first 10 flights that have the value against the last 10, as medians; below 20 nothing is compared. A focus goal is judged on your last 5 flights that can be judged for it. '
    + `${RUN_RULE} Touchdown point and centreline are worked out from the recording and wayPoint's list of runways, so they are about. They count only for flights from 1.0.16 on. ${G_METHOD} ${view.types.map((t) => limitSay(t.name ?? 'Type not told', t.limit)).join(' ')}`.trim(), { footer: true }),
});
