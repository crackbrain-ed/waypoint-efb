// What stands under the line of a debrief: the scores, the landing, the approach, the flight, the real flight, the times and the fuel. Rows on
// the ground of the page, no panels. It has no words of its own.
import { useId, useMemo, useRef, useState, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { MoreList } from '../base/MoreList.tsx';
import { Value } from '../base/Value.tsx';
import { ApproachChart, type ApproachChartProps } from '../data/ApproachChart.tsx';
import { HowMeasured, type HowMeasuredProps } from '../data/HowMeasured.tsx';
import { ProfileChart, type ProfileChartProps } from '../data/ProfileChart.tsx';
import { ScoreParts } from '../data/ScoreParts.tsx';
import { Menu } from '../overlay/Menu.tsx';
import { Popover } from '../overlay/Popover.tsx';
import { EndSaid } from './endSaid.tsx';
import type { ApproachWords, FlownApproach } from './approach.ts';
import { skylineOf } from './skyline.ts';

export interface Fact { id: string; label: string; text: string; note?: string; missing?: boolean }
export interface How { title: string; measure: { source: string; age?: string; stale: boolean; method: string; footer?: string } }
export interface ScoreView { id: 'landing' | 'flight'; title: string; number?: { figure: string; of: string }; notes: string[]; parts: { id: string; name: string; points: string | null; of: string; why?: string }[]; how: How }
export interface NoteView { kind: 'good' | 'try'; name: string; text: string; history: string | null; mute: { topic: string; label: string } | null }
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
  /** It never landed: there is no touchdown to tell of, and no approach to it. */
  noLanding?: boolean;
  touch: { sub: string; say: string | null; facts: Fact[]; how: How };
  approach: { verdicts: { heading: string; stable: boolean; rows: Fact[] }[]; how: How };
  path: { sub: string; chart: PathView; title: string; facts: Fact[]; how: How };
  real: RealView | null;
  times: { facts: Fact[]; legs: Fact[]; how: How };
  fuel: { reason: string; facts: Fact[]; how: How };
  evening: { text: string; how: How } | null;
  summary: { lines: { id: string; text: string }[]; foot: string | null } | null;
}

export interface DebriefWords extends Pick<ApproachChartProps<string, FlownApproach>, 'legend' | 'gearDown' | 'gear' | 'none'>, Record<'first' | 'notes' | 'touch' | 'approach' | 'path' | 'real' | 'times' | 'fuel' | 'evening' | 'summary' | 'scored' | 'mute' | 'muteLabel' | 'forMonth' | 'forGood' | 'reading', string> {
  scoreHead: readonly [string, string, string];
  approachHead: ApproachChartProps<string, FlownApproach>['head'];
}
export interface BelowProps<R extends string, D extends FlownApproach<R>> {
  below: Below;
  /** The recording of the approach, with what is said along its lanes. */
  approach: D;
  approachWords: ApproachWords<R, D>;
  /** The two airports, for the drawings at the ends of the profile. */
  ends: { from: string | null; to: string | null };
  /** Their names, as far as they are known. */
  names: { from: string | null; to: string | null };
  words: DebriefWords;
  measured: { link: string; close: string; words: HowMeasuredProps['words'] };
  /** What was recorded at a minute of the profile. */
  read: (at: number | null) => NonNullable<ProfileChartProps['reading']>['value'];
  busy: (press: string) => boolean;
  /** Nothing can be pressed that goes to the core. */
  lost: boolean;
  onMute: (topic: string, forGood: boolean) => void;
  onCompare: () => void;
  /** How it ended, with the way to correct it. Null while that is still asked. */
  end: Parameters<typeof EndSaid>[0] | null;
}
type Around = Pick<BelowProps<string, FlownApproach>, 'words' | 'measured'>;

const drawing = (code: string | null) => (code ? skylineOf(code).replace('sky-', '') : null);
const Measured = ({ how, measured }: { how: How } & Pick<Around, 'measured'>) => <HowMeasured label={measured.link} title={how.title} measure={how.measure} words={measured.words} close={measured.close} press="deb.measured" />;

function Section({ wire, title, sub, how, at = 'all', measured, children }: { wire: string; title: string; sub?: string | null; how?: How; measured: Around['measured']; at?: 'all' | 'wide' | 'narrow'; children: ReactNode }) {
  const id = useId();
  return (
    <section className={`wl-page-logbook__${at} wl-page-insights__section`} data-v={wire} aria-labelledby={id}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
        {how && <Measured how={how} measured={measured} />}
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      {children}
    </section>
  );
}

