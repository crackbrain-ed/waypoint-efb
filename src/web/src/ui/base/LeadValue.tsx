import { Reading, type ValueProps } from './Value.tsx';

/** The one large figure of a stage. `word`: a name or a route in its place, a size smaller. */
export function LeadValue({ word = false, ...value }: Omit<ValueProps, 'call' | 'next'> & { word?: boolean }) {
  return <Reading {...value} block="wl-lead-value" kind={word ? 'word' : undefined} />;
}
