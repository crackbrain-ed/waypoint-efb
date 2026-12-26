import { useState, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Value } from '../base/Value.tsx';
import { Bars, type BarsProps } from '../data/Bars.tsx';
import { DayGrid, type DayGridProps } from '../data/DayGrid.tsx';
import { HowMeasured } from '../data/HowMeasured.tsx';
import { TrendLine, type TrendLineProps } from '../data/TrendLine.tsx';
import { Row } from '../form/Row.tsx';
import { nothing } from './bookParts.tsx';

/** The tab You, from data that was worked out once. pages/logbook/youScene.test.ts holds it to the page. In a chart's `label` a # stands for the count. */
interface How { title: string; measure: { source: string; age?: string; method: string; footer?: string } }
type Line = Omit<TrendLineProps, 'label' | 'value' | 'press' | 'onPick' | 'form'> & { label: string; first: string };
interface Drawn { sub: string | null; how: How; chart: Line | null; empty: string }
interface First { id: string; icon: string; name: string; when: string }
type Titles = Record<'landings' | 'scores' | 'calendar' | 'hours' | 'months' | 'milestones' | 'muted' | 'on', string>;
export interface YouData {
  words: Titles; how: { link: string; close: string; words: { source: string; age: string; method: string } }; left: string | null; start: string; first: string;
  /** Null without any flight. */
  you: null | {
    top: { title: string; say: string | null; note: string | null; how: How };
    figures: { id: string; label: string; figure?: string; unit?: string; sign?: string; note?: string; imported?: true }[];
    calendar: { sub: string; how: How; chart: Omit<DayGridProps, 'label' | 'press'> & { label: string } };
    hours: { sub: string | null; none: string | null; byHour: BarsProps; byDay: BarsProps; note: string; how: How };
    flown: null | {
      landings: Drawn & { notes: string[] }; scores: Drawn;
      months: { sub: string; chart: BarsProps | null; empty: string; note: string | null; how: How };
      milestones: { sub: string; rows: First[]; next: First | null; few: { count: number; all: string } | null; how: How };
      muted: { topic: string; name: string; until: string }[];
    };
  };
}

const counted = (label: string) => (shown: number) => label.replace('#', `${shown}`);
const Notes = ({ notes }: { notes: readonly string[] }) => <div>{notes.map((n) => <p className="wl-page-insights-you__note" key={n}>{n}</p>)}</div>;
const Empty = ({ children }: { children: string }) => <p className="wl-page-insights__empty">{children}</p>;

function Trend({ chart, empty, wire, form, press }: { chart: Line | null; empty: string; wire: string; form: 'dots' | 'scores'; press: string }) {
  const [value, setValue] = useState(chart?.first ?? '');
  if (!chart) return <div data-v={wire}><Empty>{empty}</Empty></div>;
  const { label, first: _, ...line } = chart;
  return <div data-v={wire}><TrendLine form={form} {...line} label={counted(label)} value={value} press={press} onPick={setValue} onOpen={nothing} /></div>;
}

export function YouPart({ words, how: { link, close, words: facts }, left, start, first, you }: YouData) {
  const how = (h: How) => <HowMeasured label={link} title={h.title} measure={h.measure} words={facts} close={close} press="log.measured" />;
  const section = (id: Exclude<keyof Titles, 'muted' | 'on'>, wide: boolean, { how: h, sub }: { how: How; sub: string | null }, children: ReactNode) => (
    <section className={`${wide ? 'wl-page-logbook__wide' : 'wl-page-logbook__narrow'} wl-page-insights__section`} aria-labelledby={id}>
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id={id}>{words[id]}</h2>{how(h)}{sub && <p className="wl-page-insights__sub">{sub}</p>}</div>
      {children}
    </section>
  );
  const unread = left && <p data-v="log.left">{left}</p>, begin = !you?.flown && <div data-v="log.empty"><Button press="log.start" onPress={nothing}>{start}</Button></div>;
  if (!you) return <>{unread}<div className="wl-page-logbook__group"><Sentence>{first}</Sentence>{begin}</div></>;
  const { top, figures, calendar, hours, flown } = you, { label, ...days } = calendar.chart;
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="you">
          <div className="wl-page-insights__head" data-v="you.tiles">
            <h2 className="wl-page-logbook__title" id="you">{top.title}</h2>
            {how(top.how)}
            {top.say && <p className="wl-page-insights-you__say">{top.say}</p>}
            {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
          </div>
          <ul className="wl-page-insights-you__figures">
            {figures.map(({ id, label: name, figure, unit, sign, note, imported }) => (
              <li className="wl-page-insights-you__figure" key={id} data-v={imported && 'ins.imported'}>
                <Value wire={id === 'g' ? 'ins.g' : 'you.tiles'} label={name} figure={figure} unit={unit} state={sign ? 'sign' : 'ok'} sign={sign} more={{ press: 'you.how', open: false, onPress: nothing }} />
                {note && <p className="wl-page-insights-you__note">{note}</p>}
              </li>
            ))}
          </ul>
        </section>
        {flown && section('landings', true, flown.landings, <><Trend {...flown.landings} wire="you.rates" form="dots" press="you.landing" /><Notes notes={flown.landings.notes} /></>)}
        {flown && section('scores', false, flown.scores, <Trend {...flown.scores} wire="you.scores" form="scores" press="you.score" />)}
        {section('calendar', true, calendar, <div data-v="you.calendar"><DayGrid {...days} label={counted(label)} press="you.day" /></div>)}
        {section('hours', false, hours, <><div data-v="you.hours">{hours.none ? <Empty>{hours.none}</Empty> : <div className="wl-page-insights-you__hours"><Bars {...hours.byHour} /><Bars {...hours.byDay} /></div>}</div><Notes notes={[hours.note]} /></>)}
        {flown && section('months', true, flown.months, <><div data-v="you.months">{flown.months.chart ? <Bars {...flown.months.chart} /> : <Empty>{flown.months.empty}</Empty>}</div>{flown.months.note && <Notes notes={[flown.months.note]} />}</>)}
        {flown && section('milestones', false, flown.milestones, (
          <>
            <ul data-v="you.milestones" tabIndex={-1}>
              {[...flown.milestones.rows.slice(0, flown.milestones.few?.count), ...(flown.milestones.next ? [flown.milestones.next] : [])].map(({ id, icon, name, when }) => <li className="wl-page-insights-you__first" key={id}><span className="wl-page-insights-you__sign"><Icon name={icon} /></span><b className="wl-page-insights-you__name">{name}</b><span className="wl-page-insights-you__when">{when}</span></li>)}
            </ul>
            {flown.milestones.few && <div><Button kind="link" press="you.firsts" onPress={nothing}>{flown.milestones.few.all}</Button></div>}
          </>
        ))}
        {flown && flown.muted.length > 0 && (
          <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="muted">
            <h2 className="wl-page-logbook__title" id="muted">{words.muted}</h2>
            <ul data-v="you.muted">{flown.muted.map(({ topic, name, until }) => <Row label={name} state={until} key={topic}><Button kind="link" press="ins.unmute" onPress={nothing}>{words.on}</Button></Row>)}</ul>
          </section>
        )}
      </div>
      {begin}
    </>
  );
}
