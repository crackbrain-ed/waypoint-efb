import { useState } from 'react';

/** One place of the number. It holds what it showed before, so the old digit can fold away as the new one opens. */
function Place({ sign, before, still }: { sign: string; before: string | null; still: boolean }) {
  const [seen, setSeen] = useState({ sign, was: still ? null : before });
  // Changed since the last drawing: the only moment anything here moves. An old reading keeps no movement to finish.
  if (seen.sign !== sign) setSeen({ sign, was: still ? null : seen.sign });
  else if (still && seen.was !== null) setSeen({ sign, was: null });
  if (seen.was === null) return <span className="ol-flip__place">{sign}</span>;
  return (
    <span className="ol-flip__place">
      <span className="ol-flip__was" key={`was ${seen.was} ${sign}`}>{seen.was}</span>
      <span className="ol-flip__now" key={`now ${seen.was} ${sign}`}>{sign}</span>
    </span>
  );
}

/**
 * A number that counts like a departure board: a digit that changed flips once, the others stand. The movement is the
 * style sheet's (flight.css) and ends by itself; nothing here keeps time. `still`: the reading is old, nothing flips.
 * Its words are the picture's label.
 */
export function FlipNumber({ text, still }: { text: string; still: boolean }) {
  // The number the page opened with is there at once; a place it grows by later, again or for the first time, flips in from nothing.
  const [seen, setSeen] = useState({ length: text.length, opening: true });
  if (seen.length !== text.length) setSeen({ length: text.length, opening: false });
  const signs = [...text];
  return (
    <b className="ol-flip">
      {signs.map((sign, i) => {
        const place = signs.length - i;
        return <Place sign={sign} before={seen.opening ? null : ''} still={still} key={place} />;
      })}
    </b>
  );
}
