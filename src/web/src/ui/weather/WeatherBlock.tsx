import type { ReactNode, Ref } from 'react';
import { Icon } from '../base/Icon.tsx';
import { Choice } from '../form/Choice.tsx';

export interface WeatherCell {
  /** What it says, as "arr.wind": its last word is wind, visibility, cloud, runway, qnh or atis. */
  key: string;
  /** Its row, for the wiring, where that is another one than its key. */
  wire?: string;
  /** A sign by its name, or a drawing, as the wind's arrow. */
  icon?: ReactNode;
  /** Null: not known. It keeps its place, and the others theirs. A cell that is not wanted here is not given. */
  text: string | null;
  /** What follows in plain, muted words: "plan". */
  muted?: string;
  /** What is forecast instead, muted as well: "then 1,400". */
  then?: string;
  /** One bold word after it: "new". */
  mark?: string;
  /** What it was before, for a moment after it changed. It stands at the end of the row and takes no room. */
  was?: string;
  /** What a screen reader hears before it, as "Visibility". */
  label?: string;
}
/** The rows of the clocks and of what is forecast, for the wiring. */
export interface WeatherWires { local: string; zulu: string; light: string; then: string; caution?: string }

export interface WeatherBlockProps {
  ref?: Ref<HTMLElement>;
  /** The airport, as "XEXA". A long name goes on in a second line. */
  name: string;
  /** The weather in a word or two, with its sign. */
  word?: string | null;
  icon?: string;
  /** What is forecast, when it is something else. It follows the weather in muted words. */
  forecast?: string | null;
  cells: readonly WeatherCell[];
  wires?: WeatherWires;
  /** The clocks as they are read out are one sentence. Without a local time only the Zulu time stands there. */
  times?: { /** "about", before the clocks. */ kind?: string; local?: { time: string; word: string } | null; zulu: string; note?: string | null; said: string } | null;
  /** The report as it was sent, and the ATIS: it stands in the report's place when there is none. */
  metar?: string | null;
  atis?: string | null;
  mode: 'brief' | 'metar';
  onMode: (mode: 'brief' | 'metar') => void;
  /** The words of the switch, and its press's id. */
  modes: { label: string; brief: string; metar: string; press: string };
  /** The time of an old report, beside a small clock; its values are muted then. `ageSaid`: what a screen reader hears before it. */
  age?: string | null;
  ageSaid?: string;
  /** Where the report is from, when it is not the airport's own. */
  source?: string | null;
  /** A danger the report tells of, as one line under the name, also over the report as it was sent. */
  caution?: string | null;
  /** Another airport beside this one has a caution: its place is kept here too, so that their rows stay level. */
  cautionRoom?: boolean;
  /** What the sim has otherwise than the report, as one line. */
  differs?: string | null;
  /** Makes the name a button that opens the list of what else is known, with a small arrow down. The list itself is drawn outside the block. */
  more?: { press: string; open: boolean; onPress: (from: HTMLElement) => void };
  /** Said in the place of the weather when there is no report. What else is given is still shown. */
  none?: string | null;
  /** Over the name: an event at this airport. */
  event?: ReactNode;
  /** The airport's town, before there is weather. */
  town?: string | null;
  /** Keeps the place of an event, also while there is none, so that nothing of the line hangs down to it. Over the form nothing hangs down so far. */
  room?: 'form' | 'line' | 'none';
  /** The rows under the clocks that stand there, by their first cell: one may be empty at every airport that is shown. With none and no clocks, their row goes too. */
  rows?: readonly string[];
}

/** A name of so many letters is a code. A longer one goes on in lines of its own. */
const CODE = 5;
/** The rows under the clocks, the same at every airport, and what stands in each. */
const ROWS = [['wind'], ['visibility', 'cloud'], ['qnh', 'atis'], ['runway']], ALL = ROWS.map(([name]) => name), kindOf = (cell: WeatherCell) => cell.key.slice(cell.key.lastIndexOf('.') + 1);

const Cell = ({ cell, then }: { cell: WeatherCell; then?: string }) => (
  <span className="wl-weather-block__cell" data-cell={kindOf(cell)} data-v={cell.wire ?? cell.key}>
    {cell.text !== null && <>
      {cell.icon && <span className="wl-weather-block__sign">{typeof cell.icon === 'string' ? <Icon name={cell.icon} size={18} /> : cell.icon}</span>}
      {cell.label && <span className="wl-said">{cell.label} </span>}
      <span className="wl-weather-block__words">{cell.text}{cell.muted && <span className="wl-weather-block__then">, {cell.muted}</span>}{cell.then && <span className="wl-weather-block__then" data-v={then}>, {cell.then}</span>}{cell.mark && <> <b>{cell.mark}</b></>}</span>
      {cell.was && <> <span className="wl-weather-block__was">{cell.was}</span></>}
    </>}
  </span>
);