/** Figures beside each other. One that was not recorded has its word and never a 0. */
const Facts = ({ wire, facts, label }: { wire: string; facts: readonly Fact[]; label?: string }) => (
  <ul className="wl-page-logbook__facts" data-even aria-label={label}>
    {facts.map((f) => (
      <li className="wl-page-logbook__fact" key={f.id}>
        <Value wire={wire} label={f.label} {...(f.missing ? { state: 'sign', sign: f.text } : { figure: f.text })} {...(f.note && { under: { text: f.note, whole: true } })} />
      </li>
    ))}
  </ul>
);

/** A score with its parts, and one press away how it is made. */
function Score({ score, words: say, measured }: { score: ScoreView } & Around) {
  const [open, setOpen] = useState(false), place = useRef<HTMLDivElement>(null), opener = useRef<HTMLElement>(null), { how: { measure, title } } = score, { words } = measured;
  return (
    <div className={`wl-page-logbook__${score.id === 'landing' ? 'wide' : 'narrow'}`} data-v="deb.scores" data-score={score.id} ref={place} onClickCapture={(e) => { opener.current = (e.target as Element).closest('button'); }}>
      <ScoreParts title={score.title} number={score.number} notes={score.notes} head={say.scoreHead} parts={score.parts} method={{ text: say.scored, press: 'deb.measured', onPress: () => setOpen(!open) }} />
      <Popover anchor={opener} open={open} onClose={() => setOpen(false)} title={title} heading close={measured.close}>
        <MoreList rows={[{ label: words.source, text: measure.source }, ...(measure.age ? [{ label: words.age, text: measure.age }] : []), { label: words.method, text: [measure.method, measure.footer].filter(Boolean).join(' ') }].map((r) => ({ wire: 'deb.scores', ...r }))} />
      </Popover>
    </div>
  );
}

function Note({ note, lost, busy, onMute, words: say, measured }: { note: NoteView; busy: boolean } & Around & Pick<BelowProps<string, FlownApproach>, 'lost' | 'onMute'>) {
  const [open, setOpen] = useState(false), at = useRef<HTMLDivElement>(null), { mute } = note, close = () => setOpen(false);
  return (
    <div>
      <p><b>{note.name}</b> {note.text}</p>
      {note.history && <p className="wl-page-logbook__quiet">{note.history}</p>}
      {mute && (
        <div ref={at}>
          <Button kind="link" icon="mute" press="deb.muteMenu" opens={open} disabled={lost} busy={busy} onPress={() => (open ? close() : setOpen(true))}>{say.mute}</Button>
          <Popover anchor={at} open={open} onClose={close} title={mute.label} heading close={measured.close} narrow list>
            <Menu label={say.muteLabel} onClose={close} items={[{ icon: 'mute', text: say.forMonth, press: 'deb.mute', onPress: () => onMute(mute.topic, false) }, { icon: 'mute', text: say.forGood, press: 'deb.mute', onPress: () => onMute(mute.topic, true) }]} />
          </Popover>
        </div>
      )}
    </div>
  );
}

function Flown({ path, ends, names, read, none }: { path: Below['path']; none: string } & Pick<BelowProps<string, FlownApproach>, 'ends' | 'names' | 'read'>) {
  const [at, setAt] = useState<number | null>(null), { start: _, ...chart } = path.chart, cities = { from: drawing(ends.from), to: drawing(ends.to) };
  return (
    <div onKeyDown={(e) => { if (e.key === 'Escape' && at !== null) { e.stopPropagation(); setAt(null); } }}>
      <ProfileChart {...chart} names={names} cities={cities} reading={{ none, value: read(at), onRead: setAt, step: 5, press: 'deb.read' }} />
    </div>
  );
}

