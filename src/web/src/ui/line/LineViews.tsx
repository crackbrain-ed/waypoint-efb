import { Choice } from '../form/Choice.tsx';

/** How much of the line is in the picture: the part the flight is on, or all of it from one airport to the next. */
export const LineViews = ({ leg, words, onPick }: { leg: boolean; words: { label: string; phase: string; leg: string }; onPick: (leg: boolean) => void }) => (
  <Choice small label={words.label} value={leg ? 'leg' : 'phase'} press="line.whole" onPick={(id) => onPick(id === 'leg')} options={[{ id: 'phase', text: words.phase }, { id: 'leg', text: words.leg }]} />
);
