import type { ReactNode } from 'react';
import { shareOf } from '../lib/chart.ts';

export interface FormTapeProps {
  /** "Touchdown". */
  name: string;
  /** "Steadier". Left out where there is nothing to say yet. */
  word?: string;
  /** The word is no praise: it is muted, never amber or red. */
  quiet?: boolean;
  /** The middle of the first ten flights; left out below twenty flights. */
  first?: number;
  /** The middle of the last ten; null where it was not recorded: then there is no tape. */
  last: number | null;
  aim: { from: number; to: number };
  /** The two ends of the tape. Where less is better it may run from high to low. */
  scale: { from: number; to: number };
  /** What the tape shows, in a sentence. */
  said: string;
  /** The figures under the tape: "Typically 1.27 G, was 1.36". */
  children: ReactNode;
}

/** So close on the tape the two would lie on each other: then the ring of the first ten goes around the last ten. */
const NEAR = 0.03;
const pc = (share: number) => `${+(share * 100).toFixed(2)}%`;

/** Your first ten and your last ten flights against the aim, on one tape. The key stands once over all of them. */
export function FormTape({ name, word, quiet, first, last, aim, scale, said, children }: FormTapeProps) {
  const at = (value: number) => shareOf(value, scale);
  /** From one place on the tape to another, whichever is further left. */
  const between = (a: number, b: number) => ({ left: pc(Math.min(at(a), at(b))), width: pc(Math.abs(at(a) - at(b))) });
  return (
    <div className="wl-form-tape">
      <span className="wl-form-tape__name">{name}</span>
      {word && <span className="wl-form-tape__word" data-quiet={quiet || undefined}>{word}</span>}
      {last !== null && (
        <div className="wl-form-tape__tape" role="img" aria-label={said}>
          <span className="wl-form-tape__aim" style={between(aim.from, aim.to)} />
          {first !== undefined && <span className="wl-form-tape__way" style={between(first, last)} />}
          {first !== undefined && <span className="wl-form-tape__point" data-around={(last !== null && Math.abs(at(first) - at(last)) < NEAR) || undefined} style={{ left: pc(at(first)) }} />}
          <span className="wl-form-tape__point wl-form-tape__point--last" style={{ left: pc(at(last)) }} />
        </div>
      )}
      <p className="wl-form-tape__figures">{children}</p>
    </div>
  );
}
