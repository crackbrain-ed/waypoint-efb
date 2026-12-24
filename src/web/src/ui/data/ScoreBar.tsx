import { shareOf } from '../lib/chart.ts';
import { ScoreRows, type ScorePart } from './ScoreParts.tsx';

export interface ScoreBarPart extends ScorePart {
  /** How many points it can give: as wide is its piece of the bar. */
  max: number;
  /** Null: it was not measured. Its piece stays empty and `why` says the reason. */
  got: number | null;
}
export interface ScoreBarProps {
  /** Left out where there is no score; then `none` stands there, and no bar. */
  number?: { figure: string; of: string };
  none: string;
  /** The parts, for who can't see the bar. */
  label: string;
  /** The three columns of the parts: part, points, and what is to say of it. */
  head: readonly [string, string, string];
  parts: readonly ScoreBarPart[];
}

/** A score as a number and one straight bar cut into its parts, with the points of each under it. */
export function ScoreBar({ number, none, label, head, parts }: ScoreBarProps) {
  return (
    <div className="wl-score-bar">
      {number ? <p><b className="wl-score-bar__number">{number.figure}</b> <span className="wl-score-bar__of">{number.of}</span></p> : <p className="wl-score-bar__none">{none}</p>}
      {number && (
        <div className="wl-score-bar__bar" aria-hidden="true">
          {parts.map((p) => (
            <span className="wl-score-bar__part" data-none={p.got === null} style={{ flexGrow: p.max, flexBasis: 0 }} key={p.id}>
              {p.got !== null && <span className="wl-score-bar__got" style={{ width: `${+(shareOf(p.got, { from: 0, to: p.max }) * 100).toFixed(2)}%` }} />}
            </span>
          ))}
        </div>
      )}
      <ScoreRows label={label} head={head} parts={parts} beside />
    </div>
  );
}
