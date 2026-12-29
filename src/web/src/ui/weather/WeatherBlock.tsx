import type { ReactNode } from 'react';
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
  /** What it was before, for a moment after it changed. It stands under the cell and takes no room. */
  was?: string;
  /** What a screen reader hears before it, as "Visibility". */
  label?: string;
}
/** The rows of the clocks and of what is forecast, for the wiring. */
export interface WeatherWires { local: string; zulu: string; light: string; then: string; caution?: string }

export interface WeatherBlockProps {
  /** The airport, as "XEXA". A long name goes on in a second line. */
  name: string;
  /** The weather in a word or two, with its sign. */
  word?: string | null;
  icon?: string;
  /** What is forecast, when it is something else. */
  forecast?: string | null;
  cells: readonly WeatherCell[];
  wires?: WeatherWires;
  /** The clocks as they are read out are one sentence. Without a local time only the Zulu time stands there. */
  times?: { /** "about" or "plan", before the clocks. */ kind?: string; local?: { time: string; word: string } | null; zulu: string; note?: string | null; said: string } | null;
  /** The report as it was sent, and the ATIS: it stands in the report's place when there is none. */
  metar?: string | null;
  atis?: string | null;
  mode: 'brief' | 'metar';
  onMode: (mode: 'brief' | 'metar') => void;
  /** The words of the switch, and its press's id. */
  modes: { label: string; brief: string; metar: string; press: string };
  /** The age of a report that is too old; its values are muted then. */
  age?: string | null;
  /** Where the report is from, when it is not the airport's own. */
  source?: string | null;
  /** A danger the report tells of, as one line. It stands in the brief and beside the report as it was sent. */
  caution?: string | null;
  /** What the sim has otherwise than the report, as one line. */
  differs?: string | null;
  /** Makes the name a button that opens the list of what else is known, with a small arrow down. The list itself is drawn outside the block. */
  more?: { press: string; open: boolean; onPress: (from: HTMLElement) => void };
  /** Said when there is no report. What else is given is still shown. */
  none?: string | null;
  /** Over the name: an event at this airport. */
  event?: ReactNode;
  /** Keeps the place of an event, also while there is none: on the ground, where something can hang down to the block. */
  room?: boolean;
  columns?: 1 | 2;
}

/** A name of so many letters is a code. A longer one has lines of its own, and the weather stands under it. */
const CODE = 5;
/** With more letters than this the name and its weather take two lines or more in half a block of a narrow window. */
const MANY = 28;
/** The cells under the name; the others stand under the clocks. */
const FIRST = ['visibility', 'cloud'], kindOf = (cell: WeatherCell) => cell.key.slice(cell.key.lastIndexOf('.') + 1);

const Cell = ({ cell, then }: { cell: WeatherCell; then?: string }) => (
  <p className="wl-weather-block__cell" data-cell={kindOf(cell)} data-v={cell.wire ?? cell.key}>
    {cell.text !== null && <>
      {cell.icon && <span className="wl-weather-block__sign">{typeof cell.icon === 'string' ? <Icon name={cell.icon} size={18} /> : cell.icon}</span>}
      {cell.label && <span className="wl-said">{cell.label} </span>}
      <span className="wl-weather-block__words">{cell.text}{cell.muted && <span className="wl-weather-block__then">, {cell.muted}</span>}{cell.then && <span className="wl-weather-block__then" data-v={then}>, {cell.then}</span>}{cell.mark && <> <b>{cell.mark}</b></>}</span>
      {cell.was && <> <span className="wl-weather-block__was">{cell.was}</span></>}
    </>}
  </p>
);
/** Cells in fixed columns, the same at both airports. Where one is left out they close up. */
const Cells = ({ cells, whole, then }: { cells: readonly WeatherCell[]; whole: number; then?: string }) => (cells.length === 0 ? null
  : <div className="wl-weather-block__cells" data-closed={cells.length < whole || undefined}>{cells.map((c) => <Cell key={c.key} cell={c} then={then} />)}</div>);

/** One airport's weather, clocks, runway and ATIS: exactly what it is given, in words or as the report was sent. */
export function WeatherBlock({ name, word, icon, forecast, cells, wires, times, metar, atis, mode, onMode, modes, age, source, caution, differs, more, none, event, room, columns = 1 }: WeatherBlockProps) {
  const sent = metar || atis, raw = mode === 'metar' && !!sent, wind = cells.find((c) => kindOf(c) === 'wind');
  const first = cells.filter((c) => FIRST.includes(kindOf(c))), rest = cells.filter((c) => c !== wind && !first.includes(c)), long = name.length > CODE;
  const title = <><span className="wl-weather-block__name" data-long={long || undefined}>{name}</span>{word && `${long ? ' ' : ', '}${word}`}</>;
  return (
    <section className={`wl-weather-block${columns === 2 ? ` wl-weather-block--two${name.length + (word?.length ?? 0) > MANY ? ' wl-weather-block--many' : ''}` : ''}${!raw && rest.some((c) => c.was) ? ' wl-weather-block--was' : ''}`} data-old={!!age || undefined} data-raw={raw || undefined} data-room={room || undefined} aria-label={name}>
      {event && <div className="wl-weather-block__event">{event}</div>}
      {caution && <p className="wl-weather-block__caution" data-v={wires?.caution}><Icon name="wind" size={18} />{caution}</p>}
      <div className="wl-weather-block__head">
        {icon && <Icon name={icon} />}
        <h3 className="wl-weather-block__title">{more
          ? <button type="button" className="wl-weather-block__open" data-press={more.press} aria-haspopup="dialog" aria-expanded={more.open} onClick={(e) => more.onPress(e.currentTarget)}><span>{title}</span><Icon name="chevron-down" size={18} /></button>
          : title}</h3>
        {age && <span className="wl-weather-block__age">{age}</span>}
        {sent && (
          <Choice small label={modes.label} value={raw ? 'metar' : 'brief'} press={modes.press} onPick={(id) => onMode(id as 'brief' | 'metar')} options={[{ id: 'brief', text: modes.brief }, { id: 'metar', text: modes.metar }]} />
        )}
      </div>
      {times && (
        <div className="wl-weather-block__times">
          <span className="wl-said">{times.said}</span>
          <span className="wl-weather-block__clocks" aria-hidden="true">
            {times.kind && <span className="wl-weather-block__word">{times.kind}</span>}
            {times.local && <><b className="wl-weather-block__time" data-v={wires?.local}>{times.local.time}</b><span className="wl-weather-block__word">{times.local.word}</span></>}
            <b className="wl-weather-block__time" data-v={wires?.zulu}>{times.zulu}</b>{times.note && <span className="wl-weather-block__word" data-v={wires?.light}>{times.note}</span>}
          </span>
        </div>
      )}
      {!raw && forecast && <p className="wl-weather-block__later" data-v={wires?.then}>{forecast}</p>}
      <div className="wl-weather-block__report">
        {none && <p className="wl-weather-block__none">{none}</p>}
        {raw ? <p className="wl-weather-block__metar">{sent}</p> : <>
          {wind && <Cell cell={wind} />}
          <Cells cells={first} whole={2} then={wires?.then} />
        </>}
      </div>
      {!raw && rest.length > 0 && <div className="wl-weather-block__more"><Cells cells={rest} whole={3} /></div>}
      {differs && <p className="wl-weather-block__differs"><Icon name="info" size={18} />{differs}</p>}
      {source && <p className="wl-weather-block__source">{source}</p>}
    </section>
  );
}
