import type { Snapshot } from '../state.ts';
import { Icon } from './Icon.tsx';

/** The flight's route in Navigraph Charts; null without one, with the switch off and after the flight. */
export const chartsOf = ({ flight, setup }: Snapshot): string | null =>
  (setup.chartsButton && flight && flight.status !== 'completed' ? flight.plan?.charts ?? null : null);

/** A plain link: it opens the browser of the PC, the phone or the tablet, and wayPoint opens nothing by itself. */
export function ChartsButton({ snapshot, small }: { snapshot: Snapshot; small?: boolean }) {
  const link = chartsOf(snapshot);
  return link && (
    <a className={`wp-button wp-button--ghost${small ? ' wp-button--sm' : ''}`} href={link} target="_blank" rel="noreferrer">
      <Icon name="external" /><span>Charts</span>
    </a>
  );
}