/** The rows with something in them at one of the airports, and so many at least. */
export function rowsOf(airports: readonly (readonly WeatherCell[])[], least = 0): string[] {
  const told = ROWS.filter((kinds) => airports.some((cells) => cells.some((c) => c.text !== null && kinds.includes(kindOf(c))))).map(([name]) => name), empty = ALL.filter((name) => !told.includes(name)).slice(0, Math.max(0, least - told.length));
  return ALL.filter((name) => told.includes(name) || empty.includes(name));
}

/** One airport's weather, clocks, runway and ATIS: exactly what it is given, in words or as the report was sent. Its rows are always there: what is missing leaves its row empty, so both airports have the same value at the same height. */
export function WeatherBlock({ ref, name, word, icon, forecast, cells, wires, times, metar, atis, mode, onMode, modes, age, ageSaid, source, caution, cautionRoom, differs, more, none, event, town, room, rows = ALL }: WeatherBlockProps) {
  const sent = metar || atis, raw = mode === 'metar' && !!sent, title = <span className="wl-weather-block__name" data-long={name.length > CODE || undefined}>{name}</span>;
  return (
    <section ref={ref} className="wl-weather-block" data-old={!!age || undefined} data-raw={raw || undefined} data-room={room} aria-label={name}>
      {event && <div className="wl-weather-block__event">{event}</div>}
      <div className="wl-weather-block__head">
        <h3 className="wl-weather-block__title">{more
          ? <button type="button" className="wl-weather-block__open" data-press={more.press} aria-haspopup="dialog" aria-expanded={more.open} onClick={(e) => more.onPress(e.currentTarget)}>{title}<Icon name="chevron-down" size={18} /></button>
          : title}{town && <span className="wl-weather-block__town">, {town}</span>}</h3>
        {age && <span className="wl-weather-block__age"><Icon name="stale" size={18} />{ageSaid && <span className="wl-said">{ageSaid} </span>}{age}</span>}
        {sent && (
          <Choice small label={modes.label} value={raw ? 'metar' : 'brief'} press={modes.press} onPick={(id) => onMode(id as 'brief' | 'metar')} options={[{ id: 'brief', text: modes.brief }, { id: 'metar', text: modes.metar }]} />
        )}
      </div>
      {(caution || cautionRoom) && <p className="wl-weather-block__row wl-weather-block__caution" data-row="caution" data-v={caution ? wires?.caution : undefined}>{caution && <><span className="wl-weather-block__sign"><Icon name="wind" size={18} /></span>{caution}</>}</p>}
      <p className="wl-weather-block__row" data-row="weather">
        {none && <span className="wl-weather-block__none">{none}</span>}
        {icon && <span className="wl-weather-block__sign"><Icon name={icon} size={18} /></span>}
        {(word || forecast) && <span className="wl-weather-block__now">{word && <b>{word}</b>}{word && forecast && ', '}{forecast && <span className="wl-weather-block__then" data-v={wires?.then}>{forecast}</span>}</span>}
      </p>
      {(times || rows.length > 0) && <div className="wl-weather-block__row wl-weather-block__times" data-row="times">
        {times && <>
          <span className="wl-said">{times.said}</span>
          <span className="wl-weather-block__clocks" data-about={times.kind ? true : undefined} aria-hidden="true">
            {times.kind && <span className="wl-weather-block__word">{times.kind}</span>}
            {times.local && <><b className="wl-weather-block__time" data-v={wires?.local}>{times.local.time}</b><span className="wl-weather-block__word">{times.local.word}</span></>}
            <b className="wl-weather-block__time" data-v={wires?.zulu}>{times.zulu}</b>{times.note && <span className="wl-weather-block__word" data-v={wires?.light}>{times.note}</span>}
          </span>
        </>}
      </div>}
      {raw ? <p className="wl-weather-block__metar">{sent}</p>
        : ROWS.filter(([name]) => rows.includes(name)).map((kinds) => <p className="wl-weather-block__row" data-row={kinds[0]} key={kinds[0]}>{kinds.flatMap((kind) => cells.filter((c) => kindOf(c) === kind)).map((c) => <Cell key={c.key} cell={c} then={wires?.then} />)}</p>)}
      {differs && <p className="wl-weather-block__differs"><Icon name="info" size={18} />{differs}</p>}
      {source && <p className="wl-weather-block__source">{source}</p>}
    </section>
  );
}
