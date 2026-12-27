import { useId } from 'react';
import { shareOf } from '../lib/chart.ts';
import { ScoreRows, type ScorePart } from './ScoreParts.tsx';

export interface ScoreBarPart extends ScorePart {
  /** How many points it can give: as wide is its piece of the bar. */
  max: number;
  /** Null: it was not measured. Its piece stays empty and `why` says the reason. */
  got: number | null;
}
export interface ScoreBarProps {
  /** Left out where there is no score; then `none` stands there, and no bar. 'above': the heading over it says the number. */
  number?: { figure: string; of: string } | 'above';
  none: string;
  /** The parts, for who can't see the bar. */
  label: string;
  /** The three columns of the parts: part, points, and what is to say of it. */
  head: readonly [string, string, string];
  parts: readonly ScoreBarPart[];
  /** The parts are a list to press, one open at a time with what is to say of it. A part that was not measured says why always. */
  pick?: { value: string | null; press: string; onPick: (id: string | null) => void };
}

/** The parts as presses. */
function Pressed({ label, parts, pick: { value, press, onPick } }: Pick<ScoreBarProps, 'label' | 'parts'> & { pick: NonNullable<ScoreBarProps['pick']> }) {
  const id = useId();
  return (
    <ul className="wl-score-bar__parts" aria-label={label}>
      {parts.map((p) => {
        const opens = p.got !== null && !!p.why, open = !opens || value === p.id, text = `${id}${p.id}`;
        const line = <><span>{p.name}</span>{p.points !== null && <b>{p.points} {p.of}</b>}</>;
        return (
          <li className="wl-score-bar__item" key={p.id}>
            {opens ? <button type="button" className="wl-score-bar__line" aria-expanded={open} aria-controls={open ? text : undefined} data-press={press} value={p.id} onClick={() => onPick(open ? null : p.id)}>{line}</button> : <div className="wl-score-bar__line">{line}</div>}
            {open && p.why && <p className="wl-score-bar__why" id={text}>{p.why}</p>}
          </li>
        );
      })}
    </ul>
  );
}

/** A score as a number and one straight bar cut into its parts, with the points of each under it. */
export function ScoreBar({ number, none, label, head, parts, pick }: ScoreBarProps) {
  return (
    <div className="wl-score-bar">
      {number === 'above' ? null : number ? <p><b className="wl-score-bar__number">{number.figure}</b> <span className="wl-score-bar__of">{number.of}</span></p> : <p className="wl-score-bar__none">{none}</p>}
      {number && (
        <div className="wl-score-bar__bar" aria-hidden="true">
          {parts.map((p) => (
            <span className="wl-score-bar__part" data-none={p.got === null} style={{ flexGrow: p.max, flexBasis: 0 }} key={p.id}>
              {p.got !== null && <span className="wl-score-bar__got" style={{ width: `${+(shareOf(p.got, { from: 0, to: p.max }) * 100).toFixed(2)}%` }} />}
            </span>
          ))}
        </div>
      )}
      {pick ? <Pressed label={label} parts={parts} pick={pick} /> : <ScoreRows label={label} head={head} parts={parts} beside />}
    </div>
  );
}
