import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { airportLine, airportNames, lookUpAirport, searchAirports, useAirportSearch, type AirportInfo } from '../airports.ts';
import type { TypedEnd } from '../startFields.ts';
import { AirportName, AirportSuggest, type Choice } from './AirportSuggest.tsx';
import { Icon } from './Icon.tsx';

const asCode = (text: string) => (/^[A-Za-z]{4}$/.test(text.trim()) ? text.trim().toUpperCase() : null);

/** The one choice a text names: by its code, by its IATA code or callsign, or because nothing else matches. */
function named(choices: Choice[], text: string): Choice | null {
  const said = text.trim().toUpperCase();
  const byCode = choices.filter((c) => c.code === said);
  const other = choices.filter((c) => c.other?.toUpperCase() === said);
  return byCode.length > 0 ? (byCode.length === 1 ? byCode[0] : null) : other.length === 1 ? other[0] : choices.length === 1 ? choices[0] : null;
}

/**
 * One end of the route, typed on the pass. Its value is an airport of the directory, or with `flights` the flight picked.
 * It is set by a pick from the list, by Enter, or by leaving the field with a text that names one. While the pilot types,
 * the text stands with the parent and the value waits: Escape brings it back. A whole code counts as soon as it is typed.
 */
export function AirportField({ id, label, value, typing, write, set, flights, note, empty, restore, problem, aside, missing, find = searchAirports, lookUp = lookUpAirport }: {
  id: string; label: string;
  /** The code, or '' for none. */
  value: string;
  /** What is being typed; null shows the value. */
  typing: TypedEnd | null;
  write: (next: TypedEnd | null) => void;
  /** Takes a code; '' clears. */
  set: (code: string) => void;
  /** The flights that match the text, in place of the directory; what is said of them, and what when there are none. */
  flights?: { choices: Choice[]; words: string; none: string | null };
  /** Where the value comes from, in words; said under the airport's name. */
  note?: string | null;
  /** Said while there is no value. */
  empty?: string | null;
  /** The way back to the airport wayPoint suggests. */
  restore?: { words: string; title: string; onPress: () => void } | null;
  /** What is wrong with the value itself. */
  problem?: string | null;
  /** Said beside the label. */
  aside?: string | null;
  /** The one thing Dispatch waits for. */
  missing?: boolean;
  find?: (q: string) => Promise<AirportInfo[]>;
  lookUp?: (code: string) => Promise<AirportInfo | null>;
}) {
  const [active, setActive] = useState(0);
  const [shut, setShut] = useState(true);
  const [wrong, setWrong] = useState<{ text: string; words: string } | null>(null);
  const box = useRef<HTMLInputElement>(null);
  const entered = useRef(false);
  const text = typing?.text ?? '';
  // An answer about a text counts only while the field still says it.
  const now = useRef<string | null>(null);
  now.current = typing?.text ?? null;
  useEffect(() => () => { now.current = null; }, []);

  // Once something is taken the next letter replaces it, as when the field is entered.
  const taken = !typing;
  useEffect(() => { if (taken && document.activeElement === box.current) box.current?.select(); }, [taken, value]);

  const search = useAirportSearch(flights ? '' : text, find);
  const pick = (a: AirportInfo) => {
    airportNames.put(a);
    set(a.icao);
  };
  const ofAirports = (list: AirportInfo[]): Choice[] => list.map((a) => ({
    key: a.icao, code: a.icao, name: airportLine(a) ?? a.country, other: a.iata, aside: a.iata ? { words: a.iata, label: `IATA ${a.iata}` } : null, pick: () => pick(a),
  }));
  const choices = flights ? (text.trim() ? flights.choices : []) : ofAirports(search.list);
  // The list of a text before is still shown while the next one is looked for, but Enter never takes from it.
  const settled = !!flights || search.at === 'found';
  const listed = shut ? [] : choices;

  const type = (next: string) => {
    setActive(0);
    setWrong(null);
    setShut(next === '');
    if (next === '') {
      write(null);
      set('');
      return;
    }
    const code = flights ? null : asCode(next);
    const held = code ? airportNames.held(code) : null;
    write({ text: next, code: held ? code : null });
    now.current = next;
    if (code && held === undefined) lookUp(code).then((found) => { if (found && now.current === next) write({ text: next, code }); }, () => {});
  };
  const unknown = (said: string) => (asCode(said) ? `wayPoint doesn't know ${asCode(said)}.` : `No airport matches “${said}”.`);
  const silent = "No airport names: wayPoint isn't answering.";
  /** The field is left, or Enter pressed: what the text names is taken, anything else is said. */
  const commit = async () => {
    setShut(true);
    if (!typing) return;
    const said = text.trim();
    if (!said) return write(null);
    if (typing.code) return set(typing.code);
    if (flights) return named(choices, said)?.pick();
    const still = () => now.current === text;
    try {
      const code = asCode(said);
      const found = code ? airportNames.held(code) ?? await lookUp(code) : null;
      if (!still()) return;
      if (found) return pick(found);
      const list = settled ? search.list : await find(said);
      if (!still()) return;
      const one = said.length > 1 ? named(ofAirports(list), said) : null;
      if (one) one.pick();
      else setWrong({ text, words: list.length > 0 ? 'Pick one from the list.' : unknown(said) });
    } catch {
      if (still()) setWrong({ text, words: silent });
    }
  };
  const keys = (event: KeyboardEvent) => {
    const { key } = event;
    if (key === 'Enter') {
      event.preventDefault();
      // What is typed whole wins over the first row; a row reached with the arrows wins over both.
      const row = !settled ? undefined : active > 0 ? listed[active] : typing?.code ? undefined : named(listed, text) ?? listed[0];
      if (row) {
        setShut(true);
        row.pick();
      } else void commit();
    } else if (key === 'ArrowDown' || key === 'ArrowUp') {
      if (choices.length === 0) return;
      event.preventDefault();
      if (shut) setShut(false);
      else setActive((active + (key === 'ArrowDown' ? 1 : -1) + choices.length) % choices.length);
    } else if (key === 'Escape' && typing) {
      // First the list, then what was typed: the airport before it is back.
      event.preventDefault();
      if (!shut) setShut(true);
      else write(null);
    }
  };
  const none = !typing || typing.code ? null
    : flights ? (choices.length === 0 ? flights.none : null)
      : search.at === 'noAnswer' ? silent : search.at === 'found' && search.list.length === 0 ? unknown(text.trim()) : null;
  const told = none ?? (typing && wrong?.text === text ? wrong.words : null) ?? problem ?? null;
  const drop = () => {
    type('');
    box.current?.focus();
  };
  return (
    <div className="wp-airport-field" data-invalid={told ? '' : undefined} data-missing={missing && !told ? '' : undefined}>
      <label className="wp-airport-field__label" htmlFor={id}>{label}{aside && <> · {aside}</>}</label>
      <div className="wp-airport-box">
        <div className="wp-airport-field__box">
          <input ref={box} id={id} type="text" value={typing ? text : value} autoComplete="off" autoCorrect="off" autoCapitalize="off" spellCheck={false}
            data-code={!typing && value ? '' : undefined} placeholder={flights ? 'City, code or callsign' : 'Code, city or airport'}
            role="combobox" aria-autocomplete="list" aria-expanded={listed.length > 0} aria-controls={`${id}-list`}
            aria-activedescendant={listed[active] ? `${id}-list-${active}` : undefined}
            aria-describedby={`${id}-note`} aria-invalid={told ? true : undefined}
            onChange={(e) => type(e.target.value)} onKeyDown={keys} onBlur={() => void commit()}
            // The field is entered with its value marked, so typing replaces it. A press would unmark it again.
            onFocus={(e) => { entered.current = true; e.target.select(); }}
            onClick={(e) => {
              if (entered.current) e.currentTarget.select();
              entered.current = false;
              if (typing) setShut(false);
            }} />
          {(typing || value !== '') && (
            <button type="button" className="wp-airport-field__clear" aria-label={`Clear ${label}`} onMouseDown={(e) => e.preventDefault()} onClick={drop}>
              <Icon name="x" />
            </button>
          )}
        </div>
        <AirportSuggest id={`${id}-list`} choices={listed} active={active} label={flights ? `${label}: flights` : `${label}: airports`} />
      </div>
      <p className="wp-airport-field__note" id={`${id}-note`} role={told ? 'alert' : undefined}>
        {told ? <span><Icon name="needs-you" />{told}</span>
          : value ? <><AirportName code={value} />{note && !restore && <span>{note}</span>}</>
            : typing ? flights && <span>{flights.words}</span>
              : empty ? <span>{empty}</span> : null}
        {restore && <button type="button" aria-label={restore.title} title={restore.title} onClick={restore.onPress}>{restore.words}</button>}
      </p>
    </div>
  );
}
