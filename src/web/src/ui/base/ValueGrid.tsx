import { Children, isValidElement, type ReactNode } from 'react';
import { LeadValue } from './LeadValue.tsx';
import { isDrawn, Value, type ValueProps } from './Value.tsx';

/** From this many small values on they stand in rows of three beside the large one, else in one row with it. */
const ROWS_FROM = 4;

/** Two units with more letters than this do not fit a phone's three columns. */
const LONG_UNIT = 9;
const long = (one: ReactNode) => isValidElement<ValueProps>(one) && (one.props.unit?.length ?? 0) > LONG_UNIT;

/** What takes a place: not nothing, and no value without a figure and a sign, which draws nothing. */
const drawn = (node: ReactNode) => Children.toArray(node).filter((one) => !isValidElement<ValueProps>(one) || (one.type !== Value && one.type !== LeadValue) || isDrawn(one.props));

/**
 * The large value and up to seven small ones, all on common lines. One that is not drawn takes no place, so give the values themselves, not a component around them. `under` has a row of
 * its own below them, for the frequency where the window is narrow; whoever gives it decides when.
 */
export function ValueGrid({ lead, children, under }: { lead?: ReactNode; children?: ReactNode; under?: ReactNode }) {
  const [large] = drawn(lead), small = drawn(children), below = drawn(under), rows = small.length >= ROWS_FROM, two = small.filter(long).length > 1;
  return (
    <ul className={`wl-value-grid${rows ? '' : ' wl-value-grid--row'}${large ? '' : ' wl-value-grid--plain'}${two ? ' wl-value-grid--two' : ''}`}>
      {large && <li className="wl-value-grid__item wl-value-grid__lead">{large}</li>}
      {small.map((value, i) => <li className="wl-value-grid__item" key={isValidElement(value) ? value.key : i}>{value}</li>)}
      {below.length > 0 && <li className="wl-value-grid__item wl-value-grid__under">{below}</li>}
    </ul>
  );
}
