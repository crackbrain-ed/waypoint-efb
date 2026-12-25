import { useRef } from 'react';

/** The former object as long as the values are the same. */
export function useSame<D>(data: D): D {
  const kept = useRef(data);
  if (kept.current !== data && JSON.stringify(kept.current) !== JSON.stringify(data)) kept.current = data;
  return kept.current;
}
