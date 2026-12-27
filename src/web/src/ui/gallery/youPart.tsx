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
import { drawnNumbers, nothing, Numbers, Shows, type Shown, type Way } from './bookParts.tsx';

/** The tab You, from data that was worked out once. pages/logbook/youScene.test.ts holds it to the page. In a chart's `label` a # stands for the count. */
interface How { title: string; measure: { source: string; age?: string; method: string; footer?: string } }
type Line = Omit<TrendLineProps, 'label' | 'value' | 'press' | 'onPick' | 'form'> & { label: string; first: string };
interface Drawn { sub: string | null; how: How; chart: Line | null; empty: string }
interface First { id: string; icon: string; name: string; when: string }
interface Fact { id: string; name: string; value: string; ways?: Way[]; when?: string; note?: string; flight?: string }
type Titles = Record<'landings' | 'scores' | 'calendar' | 'hours' | 'months' | 'milestones' | 'muted' | 'noMuted' | 'on', string>;
type YearTitles = Record<'story' | 'allMonths' | 'marks' | 'how' | 'back' | 'byMonth', string>;
export interface YearData {
  words: YearTitles; how: YouData['how'];
  year: {
    when: string; title: string; ways: Way[]; shown: Shown; say: string | null; notes: string[]; chart: Omit<BarsProps & { columns: { id: string }[] }, 'pick'>; first: string; rows: Fact[]; last: Fact[]; how: How;
    touchdown: { name: string; types: { type: string; figure: string; rest: string }[]; note?: string };
  };
}
export interface YouData {
  words: Titles; titles: YearTitles; how: { link: string; close: string; words: { source: string; age: string; method: string } }; left: string | null; start: string; first: string;
  /** Null without any flight. */
  you: null | {
    top: { when: string | null; title: string; say: string | null; note: string | null; hours: string | null; how: How };
    story: { months: { id: string; name: string; lead: string; ways: Way[]; say: string }[]; few: number | null; years: { key: string; text: string }[]; notes: string[]; how: How };
    marks: Fact[] | null;
    figures: { id: string; label: string; figure?: string; ways?: Way[]; unit?: string; sign?: string; note?: string; imported?: true; asks?: { id: string; text: string } }[];
    calendar: { shown: Shown; sub: string; how: How; chart: Omit<DayGridProps, 'label' | 'press'> & { label: string } };
    hours: { shown: Shown; first: { hour: string; day: string }; sub: string | null; none: string | null; byHour: BarsProps; byDay: BarsProps; note: string; how: How };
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

const Line = ({ name, value, ways, when, note }: Fact) => (
  <><span className="wl-page-insights-you__quiet">{name}</span><b><Numbers text={value} ways={ways} /></b>{when && <span className="wl-page-insights-you__quiet">{when}</span>}{note && <span className="wl-page-insights-you__quiet wl-page-insights-you__more">{note}</span>}</>
);
const Facts = ({ facts, wires = {}, opens }: { facts: readonly Fact[]; wires?: Record<string, string>; opens?: boolean }) => facts.map((f) => (
  <li key={f.id} data-v={wires[f.id]}>
    {f.flight && opens ? <button type="button" className="wl-page-insights-you__line" data-press="you.mark"><Line {...f} /></button> : <div className="wl-page-insights-you__line"><Line {...f} /></div>}
  </li>
));

export function YearPart({ words, how: { link: _, close, words: facts }, year }: YearData) {
  const { chart, first, touchdown } = year, [value, setValue] = useState(first);
  return (
    <>
      <section aria-labelledby="year" data-v="year.top">
        <div><Button kind="link" icon="chevron-left" press="year.back" onPress={nothing}>{words.back}</Button></div>
        <p className="wl-page-insights-you__quiet">{year.when}</p>
        <h2 className="wl-page-insights-you__top" id="year" tabIndex={-1}><Numbers text={year.title} ways={year.ways} /></h2>
        {year.say && <p className="wl-page-insights-you__say">{year.say}</p>}
        {year.notes.map((n) => <p className="wl-page-insights-you__note" key={n}>{n}</p>)}
      </section>
      <section className="wl-page-insights__section" aria-labelledby="year-months">
        <h2 className="wl-page-insights-you__title" id="year-months">{words.byMonth}</h2>
        <div data-v="year.months"><Bars {...chart as BarsProps & { columns: [] }} pick={{ value, press: 'year.month', onPick: setValue, way: (id) => <Shows ways={year.shown[id]} /> }} /></div>
      </section>
      <ul className="wl-page-insights-you__lines wl-page-insights-you__year" id="year-lines" data-v="year.lines">
        <Facts facts={year.rows} opens />
        <li>
          <div className="wl-page-insights-you__line">
            <span className="wl-page-insights-you__quiet">{touchdown.name}</span>
            <ul>{touchdown.types.map((t) => <li className="wl-page-insights-you__type" key={t.type}><b>{t.type}</b><b>{t.figure}</b><span className="wl-page-insights-you__quiet">{t.rest}</span></li>)}</ul>
            {touchdown.note && <span className="wl-page-insights-you__quiet wl-page-insights-you__more">{touchdown.note}</span>}
          </div>
        </li>
        <Facts facts={year.last} opens />
      </ul>
      <div><HowMeasured label={words.how} title={year.how.title} measure={year.how.measure} words={facts} close={close} press="log.measured" /></div>
    </>
  );
}

export function YouPart({ words, titles, how: { link, close, words: facts }, left, start, first, you }: YouData) {
  const how = (h: How, label = link) => <HowMeasured label={label} title={h.title} measure={h.measure} words={facts} close={close} press="log.measured" />;
  const section = (id: Exclude<keyof Titles, 'muted' | 'noMuted' | 'on'>, { how: h, sub }: { how: How; sub: string | null }, children: ReactNode) => (
    <section className="wl-page-insights__section" aria-labelledby={id}>
      <div className="wl-page-insights__head"><h2 className="wl-page-insights-you__title" id={id}>{words[id]}</h2>{how(h)}{sub && <p className="wl-page-insights__sub">{sub}</p>}</div>
      {children}
    </section>
  );
  const unread = left && <p data-v="log.left">{left}</p>, begin = !you?.flown && <div data-v="log.empty"><Button press="log.start" onPress={nothing}>{start}</Button></div>;
  if (!you) return <>{unread}<div className="wl-page-logbook__group"><Sentence>{first}</Sentence>{begin}</div></>;
  const { top, story, marks, figures, calendar, hours, flown } = you, { label, ...days } = calendar.chart;
  const [day, setDay] = useState<string | null>(null), [hour, setHour] = useState(hours.first.hour), [weekday, setWeekday] = useState(hours.first.day);
  const by = (value: string, press: string, onPick: (id: string) => void) => ({ value, press, onPick, way: (id: string) => <Shows ways={hours.shown[id]} /> });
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
            {how(top.how)}
            {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
            {top.hours && <p className="wl-page-insights__sub">{top.hours}</p>}
          </div>
          <ul className="wl-page-insights-you__figures">
            {figures.map(({ id, label: name, figure, ways, unit, sign, note, imported, asks }) => (
              <li className="wl-page-insights-you__figure" key={id} data-v={imported && 'ins.imported'}>
                <Value wire={id === 'g' ? 'ins.g' : 'you.tiles'} label={name} figure={figure} {...drawnNumbers(figure, ways)} unit={unit} state={sign ? 'sign' : 'ok'} sign={sign} more={{ press: 'you.how', open: false, onPress: nothing }} />
                {note && <p className="wl-page-insights-you__note">{note}</p>}
                {asks && <Button kind="link" start press="you.answer" onPress={nothing}>{asks.text}</Button>}
              </li>
            ))}
          </ul>
        </section>
        {flown && (
          <section className="wl-page-insights__section" aria-labelledby="story">
            <div>
              <h2 className="wl-page-insights-you__title" id="story">{titles.story}</h2>
              {story.years.length > 0 && <div className="wl-page-insights-you__years">{story.years.map(({ key, text }) => <Button kind="link" start press="you.year" onPress={nothing} key={key}>{text}<Icon name="chevron-right" size={18} /></Button>)}</div>}
            </div>
            <ul className="wl-page-insights-you__lines" data-v="you.story">
              {story.months.slice(0, story.few ?? undefined).map((m) => <li className="wl-page-insights-you__line" key={m.id}><h3 className="wl-page-insights-you__month">{m.name}</h3><div><p><b><Numbers text={m.lead} ways={m.ways} /></b></p><p>{m.say}</p></div></li>)}
            </ul>
            {story.few && <div><Button kind="quiet" press="you.months" onPress={nothing}>{titles.allMonths}</Button></div>}
            {story.notes.length > 0 && <Notes notes={story.notes} />}
          </section>
        )}
        {marks && (
          <section className="wl-page-insights__section" aria-labelledby="marks">
            <h2 className="wl-page-insights-you__title" id="marks">{titles.marks}</h2>
            <ul className="wl-page-insights-you__lines" data-v="you.marks"><Facts facts={marks} wires={{ next: 'ins.next' }} opens /></ul>
          </section>
        )}
        {section('calendar', calendar, <div data-v="you.calendar"><DayGrid {...days} label={counted(label)} press="you.day" value={day} onPick={setDay} way={(id) => <Shows ways={calendar.shown[id]} />} /></div>)}
        {section('hours', hours, <><div data-v="you.hours">{hours.none ? <Empty>{hours.none}</Empty> : <div className="wl-page-insights-you__hours"><Bars {...hours.byHour} pick={by(hour, 'you.hour', setHour)} /><Bars {...hours.byDay} pick={by(weekday, 'you.weekday', setWeekday)} /></div>}</div><Notes notes={[hours.note]} /></>)}
        {flown && section('scores', flown.scores, <Trend {...flown.scores} wire="you.scores" form="scores" press="you.score" />)}
        {flown && section('months', flown.months, <><div data-v="you.months">{flown.months.chart ? <Bars {...flown.months.chart} /> : <Empty>{flown.months.empty}</Empty>}</div>{flown.months.note && <Notes notes={[flown.months.note]} />}</>)}
        {flown?.landings && section('landings', flown.landings, <><Trend {...flown.landings} wire="you.rates" form="dots" press="you.landing" /><Notes notes={flown.landings.notes} /></>)}
        {flown && section('milestones', flown.milestones, (
          <>
            <ul data-v="you.milestones" tabIndex={-1}>
              {[...flown.milestones.rows.slice(0, flown.milestones.few?.count), ...(flown.milestones.next ? [flown.milestones.next] : [])].map(({ id, icon, name, when }) => <li className="wl-page-insights-you__first" key={id}><span className="wl-page-insights-you__sign"><Icon name={icon} /></span><b className="wl-page-insights-you__name">{name}</b><span className="wl-page-insights-you__when">{when}</span></li>)}
            </ul>
            {flown.milestones.few && <div><Button kind="link" press="you.firsts" onPress={nothing}>{flown.milestones.few.all}</Button></div>}
          </>
        ))}
        {flown && (
          <section className="wl-page-insights__section" aria-labelledby="muted">
            <h2 className="wl-page-insights-you__title" id="muted">{words.muted}</h2>
            <div data-v="you.muted">{flown.muted.length ? <ul>{flown.muted.map(({ topic, name, until }) => <Row label={name} state={until} key={topic}><Button kind="link" press="ins.unmute" onPress={nothing}>{words.on}</Button></Row>)}</ul> : <p>{words.noMuted}</p>}</div>
          </section>
        )}
        {flown && <div>{how(story.how, titles.how)}</div>}
      </div>
      {begin}
    </>
  );
}
