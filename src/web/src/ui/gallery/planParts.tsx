import { Button } from '../base/Button.tsx';
import { Value } from '../base/Value.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { FigureTable, type FigureTableProps } from '../data/FigureTable.tsx';
import { PlanSpread, type PlanSpreadProps } from '../data/PlanSpread.tsx';
import { WayLines, type WayLinesProps } from '../data/WayLines.tsx';
import { nothing } from './bookParts.tsx';

/** What stands under the answer on the pages of the plan, the briefing and the route, from data that was worked out once. */
export interface PlanWords { air: string; unread: string; again: string; all: string; /** So many rows stand there first. */ first: number }
export interface PlanData { title: string; spread: PlanSpreadProps; note: string | null; says: string[]; tens: { label: string; figure: string; unit: string; under: string } | null; open: { text: string } }
export type TableData = Pick<FigureTableProps, 'label' | 'head' | 'rows' | 'least'>;
export interface ToldData { title: string; wind?: { lines: WayLinesProps; says: string[] }; reading?: string; unread?: string; weather: { title: string; sub: string; table: TableData | null } }

const Shown = ({ table: { rows, ...table }, wire, words }: { table: TableData; wire: 'ins.told' | 'ins.route'; words: PlanWords }) => (
  <>
    <div tabIndex={-1} data-v={`${wire}.flights`}><FigureTable {...table} rows={rows.slice(0, words.first)} opens={{ press: `${wire}.open`, onOpen: nothing }} /></div>
    {rows.length > words.first && <div><Button kind="quiet" press={`${wire}.all`} onPress={nothing}>{words.all}</Button></div>}
  </>
);
export const PlanPart = ({ title, spread, note, says, tens, open, words }: PlanData & { words: PlanWords }) => (
  <>
    <section className="wl-page-insights__section" aria-labelledby="plan">
      <h2 className="wl-page-logbook__title" id="plan">{title}</h2>
      <div data-v="ins.plan.spread"><PlanSpread {...spread} /></div>
      {note && <p className="wl-page-insights__sub" data-v="ins.plan.left">{note}</p>}
      <div><Button kind="link" start press="ins.plan.open" onPress={nothing}>{open.text}</Button></div>
    </section>
    <section className="wl-page-insights__section" aria-labelledby="plan-air">
      <h2 className="wl-page-logbook__title" id="plan-air">{words.air}</h2>
      <p data-v="ins.plan.air">{says.join(' ')}</p>
      {tens && <Value wire="ins.plan.tens" {...tens} state="ok" under={{ text: tens.under, whole: true }} />}
    </section>
  </>
);
export const ToldPart = ({ title, wind, reading, unread, weather, words }: ToldData & { words: PlanWords }) => (
  <>
    <section className="wl-page-insights__section" aria-labelledby="told-wind">
      <h2 className="wl-page-logbook__title" id="told-wind">{title}</h2>
      {unread && <div className="wl-page-logbook__group"><Sentence tone="failed" icon="failed" second={unread}>{words.unread}</Sentence><div><Button kind="quiet" press="ins.told.again" onPress={nothing}>{words.again}</Button></div></div>}
      {reading && <Sentence tone="working" icon="logbook">{reading}</Sentence>}
      {wind && <><div data-v="ins.told.wind"><WayLines {...wind.lines} /></div><p data-v="ins.told.gave">{wind.says.join(' ')}</p></>}
    </section>
    <section className="wl-page-insights__section" aria-labelledby="told-weather">
      <h2 className="wl-page-logbook__title" id="told-weather">{weather.title}</h2>
      <p className="wl-page-insights__sub" data-v="ins.told.of">{weather.sub}</p>
      {weather.table && <Shown table={weather.table} wire="ins.told" words={words} />}
    </section>
  </>
);
export const RoutePart = ({ table, words }: { table: TableData; words: PlanWords }) => <section className="wl-page-insights__section" aria-labelledby="answer"><Shown table={table} wire="ins.route" words={words} /></section>;
