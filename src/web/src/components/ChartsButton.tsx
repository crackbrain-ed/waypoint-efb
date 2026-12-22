import type { Snapshot } from '../state.ts';
import { Icon } from './Icon.tsx';
import { PcLink } from './OnThePc.tsx';

/** The flight's route in Navigraph Charts; null without one, with the switch off and after the flight. */
export const chartsOf = ({ flight, setup }: Snapshot): string | null =>
  (setup.chartsButton && flight && flight.status !== 'completed' ? flight.plan?.charts ?? null : null);

/** A plain link: it opens the browser of the PC, the phone or the tablet, and wayPoint opens nothing by itself. In the sim's tablet it is a press that opens the PC's. */
export function ChartsButton({ snapshot, small }: { snapshot: Snapshot; small?: boolean }) {
  const link = chartsOf(snapshot);
  if (__TABLET__) return link && <PcLink page={['charts', snapshot.flight!.id]} className={`wp-button wp-button--ghost${small ? ' wp-button--sm' : ''}`}><Icon name="external" /><span>Charts</span></PcLink>;
  return link && (
    <a className={`wp-button wp-button--ghost${small ? ' wp-button--sm' : ''}`} href={link} target="_blank" rel="noreferrer">
      <Icon name="external" /><span>Charts</span>
    </a>
  );
}