function Real({ real, title, busy, lost, onCompare }: { real: RealView; title: string; busy: boolean; lost: boolean; onCompare: () => void }) {
  const { compare, distance } = real;
  return (
    <div data-act="act.real" className="wl-page-insights__section">
      {real.facts.length > 0 && <div className="wl-page-logbook__text" role="group" aria-label={title}><MoreList rows={real.facts.map((f) => ({ wire: 'deb.real', label: f.label, text: f.text }))} /></div>}
      {compare && (
        <div className="wl-page-logbook__presses">
          <Button kind="quiet" press="deb.compare" busy={busy} disabled={lost || compare.disabled} onPress={onCompare}>{compare.label}</Button>
          {compare.reason && <p className="wl-page-logbook__quiet">{compare.reason}</p>}
        </div>
      )}
      {real.lines.length > 0 && <ul className="wl-page-logbook__text">{real.lines.map((l) => <li key={l.id}>{l.text}</li>)}</ul>}
      {distance && <ProfileChart {...distance} />}
      {real.credit && <p className="wl-page-logbook__quiet">{real.credit}</p>}
    </div>
  );
}

export function DebriefRows<R extends string, D extends FlownApproach<R>>({ below, approach: recorded, approachWords, ends, names, words: say, measured, read, busy, lost, onMute, onCompare, end }: BelowProps<R, D>) {
  const { first, scores, notes, noLanding, touch, approach, path, real, times, fuel, evening, summary } = below, around = { words: say, measured }, part = { measured };
  const chart = useMemo(() => <ApproachChart approach={recorded} words={approachWords} legend={say.legend} gearDown={say.gearDown} head={say.approachHead} gear={say.gear} none={say.none} />, [recorded, approachWords, say]);
  return (
    <div className="wl-page-logbook">
      {first && (
        <Section {...part} wire="deb.first" title={say.first} sub={first.sub}>
          <ul>{first.rows.map((r) => <li className="wl-page-insights__coming" data-next={r.next || undefined} key={r.name}><span>{r.name}</span><span className="wl-page-logbook__quiet">{r.when}</span></li>)}</ul>
        </Section>
      )}
      {scores.map((s) => <Score {...around} score={s} key={s.id} />)}
      {notes.length > 0 && <Section {...part} wire="deb.say" title={say.notes}><div className="wl-page-insights__notes">{notes.map((n) => <Note {...around} note={n} lost={lost} busy={busy('deb.mute')} onMute={onMute} key={n.kind} />)}</div></Section>}
      {!noLanding && <Section {...part} wire="deb.touch" title={say.touch} sub={touch.sub} how={touch.how}>
        <Facts wire="deb.touch" facts={touch.facts} />
        {touch.say && <p className="wl-page-logbook__text">{touch.say}</p>}
      </Section>}
      {!noLanding && <Section {...part} wire="deb.approach" title={say.approach} how={approach.how}>
        {chart}
        <div className="wl-page-insights__notes">
          {approach.verdicts.map((v) => <div data-stable={v.stable || undefined} key={v.heading}><h3 className="wl-page-logbook__title">{v.heading}</h3><MoreList rows={v.rows.map((r) => ({ wire: 'deb.approach', label: r.label, text: r.text, ...(r.note && { tag: r.note }) }))} /></div>)}
        </div>
      </Section>}
      <Section {...part} wire="deb.path" title={say.path} sub={path.sub} how={path.how}>
        <Flown path={path} ends={ends} names={names} read={read} none={say.reading} />
        <Facts wire="deb.table" facts={path.facts} label={path.title} />
      </Section>
      {real && <Section {...part} wire="deb.real" title={say.real} sub={real.who}><Real real={real} title={say.real} busy={busy('deb.compare')} lost={lost} onCompare={onCompare} /></Section>}
      <Section {...part} wire="deb.times" title={say.times} how={times.how}>
        <Facts wire="deb.times" facts={times.facts} />
        <Facts wire="deb.times" facts={times.legs} />
      </Section>
      <Section {...part} wire="deb.fuel" title={say.fuel} sub={fuel.reason} how={fuel.how} at="wide">{fuel.facts.length > 0 && <Facts wire="deb.fuel" facts={fuel.facts} />}</Section>
      {end && <Section {...part} wire="deb.end" title={end.lines.title}><EndSaid {...end} /></Section>}
      {evening && <Section {...part} wire="deb.evening" title={say.evening} how={evening.how} at="narrow"><p>{evening.text}</p></Section>}
      {summary && <Section {...part} wire="deb.say" title={say.summary}><ul>{summary.lines.map((l) => <li key={l.id}>{l.text}</li>)}</ul>{summary.foot && <p className="wl-page-logbook__quiet">{summary.foot}</p>}</Section>}
    </div>
  );
}
