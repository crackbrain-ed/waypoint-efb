// You: the pilot's own flights in a sentence and a few figures, month by month, the marks, when and how long, the scores, the firsts, and last the notes that are muted.
// Before the first recorded flight only what counts an import is drawn.
import { useRef, useState, type ReactNode } from 'react';
import { leftOut, words as log } from '../../stage/logbook.ts';
import { measured } from '../../stage/insights/measured.ts';
import { words as year } from '../../stage/insights/year.ts';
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
import { Safe } from '../Safe.tsx';
import { Facts } from './Facts.tsx';
import { Measured } from './Measured.tsx';
import { Muted } from './Muted.tsx';
import { isMade, type TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { useNames } from './useNames.ts';
import { drawnWays, ShowWays, Ways } from './Ways.tsx';

const counted = (label: string) => (shown: number) => label.replace('#', `${shown}`);

/** The figures. Each opens where it comes from, and two of them have a page with all of it. */
function Figures({ figures, down }: { figures: Told['figures'] } & Pick<TabProps, 'down'>) {
  const [open, setOpen] = useState<string | null>(null), opener = useRef<HTMLElement | null>(null), shown = figures.find((f) => f.id === open);
  return (
    <>
      <ul className="wl-page-insights-you__figures">
        {figures.map(({ id, note, how: _, imported, sign, asks, ways, ...f }) => (
          <li className="wl-page-insights-you__figure" key={id} data-v={imported && 'ins.imported'}>
            <Value wire={id === 'g' ? 'ins.g' : 'you.tiles'} {...f} {...drawnWays(f.figure, ways)} state={sign ? 'sign' : 'ok'} sign={sign} more={{ press: 'you.how', open: open === id, onPress: (from) => { opener.current = from; setOpen(id); } }} />
            {note && <p className="wl-page-insights-you__note">{note}</p>}
            {asks && isMade({ tab: 'home', q: asks.id }) && <Button kind="link" start press="you.answer" onPress={() => down({ tab: 'home', q: asks.id, range: asks.range })}>{asks.text}</Button>}
          </li>
        ))}
      </ul>
      <Popover anchor={opener} open={!!shown} onClose={() => setOpen(null)} title={shown?.how.title ?? ''} heading close={measured.close}>{shown && <Measures measure={shown.how.measure} words={measured.words} />}</Popover>
    </>
  );
}

function Section({ id, title, how, sub, children }: { id: string; title: string; how: { title: string; measure: Measure }; sub: string | null; children: ReactNode }) {
  return (
    <section className="wl-page-insights__section" aria-labelledby={id}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-insights-you__title" id={id}>{title}</h2>
        <Measured {...how} />
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
      </div>
      <Safe part={`logbook.${id}`}>{children}</Safe>
    </section>
  );
}
const Notes = ({ notes }: { notes: readonly string[] }) => <div>{notes.map((n) => <p className="wl-page-insights-you__note" key={n}>{n}</p>)}</div>;
const Empty = ({ children }: { children: string }) => <p className="wl-page-insights__empty">{children}</p>;

function Landings({ sub, chart, empty, notes, how, open }: NonNullable<NonNullable<Told['flown']>['landings']> & { open: TabProps['open'] }) {
  const [picked, pick] = useKept<string | null>('you.landing', null), { label, first, ...line } = chart ?? { label: '', first: '', points: [] };
  return (
    <Section id="landings" title={words.landings} how={how} sub={sub}>
      <div data-v="you.rates">{chart ? <TrendLine form="dots" {...line as typeof chart} label={counted(label)} value={line.points.some((p) => p.id === picked) ? picked! : first} press="you.landing" onPick={pick} onOpen={open} /> : <Empty>{empty}</Empty>}</div>
      <Notes notes={notes} />
    </Section>
  );
}

function Scores({ sub, chart, empty, how, open }: NonNullable<Told['flown']>['scores'] & { open: TabProps['open'] }) {
  const [picked, pick] = useKept<string | null>('you.score', null), { label, first, ...line } = chart ?? { label: '', first: '', points: [] };
  return (
    <Section id="scores" title={words.scores} how={how} sub={sub}>
      <div data-v="you.scores">{chart ? <TrendLine form="scores" {...line as typeof chart} label={counted(label)} value={line.points.some((p) => p.id === picked) ? picked! : first} press="you.score" onPick={pick} onOpen={open} /> : <Empty>{empty}</Empty>}</div>
    </Section>
  );
}

/** The newest months, or once asked for all of them, and the way to a year. */
function Story({ months, few, years, notes, down }: Told['story'] & Pick<TabProps, 'down'>) {
  const [all, setAll] = useKept('allMonths', false), asked = useRef(false);
  // The button goes with its press: the focus goes to the first month that came.
  const first = (row: HTMLLIElement | null) => { if (asked.current) row?.focus(); asked.current = false; };
  return (
    <section className="wl-page-insights__section" aria-labelledby="story">
      <div>
        <h2 className="wl-page-insights-you__title" id="story">{year.story}</h2>
        {years.length > 0 && <div className="wl-page-insights-you__years">{years.map(({ key, text }) => <Button kind="link" start press="you.year" onPress={() => down({ tab: 'you', page: 'year', key })} key={key}>{text}<Icon name="chevron-right" size={18} /></Button>)}</div>}
      </div>
      <ul className="wl-page-insights-you__lines" data-v="you.story">
        {months.slice(0, few && !all ? few : undefined).map((m, i) => <li className="wl-page-insights-you__line" key={m.id} {...(i === few && { tabIndex: -1, ref: first })}><h3 className="wl-page-insights-you__month">{m.name}</h3><div><p><b><Ways text={m.lead} ways={m.ways} /></b></p><p>{m.say}</p></div></li>)}
      </ul>
      {few && !all && <div><Button kind="quiet" press="you.months" onPress={() => { asked.current = true; setAll(true); }}>{year.allMonths}</Button></div>}
      {notes.length > 0 && <Notes notes={notes} />}
    </section>
  );
}

/** The newest, or once asked for all of them, and then the next round number of hours. */
function Milestones({ sub, rows, next, few, how }: NonNullable<Told['flown']>['milestones']) {
  const [all, setAll] = useKept('you.firsts', false), list = useRef<HTMLUListElement>(null), shown = few && !all ? rows.slice(0, few.count) : rows;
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

export default function You({ view, start, open, down, lost, actions, change }: TabProps) {
  const [day, setDay] = useKept<string | null>('you.day', null), [hour, setHour] = useKept<string | null>('you.hour', null), [weekday, setWeekday] = useKept<string | null>('you.weekday', null);
  const { top, story, marks, figures, calendar, hours, flown } = youOf(view, useNames()), left = leftOut(view), { label, ...days } = calendar.chart;
  const unread = left && <p data-v="log.left">{left}</p>, begin = !flown && <div data-v="log.empty"><Button press="log.start" onPress={start}>{log.none}</Button></div>;
  if (!flown && !view.imported) return <>{unread}<div className="wl-page-logbook__group"><Sentence>{log.first}</Sentence>{begin}</div></>;
  const by = (value: string, press: string, onPick: (id: string) => void) => ({ value, press, onPick, way: (id: string) => <ShowWays ways={hours.shown[id]} /> });
  const openFlight = (flight: string) => { const to = { tab: 'logbook' as const, flight }; if (isMade(to)) down(to); else open(flight); };
  return (
    <>
      {unread}
      <div className="wl-page-insights-you">
        <section className="wl-page-insights__section" aria-labelledby="you">
          <div className="wl-page-insights__head" data-v="you.tiles">
            <div>
              {top.when && <p className="wl-page-insights-you__quiet">{top.when}</p>}
              <h2 className="wl-page-insights-you__top" id="you">{top.title}</h2>
              {top.say && <p className="wl-page-insights-you__say">{top.say}</p>}
            </div>
            <Measured {...top.how} />
            {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
            {top.hours && <p className="wl-page-insights__sub">{top.hours}</p>}
          </div>
          <Figures figures={figures} down={down} />
        </section>
        {flown && <Safe part="logbook.story" on={view}><Story {...story} down={down} /></Safe>}
        {marks && (
          <section className="wl-page-insights__section" aria-labelledby="marks">
            <h2 className="wl-page-insights-you__title" id="marks">{year.marks}</h2>
            <ul className="wl-page-insights-you__lines" data-v="you.marks"><Facts facts={marks} wires={{ next: 'ins.next' }} onOpen={openFlight} /></ul>
          </section>
        )}
        <Section id="calendar" title={words.calendar} how={calendar.how} sub={calendar.sub}><div data-v="you.calendar"><DayGrid {...days} label={counted(label)} press="you.day" value={day} onPick={setDay} way={(id) => <ShowWays ways={calendar.shown[id]} />} /></div></Section>
        <Section id="hours" title={words.hours} how={hours.how} sub={hours.sub}>
          <div data-v="you.hours">{hours.none ? <Empty>{hours.none}</Empty> : <div className="wl-page-insights-you__hours"><Bars {...hours.byHour} pick={by(hour ?? hours.first.hour, 'you.hour', setHour)} /><Bars {...hours.byDay} pick={by(weekday ?? hours.first.day, 'you.weekday', setWeekday)} /></div>}</div>
          <Notes notes={[hours.note]} />
        </Section>
        {flown && <Scores {...flown.scores} open={open} />}
        {flown && (
          <Section id="months" title={words.months} how={flown.months.how} sub={flown.months.sub}>
            <div data-v="you.months">{flown.months.chart ? <Bars {...flown.months.chart} /> : <Empty>{flown.months.empty}</Empty>}</div>
            {flown.months.note && <Notes notes={[flown.months.note]} />}
          </Section>
        )}
        {flown?.landings && <Landings {...flown.landings} open={open} />}
        {flown && <Milestones {...flown.milestones} />}
        {flown && <Muted notes={flown.muted} lost={lost} actions={actions} change={change} />}
        {flown && <div><Measured {...story.how} link={year.how} /></div>}
      </div>
      {begin}
    </>
  );
}
