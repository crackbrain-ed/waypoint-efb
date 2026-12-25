// What stands under the line of a debrief, from its scores to its fuel: today's sections, sentences and figures as plain data. The verdicts
// and the points are the core's. What was not recorded says so, and is never 0.
import { debriefText } from '../../debrief.ts';
import type { Measure, Vital } from '../../flightScreen.ts';
import { MUTE_LABELS } from '../../insights.ts';
import { NO_RUNWAY, PARTS, planNodes } from '../../insightsHome.ts';
import { compareButton, summaryFacts } from '../../realFlight.ts';
import { firstFlight, noteText, PART_NAMES, scorePanel, touchdownSay, verdicts } from '../../score.ts';
import type { Debrief, MuteTopic, Score } from '../../state.ts';
import { cleared, known, NOT_IN_DATA, NOT_KEPT } from '../../twin.ts';
import { fieldAltitude, levels, probeAt } from '../../ui/lib/profile.ts';
import { altitudeText, durationText, formatNumber, formatTime, windText } from '../../wire/format.ts';
import { say } from '../../wire/names.ts';

export interface Fact { id: string; label: string; text: string; note?: string; missing?: boolean }
export interface How { title: string; measure: Measure }
export interface ScoreView { id: 'landing' | 'flight'; title: string; number?: { figure: string; of: string }; notes: string[]; parts: { id: string; name: string; points: string | null; of: string; why?: string }[]; how: How }
export interface NoteView { kind: 'good' | 'try'; name: string; text: string; history: string | null; mute: { topic: MuteTopic; label: string } | null }
type Heights = { at: number; height: number | null }[];
export interface PathView {
  /** Where its minutes begin. */
  start: number;
  label: string; scale: { from: number; to: number }; flown: Heights; plan: Heights; gaps: { from: number; to: number; words: string }[];
  marks: { id: string; plan?: number; flown?: number; planHeight?: number; height?: number; text: string; words?: string; side: 'start' | 'end' }[];
  levels: { height: number; name: string }[]; ticks: { at: number; text: string }[]; from: string; to: string; lineWords: string; empty: string;
}
export interface RealView {
  who: string; facts: Fact[]; lines: { id: string; text: string }[]; credit: string | null;
  compare: { label: string; disabled: boolean; reason: string | null } | null;
  /** Height over the distance. */
  distance: { label: string; scale: { from: number; to: number }; flown: Heights; plan: Heights; real: Heights; from: string; to: string; lineWords: string } | null;
}
export interface Below {
  first: { sub: string; rows: { icon: string; name: string; when: string; next: boolean }[] } | null;
  scores: ScoreView[];
  notes: NoteView[];
  touch: { sub: string; say: string | null; facts: Fact[]; how: How };
  approach: { sub: string; verdicts: { heading: string; stable: boolean; rows: Fact[] }[]; how: How };
  path: { sub: string; chart: PathView; title: string; facts: Fact[]; how: How };
  real: RealView | null;
  times: { facts: Fact[]; legs: Fact[]; how: How };
  fuel: { reason: string; facts: Fact[]; how: How };
  evening: { text: string; how: How } | null;
  summary: { lines: { id: string; text: string }[]; foot: string | null } | null;
}

/** The headings and the words around them. */
export const headings = {
  first: 'Your first flight', scores: 'How it went', notes: 'Notes', touch: 'Touchdown', approach: 'Approach, from 10 nm', path: 'The flight', real: 'The real flight', times: 'Times', fuel: 'Fuel by phase',
  evening: 'Your evening', summary: 'Flight summary', scored: 'How scored', scoreHead: ['Part', 'Points', 'Why'], mute: 'Mute', muteLabel: 'Mute this topic', forMonth: 'Mute for 30 days', forGood: 'Mute for good', next: 'Next',
  legend: { flown: 'Flown', atGate: 'At a gate', gate: 'Gate' }, gearDown: 'Gear down', approachHead: ['Distance', 'Height', 'Speed', 'Sink rate', 'Flaps', 'Gear'], gear: { down: 'down', up: 'up' }, reading: 'No time chosen', plan: 'plan',
} as const;
export const muted = (topic: MuteTopic, forGood: boolean) => ({ title: `${MUTE_LABELS[topic]} muted`, body: forGood ? 'For good. Turn them on again under You.' : 'For 30 days. Turn them on again under You.' });

