import { Button } from '../base/Button.tsx';

export interface ScorePart {
  id: string;
  name: string;
  /** "38" and "of 40"; null: it was left out, and `why` says so. */
  points: string | null;
  of: string;
  why?: string;
}
export interface ScorePartsProps {
  title: string;
  /** Left out where there is no score: the parts stand alone. */
  number?: { figure: string; of: string };
  /** From how many parts, and under which conditions. */
  notes?: readonly string[];
  /** The three columns, for who can't see them: part, points, and what is to say of it. */
  head: readonly [string, string, string];
  parts: readonly ScorePart[];
  /** How it is scored, one press away. */
  method: { text: string; press: string; onPress: () => void };
}

/** As many letters stand beside the longest name on a phone. */
const SHORT = 24;
/** The parts with their points. `beside`: quiet names under a ScoreBar, and a short reason of a part without points stands where its points would; a longer one goes under the name. */
export function ScoreRows({ label, head, parts, beside }: { label: string; head: ScorePartsProps['head']; parts: readonly ScorePart[]; beside?: boolean }) {
  return (
    <div className={beside ? 'wl-score-parts wl-score-parts--beside' : 'wl-score-parts'} role="table" aria-label={label}>
      <div className="wl-said" role="row">{head.map((text) => <span role="columnheader" key={text}>{text}</span>)}</div>
      {parts.map((p) => (
        <div className="wl-score-parts__part" role="row" key={p.id}>
          <span className="wl-score-parts__name" role="rowheader">{p.name}</span>
          {p.points !== null && <span role="cell" aria-colindex={2}><b>{p.points}</b> <span className="wl-score-parts__of">{p.of}</span></span>}
          {p.why && <span className="wl-score-parts__why" role="cell" aria-colindex={3} data-alone={(p.points === null && p.why.length <= SHORT) || undefined}>{p.why}</span>}
        </div>
      ))}
    </div>
  );
}

/** A score, its parts with their points, and how it is scored. */
export function ScoreParts({ title, number, notes = [], head, parts, method }: ScorePartsProps) {
  return (
    <section>
      <h3 className="wl-score-parts__title">{title}</h3>
      {number && <p><b className="wl-score-parts__number">{number.figure}</b> <span className="wl-score-parts__of">{number.of}</span></p>}
      {notes.map((text) => <p className="wl-score-parts__of" key={text}>{text}</p>)}
      <ScoreRows label={title} head={head} parts={parts} />
      <Button kind="link" press={method.press} onPress={method.onPress}>{method.text}</Button>
    </section>
  );
}
