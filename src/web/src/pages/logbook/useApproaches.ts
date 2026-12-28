// The approaches as the core has them.
import { useEffect, useRef } from 'react';
import type { ApproachesView } from '../../state.ts';
import { useRead } from './useRead.ts';

export function useApproaches(approaches: () => Promise<ApproachesView>, newest: string | undefined) {
  const { told: flown, failed, again } = useRead(approaches, newest);
  // Older flights are worked out a few at a time, so it is asked again until none is to go. One that gets nowhere is not asked for ever.
  const least = useRef(Infinity), toGo = flown?.band?.toGo ?? 0;
  useEffect(() => { least.current = Infinity; }, [approaches, newest]);
  useEffect(() => { if (toGo && toGo < least.current) { least.current = toGo; again(); } }, [flown]);
  return { flown, failed, again };
}