const NOT_RECORDED = 'Not recorded', NOT_KNOWN = 'Not known';
const MINUTE = 60_000;
const APPROACH = {
  sub: "The two gates with a verdict each. Speed is judged by its trend: the aircraft's approach speed can't be read.",
  method: "One sample a second: height above the touchdown point, speed, sink rate, the gear, the flaps as the handle's position number, and the NAV 1 needles where they are received. At 1,000 ft and 500 ft wayPoint looks at speed, sink rate, configuration and path. Speed is judged by its trend and spread, because the aircraft's approach speed can't be read.",
};

function score(d: Debrief, s: Score): ScoreView {
  const p = scorePanel(d, s), numbered = p.of !== null;
  return {
    id: s.id, title: s.id === 'landing' ? 'Landing score' : 'Flight score', ...(numbered && { number: { figure: p.number, of: p.of! } }),
    notes: [...(numbered ? [] : [`${p.number}.`]), p.from, ...(p.sub ? [p.sub] : []), ...p.cond.map((c) => c.text)],
    // A part without points was left out, and its reason is there.
    parts: s.parts.map((part, i) => ({ id: part.id, name: PART_NAMES[part.id] ?? PARTS[part.id] ?? part.id, points: p.parts[i].points, of: `of ${part.max}`, why: part.points === null ? `Left out. ${p.parts[i].why}`.trim() : p.parts[i].why })),
    how: { title: s.id === 'landing' ? 'Landing score' : 'Flight score', measure: p.measure },
  };
}

const mutable = (topic: string): topic is MuteTopic => topic in MUTE_LABELS;
const notesOf = (d: Debrief): NoteView[] => d.notes.map((note) => {
  const { line, history } = noteText(note);
  return { kind: note.kind, name: note.kind === 'good' ? 'Went well.' : 'To try.', text: line, history, mute: note.kind === 'try' && mutable(note.topic) ? { topic: note.topic, label: `${MUTE_LABELS[note.topic]}: the numbers stay` } : null };
});

const vital = (v: Vital): Fact => {
  const value = v.value?.map((t) => [t.text, t.unit === 'g' ? 'G' : t.unit].filter(Boolean).join(t.unit === '°' ? '' : ' ')).join(' ');
  return { id: v.key, label: v.label, text: value ?? v.flag ?? NOT_RECORDED, ...(v.plan && { note: v.plan }), ...(!value && { missing: true }) };
};

function touch(d: Debrief, text: ReturnType<typeof debriefText>['touchdown']): Below['touch'] {
  const told = touchdownSay(d), at = d.figures.touchdown, metric = (key: string) => d.metrics[key]?.value ?? null, all = Object.fromEntries(text.vitals.map((v) => [v.key, vital(v)]));
  const point = metric('landing.point'), from = metric('landing.windFrom'), speed = metric('landing.windSpeed'), word = at?.word;
  return {
    sub: text.sub, say: told && `${told.strong}${told.rest}`, how: { title: 'Touchdown', measure: text.measure },
    facts: [
      { ...all.g, ...(word && at?.peakG != null && { note: word }) }, all.landingRate, all.pitch, all.bank,
      from !== null && speed !== null ? { id: 'wind', label: 'Wind at touchdown', text: windText(from, speed) } : { id: 'wind', label: 'Wind at touchdown', text: d.figures.readable ? NOT_RECORDED : NOT_KNOWN, missing: true },
      point !== null ? { id: 'point', label: 'Touchdown point', text: `${formatNumber(Math.round(point))} ${d.metrics['landing.point']?.unit ?? 'm'} past the threshold` } : { id: 'point', label: 'Touchdown point', text: d.figures.readable ? NOT_RECORDED : NOT_KNOWN, note: NO_RUNWAY, missing: true },
    ].filter((f) => f !== undefined),
  };
}

