// You: the pilot's own flights as figures, then every landing, the scores, when and how long, the firsts, and last the notes that are muted.
// Before the first recorded flight only what counts an import is drawn.
import { useRef, useState, type ReactNode } from 'react';
import { leftOut, words as log } from '../../stage/logbook.ts';
import { measured } from '../../stage/insights/measured.ts';
import { words, youOf, type Measure, type You as Told } from '../../stage/insights/you.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { Bars } from '../../ui/data/Bars.tsx';
import { DayGrid } from '../../ui/data/DayGrid.tsx';
import { Measures } from '../../ui/data/HowMeasured.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import { Measured } from './Measured.tsx';
import { Muted } from './Muted.tsx';
import type { TabProps } from './tab.ts';

const counted = (label: string) => (shown: number) => label.replace('#', `${shown}`);

/** The figures. Each opens where it comes from. */
function Figures({ figures }: { figures: Told['figures'] }) {
  const [open, setOpen] = useState<string | null>(null), opener = useRef<HTMLElement | null>(null), shown = figures.find((f) => f.id === open);
  return (
    <>
      <ul className="wl-page-insights-you__figures">
        {figures.map(({ id, note, how: _, imported, sign, ...f }) => (
          <li className="wl-page-insights-you__figure" key={id} data-v={imported && 'ins.imported'}>
            <Value wire={id === 'g' ? 'ins.g' : 'you.tiles'} {...f} state={sign ? 'sign' : 'ok'} sign={sign} more={{ press: 'you.how', open: open === id, onPress: (from) => { opener.current = from; setOpen(id); } }} />
            {note && <p className="wl-page-insights-you__note">{note}</p>}
          </li>
        ))}
      </ul>
      <Popover anchor={opener} open={!!shown} onClose={() => setOpen(null)} title={shown?.how.title ?? ''} heading close={measured.close}>{shown && <Measures measure={shown.how.measure} words={measured.words} />}</Popover>
    </>
  );
}

function Section({ id, title, wide, how, sub, children }: { id: string; title: string; wide?: boolean; how: { title: string; measure: Measure }; sub: string | null; children: ReactNode }) {
  return (
    <section className={`${wide ? 'wl-page-logbook__wide' : 'wl-page-logbook__narrow'} wl-page-insights__section`} aria-labelledby={id}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
        <Measured {...how} />
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      {children}
    </section>
  );
}
const Notes = ({ notes }: { notes: readonly string[] }) => <div>{notes.map((n) => <p className="wl-page-insights-you__note" key={n}>{n}</p>)}</div>;
const Empty = ({ children }: { children: string }) => <p className="wl-page-insights__empty">{children}</p>;

function Landings({ sub, chart, empty, notes, how, open }: NonNullable<Told['flown']>['landings'] & { open: TabProps['open'] }) {
  const [picked, pick] = useState<string | null>(null), { label, first, ...line } = chart ?? { label: '', first: '', points: [] };
  return (
    <Section id="landings" title={words.landings} wide how={how} sub={sub}>
      <div data-v="you.rates">{chart ? <TrendLine form="dots" {...line as typeof chart} label={counted(label)} value={line.points.some((p) => p.id === picked) ? picked! : first} press="you.landing" onPick={pick} onOpen={open} /> : <Empty>{empty}</Empty>}</div>
      <Notes notes={notes} />
    </Section>
  );
}

function Scores({ sub, chart, empty, how, open }: NonNullable<Told['flown']>['scores'] & { open: TabProps['open'] }) {
  const [picked, pick] = useState<string | null>(null), { label, first, ...line } = chart ?? { label: '', first: '', points: [] };
  return (
    <Section id="scores" title={words.scores} how={how} sub={sub}>
      <div data-v="you.scores">{chart ? <TrendLine form="scores" {...line as typeof chart} label={counted(label)} value={line.points.some((p) => p.id === picked) ? picked! : first} press="you.score" onPick={pick} onOpen={open} /> : <Empty>{empty}</Empty>}</div>
    </Section>
  );
}

/** The newest, or once asked for all of them, and then the next round number of hours. */
function Milestones({ sub, rows, next, few, how }: NonNullable<Told['flown']>['milestones']) {
  const [all, setAll] = useState(false), list = useRef<HTMLUListElement>(null), shown = few && !all ? rows.slice(0, few.count) : rows;
  return (
    <Section id="milestones" title={words.milestones} how={how} sub={sub}>
      <ul data-v="you.milestones" tabIndex={-1} ref={list}>
        {[...shown, ...(next ? [next] : [])].map(({ id, icon, name, when }) => <li className="wl-page-insights-you__first" key={id}><span className="wl-page-insights-you__sign"><Icon name={icon} /></span><b className="wl-page-insights-you__name">{name}</b><span className="wl-page-insights-you__when">{when}</span></li>)}
      </ul>
      {/* The button goes with its press: the focus stays with the list. */}
      {few && !all && <div><Button kind="link" press="you.firsts" onPress={() => { list.current?.focus(); setAll(true); }}>{few.all}</Button></div>}
    </Section>
  );
}

export default function You({ view, start, open, lost, actions, change }: TabProps) {
  const { top, figures, calendar, hours, flown } = youOf(view), left = leftOut(view), { label, ...days } = calendar.chart;
  const unread = left && <p data-v="log.left">{left}</p>, begin = !flown && <div data-v="log.empty"><Button press="log.start" onPress={start}>{log.none}</Button></div>;
  if (!flown && !view.imported) return <>{unread}<div className="wl-page-logbook__group"><Sentence>{log.first}</Sentence>{begin}</div></>;
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="you">
          <div className="wl-page-insights__head" data-v="you.tiles">
            <h2 className="wl-page-logbook__title" id="you">{top.title}</h2>
            <Measured {...top.how} />
            {top.say && <p className="wl-page-insights-you__say">{top.say}</p>}
            {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
          </div>
          <Figures figures={figures} />
        </section>
        {flown && <Landings {...flown.landings} open={open} />}
        {flown && <Scores {...flown.scores} open={open} />}
        <Section id="calendar" title={words.calendar} wide how={calendar.how} sub={calendar.sub}><div data-v="you.calendar"><DayGrid {...days} label={counted(label)} press="you.day" /></div></Section>
        <Section id="hours" title={words.hours} how={hours.how} sub={hours.sub}>
          <div data-v="you.hours">{hours.none ? <Empty>{hours.none}</Empty> : <div className="wl-page-insights-you__hours"><Bars {...hours.byHour} /><Bars {...hours.byDay} /></div>}</div>
          <Notes notes={[hours.note]} />
        </Section>
        {flown && (
          <Section id="months" title={words.months} wide how={flown.months.how} sub={flown.months.sub}>
            <div data-v="you.months">{flown.months.chart ? <Bars {...flown.months.chart} /> : <Empty>{flown.months.empty}</Empty>}</div>
            {flown.months.note && <Notes notes={[flown.months.note]} />}
          </Section>
        )}
        {flown && <Milestones {...flown.milestones} />}
        {flown && <Muted notes={flown.muted} lost={lost} actions={actions} change={change} />}
      </div>
      {begin}
    </>
  );
}
