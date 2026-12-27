import { Reading, type ValueProps } from './Value.tsx';

/** The one large figure of a stage. `word`: a name or a route in its place, a size smaller. `wraps`: the words beside the figure go on in another line where they have no room. */
export function LeadValue({ word = false, wraps = false, ...value }: Omit<ValueProps, 'call' | 'next'> & { word?: boolean; wraps?: boolean }) {
  return <Reading {...value} block="wl-lead-value" kind={word ? 'word' : wraps ? 'wraps' : undefined} />;
}
