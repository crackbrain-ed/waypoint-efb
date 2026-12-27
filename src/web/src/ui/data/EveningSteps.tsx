import { ChartKey } from './Chart.tsx';

export interface EveningStep {
  id: string;
  name: string;
  /** On a line of its own under the name: what is inside of it, or why it can't be told. */
  under?: string;
  /** "9 min", or that it can't be told. */
  figure: string;
  /** Beside the figure: ", the middle 8". */
  beside?: string;
  /** From 0 to 1, on one scale for all of them. Without a bar the step can't be told. */
  bar?: number;
  /** The middle on the same scale. */
  mark?: number;
}
export interface EveningStepsProps {
  /** What the rows are, for who can't see them. */
  label: string;
  rows: readonly EveningStep[];
  /** What the mark is, in the key: "the middle". */
  sign: string;
  /** Which evenings the middles are of. */
  note?: string | null;
}

const share = (at: number) => `${+(at * 100).toFixed(2)}%`;
/** The steps of one evening as rows, each with its bar and, where there is one, the mark of the evenings before it. */
export function EveningSteps({ label, rows, sign, note }: EveningStepsProps) {
  return (
    <div className="wl-evening-steps">
      <ul aria-label={label}>
        {rows.map(({ id, name, under, figure, beside, bar, mark }) => (
          <li className="wl-evening-steps__row" key={id}>
            <span>{name}</span> <span><b>{figure}</b>{beside && <span className="wl-evening-steps__middle">{beside}</span>}</span>{under && <> <span className="wl-evening-steps__under">{under}</span></>}
            {bar !== undefined && (
              <span className="wl-evening-steps__scale" aria-hidden="true">
                {bar > 0 && <span className="wl-evening-steps__bar" style={{ width: share(bar) }} />}
                {mark !== undefined && <span className="wl-evening-steps__mark" style={{ left: share(mark) }} />}
              </span>
            )}
          </li>
        ))}
      </ul>
      {rows.some((r) => r.mark !== undefined) && <ChartKey signs={[{ kind: { drawn: <path className="wl-evening-steps__sign" d="M12 0V16" />, air: 10 }, text: sign }]} />}
      {note && <p className="wl-evening-steps__note">{note}</p>}
    </div>
  );
}