/** The whole recording over the plan, in minutes from its beginning. The times are in the sim's own hours. */
function chart(d: Debrief): PathView {
  const f = d.figures, { points } = d.profile, dep = d.start?.from ?? NOT_RECORDED, arr = d.start?.to ?? NOT_RECORDED;
  const start = Date.parse(f.offBlocksAt ?? points[0]?.at ?? f.takeOffAt ?? d.startedAt);
  const minute = (at: string) => (Date.parse(at) - start) / MINUTE, last = f.onBlocksAt ?? points.at(-1)?.at ?? f.landedAt ?? d.endedAt, end = last ? minute(last) : 0;
  const flown = points.map((p) => ({ at: minute(p.at), height: p.heightFt })).filter((p) => p.at >= 0 && p.at <= end), told = flown.flatMap((p) => (p.height === null ? [] : [{ at: p.at, height: p.height }]));
  // The plan's heights are over the sea and the flown ones over the field. Its clock begins at its own take-off, which is set on the one flown.
  const field = points.find((p) => p.altitudeFt !== null && p.heightFt !== null), ground = field ? field.altitudeFt! - field.heightFt! : 0, off = f.takeOffAt ? minute(f.takeOffAt) : null;
  const plan = d.plan && off !== null ? planNodes(d.plan).map(([at, feet]) => ({ at: at + off, height: Math.max(0, feet - ground) })) : [], planned = plan.length > 1;
  const heightAt = (at: number) => told.filter((p) => p.at <= at).at(-1)?.height;
  const mark = (id: string, name: string, at: string | null, side: 'start' | 'end'): PathView['marks'] => { const height = at === null || minute(at) < 0 || minute(at) > end ? undefined : heightAt(minute(at)); return at && height !== undefined ? [{ id, flown: minute(at), height, text: `${name} ${formatTime(at)}`, side }] : []; };
  const to = Math.max(end, 1, ...plan.map((p) => p.at)), every = Math.max(1, Math.ceil(to / 180)) * 30, ticks: PathView['ticks'] = [];
  for (let t = Math.ceil(start / (every * MINUTE)) * every * MINUTE; (t - start) / MINUTE <= to; t += every * MINUTE) ticks.push({ at: (t - start) / MINUTE, text: formatTime(new Date(t).toISOString()) });
  const miles = f.distanceNm === null ? 'flown' : `flown ${formatNumber(Math.round(f.distanceNm))} nm`, highest = Math.max(0, ...told.map((p) => p.height), ...plan.map((p) => p.height));
  return {
    start, label: !told.length ? (planned ? 'The height that was planned. No track was recorded.' : 'No track was recorded') : planned ? 'The height that was flown, over the plan' : 'The height that was flown', scale: { from: 0, to }, flown: told.length ? flown : [], plan: planned ? plan : [],
    gaps: d.profile.gaps.map((g) => ({ from: Math.max(0, minute(g.from)), to: Math.min(to, minute(g.to)), words: `Not recorded ${formatTime(g.from)} to ${formatTime(g.to)}.` })).filter((g) => g.to > g.from),
    marks: [...mark('to', 'Take-off', f.takeOffAt, 'end'), ...mark('ld', 'Landing', f.landedAt, 'end'), ...mark('toc', 'Top of climb', d.topOfClimbAt, 'start'), ...mark('tod', 'Top of descent', d.topOfDescentAt, 'end')],
    levels: levels(fieldAltitude(points)).map((l) => ({ height: Math.max(0, l.feet - ground), name: `${formatNumber(l.feet)} ft` })).filter((l) => l.height > 0 && l.height < highest * 1.2), ticks,
    from: dep, to: arr, lineWords: !told.length ? 'the plan dotted' : planned ? `${miles}, with the plan dotted` : miles, empty: 'No track was recorded',
  };
}

/** What was recorded at a minute of the chart. The words come from the reading, never from the drawn height. */
export function readAt(d: Debrief, { start }: PathView, at: number | null): { at: number; height: number | null; name: string; text: string } | null {
  const { points, gaps } = d.profile;
  if (at === null || !points.length) return null;
  const read = probeAt(points, start + at * MINUTE, gaps);
  if (!read) return null;
  const shown = altitudeText(read.pressureAltitudeFt, read.altitudeFt === null ? null : Math.round(read.altitudeFt / 100) * 100);
  return { at: (read.time - start) / MINUTE, height: read.gap ? null : read.heightFt, name: formatTime(new Date(read.time).toISOString()), text: read.gap ? NOT_RECORDED : read.onGround ? 'on the ground' : shown ? [shown.text, shown.unit].filter(Boolean).join(' ') : 'height not recorded' };
}

