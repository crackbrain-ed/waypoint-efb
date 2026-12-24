import type { ReactNode } from 'react';
import { Icon } from '../base/Icon.tsx';
import { Choice } from '../form/Choice.tsx';

export interface WeatherCell {
  /** What it says, as "arr.wind": its last word is wind, visibility, cloud, runway, qnh or atis. */
  key: string;
  /** A sign by its name, or a drawing, as the wind's arrow. */
  icon?: ReactNode;
  /** Null: not known. It keeps its place, and the others theirs. A cell that is not wanted here is not given. */
  text: string | null;
  /** What follows in plain, muted words: "then 1,400". */
  muted?: string;
  /** One bold word after it: "new". */
  mark?: string;
  /** What a screen reader hears before it, as "Visibility". */
  label?: string;
}

export interface WeatherBlockProps {
  /** The airport, as "XEXA". A long name ends in "…". */
  name: string;
  /** The weather in a word or two, with its sign. */
  word?: string | null;
  icon?: string;
  /** What is forecast, when it is something else. */
  forecast?: string | null;
  cells: readonly WeatherCell[];
  /** The clocks as they are read out are one sentence. Without a local time only the Zulu time stands there. */
  times?: { local?: { time: string; word: string } | null; zulu: string; note?: string | null; said: string } | null;
  /** The report as it was sent. */
  metar?: string | null;
  mode: 'brief' | 'metar';
  onMode: (mode: 'brief' | 'metar') => void;
  /** The words of the switch, and its press's id. */
  modes: { label: string; brief: string; metar: string; press: string };
  /** The age of a report that is too old; its values are muted then. */
  age?: string | null;
  /** Where the report is from, when it is not the airport's own. */
  source?: string | null;
  /** Said when there is no report. */
  none?: string | null;
  /** Over the name: an event at this airport. */
  event?: ReactNode;
  columns?: 1 | 2;
}

/** A name of so many letters is a code. A longer one has a line of its own, so that only the name is ever cut and never the weather. */
const CODE = 5;
/** The cells under the name; the others stand under the clocks. */
const FIRST = ['visibility', 'cloud'], kindOf = (cell: WeatherCell) => cell.key.slice(cell.key.lastIndexOf('.') + 1);

const Cell = ({ cell }: { cell: WeatherCell }) => (
  <p className="wl-weather-block__cell" data-cell={kindOf(cell)} data-v={cell.key}>
    {cell.text !== null && <>
      {cell.icon && <span className="wl-weather-block__sign">{typeof cell.icon === 'string' ? <Icon name={cell.icon} size={18} /> : cell.icon}</span>}
      {cell.label && <span className="wl-said">{cell.label} </span>}
      <span className="wl-weather-block__words">{cell.text}{cell.muted && <span className="wl-weather-block__then">, {cell.muted}</span>}{cell.mark && <> <b>{cell.mark}</b></>}</span>
    </>}
  </p>
);
/** Cells in fixed columns, the same at both airports. Where one is left out they close up. */
const Cells = ({ cells, whole }: { cells: readonly WeatherCell[]; whole: number }) => (cells.length === 0 ? null
  : <div className="wl-weather-block__cells" data-closed={cells.length < whole || undefined}>{cells.map((c) => <Cell key={c.key} cell={c} />)}</div>);

/** One airport's weather, clocks, runway and ATIS: exactly what it is given, in words or as the report was sent. */
export function WeatherBlock({ name, word, icon, forecast, cells, times, metar, mode, onMode, modes, age, source, none, event, columns = 1 }: WeatherBlockProps) {
  const raw = mode === 'metar' && !!metar && !none, wind = cells.find((c) => kindOf(c) === 'wind');
  const first = cells.filter((c) => FIRST.includes(kindOf(c))), more = cells.filter((c) => c !== wind && !first.includes(c)), long = name.length > CODE;
  return (
    <section className={`wl-weather-block${columns === 2 ? ' wl-weather-block--two' : ''}`} data-old={!!age || undefined} aria-label={name}>
      {event && <div className="wl-weather-block__event">{event}</div>}
      <div className="wl-weather-block__head">
        {icon && <Icon name={icon} />}
        <h3 className="wl-weather-block__title"><span className="wl-weather-block__name" data-long={long || undefined}>{name}</span>{word && `${long ? ' ' : ', '}${word}`}</h3>
        {age && <span className="wl-weather-block__age">{age}</span>}
        {metar && !none && (
          <Choice small label={modes.label} value={raw ? 'metar' : 'brief'} press={modes.press} onPick={(id) => onMode(id as 'brief' | 'metar')} options={[{ id: 'brief', text: modes.brief }, { id: 'metar', text: modes.metar }]} />
        )}
      </div>
      {times && (
        <div className="wl-weather-block__times">
          <span className="wl-said">{times.said}</span>
          <span className="wl-weather-block__clocks" aria-hidden="true">
            {times.local && <><b className="wl-weather-block__time">{times.local.time}</b><span className="wl-weather-block__word">{times.local.word}</span></>}
            <b className="wl-weather-block__time">{times.zulu}</b>{times.note && <span className="wl-weather-block__word">{times.note}</span>}
          </span>
        </div>
      )}
      <div className="wl-weather-block__report">
        {none ? <p className="wl-weather-block__none">{none}</p> : raw ? <p className="wl-weather-block__metar">{metar}</p> : <>
          {forecast && <p className="wl-weather-block__then">{forecast}</p>}
          {wind && <Cell cell={wind} />}
          <Cells cells={first} whole={2} />
        </>}
      </div>
      {!none && !raw && more.length > 0 && <div className="wl-weather-block__more"><Cells cells={more} whole={3} /></div>}
      {source && <p className="wl-weather-block__source">{source}</p>}
    </section>
  );
}
