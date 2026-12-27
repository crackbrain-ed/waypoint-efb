// The approaches as the core has them.
import type { ApproachesView } from '../../state.ts';
import { useRead } from './useRead.ts';

export function useApproaches(approaches: () => Promise<ApproachesView>, newest: string | undefined) {
  const { told: flown, failed, again } = useRead(approaches, newest);
  return { flown, failed, again };
}