function real(d: Debrief): RealView | null {
  const r = d.real;
  if (!r) return null;
  const gone = cleared(r), p = r.profile, way = (points: { alongNm: number; altitudeFt: number | null }[]) => points.map((x) => ({ at: x.alongNm, height: x.altitudeFt }));
  const total = p ? Math.max(0, ...[...p.flown, ...p.plan, ...p.real].map((x) => x.alongNm)) : 0;
  return {
    who: r.outcome === 'none' ? 'No real flight on this route was found.' : gone ? NOT_KEPT : known([['number', r.number], ['type', r.type]]),
    facts: summaryFacts(r.summary).map((f) => ({ id: f.name, label: f.name, text: f.value ?? NOT_IN_DATA, ...(f.value === null && { missing: true }) })),
    // A flight stored before 1.0.8 keeps its old words.
    lines: r.lines.map((l) => ({ id: l.topic, text: l.words.replaceAll("can't tell", 'not known') })), credit: r.attribution ?? null, compare: gone ? null : compareButton(r),
    distance: p && total > 0 ? { label: 'Altitude over distance: your flight, the plan and the real flight', scale: { from: 0, to: total }, flown: way(p.flown), plan: way(p.plan), real: way(p.real), from: d.start?.from ?? NOT_RECORDED, to: d.start?.to ?? NOT_RECORDED, lineWords: `flown, the plan dotted, the real flight dashed, up to ${formatNumber(Math.round(total))} nm` } : null,
  };
}

const ends = (d: Debrief) => (!d.start ? null : d.plan ? say('The airports are from the {planner} plan.') : 'The airports are as they were typed at Start.');

/** `figures`: the pilot reads the brief as figures, so only what stands nowhere else on this page is told of the summary. */
export function belowOf(d: Debrief, figures: boolean): Below {
  const text = debriefText(d), first = firstFlight(d), none = d.figures.readable ? NOT_RECORDED : NOT_KNOWN, { measure } = text.profile;
  const lines = d.summary?.lines.filter((l) => (figures ? l.id === 'turbulence' || l.id === 'storms' : l.id !== 'landing')).map((l) => ({ id: `${l.id} ${l.text}`, text: `${l.before ?? ''}${l.strong ?? ''}${l.text}` })) ?? [];
  return {
    first: first && { sub: first.sub, rows: first.lines.map((l) => ({ icon: l.icon, name: l.name, when: l.when, next: !!l.next })) },
    scores: [d.landing, d.flight].flatMap((s) => (s ? [score(d, s)] : [])),
    notes: notesOf(d), touch: touch(d, text.touchdown),
    approach: {
      sub: APPROACH.sub, how: { title: 'Approach', measure: { source: "wayPoint's recording of the sim", age: 'This flight', method: APPROACH.method, stale: false } },
      verdicts: verdicts(d).map((v) => ({ heading: v.heading, stable: v.stable, rows: v.rows.map((r) => ({ id: r.name, label: r.name, text: r.text, ...(r.off && { note: 'outside' }) })) })),
    },
    path: {
      sub: text.sub.replaceAll(' · ', ', '), chart: chart(d), title: d.plan ? 'Plan against flown' : 'Tops',
      facts: text.profile.facts.map((f) => ({ id: f.name, label: f.name, text: f.at ?? none, ...(f.small && { note: f.small }), ...(!f.at && { missing: true }) })),
      how: { title: 'Profile', measure: { ...measure, footer: [measure.footer, ends(d)].filter(Boolean).join(' ') } },
    },
    real: real(d),
    times: {
      facts: text.times.stops.map((s) => ({ id: s.name, label: s.name, text: s.at, ...(s.plan && { note: [`plan ${s.plan}`, s.delta].filter(Boolean).join(', ') }), ...(s.at === none && { missing: true }) })),
      legs: text.times.legs.map((l) => ({ id: l.what, label: l.what.split(', plan ')[0], text: l.duration, ...(l.what.includes(', plan ') && { note: `plan ${l.what.split(', plan ')[1]}` }), ...(l.duration === none && { missing: true }) })),
      how: { title: 'Times', measure: text.times.measure },
    },
    fuel: { reason: text.fuel.reason, facts: text.fuel.planned.map((p) => ({ id: p.name, label: p.name, text: p.value ?? 'Not on the plan', ...(p.value ? { note: headings.plan } : { missing: true }) })), how: { title: 'Fuel', measure: text.fuel.measure } },
    evening: text.evening && { text: `${text.evening.line}.`, how: { title: 'Your evening', measure: text.evening.measure } },
    summary: lines.length ? { lines, foot: d.summary?.foot ?? null } : null,
  };
}
