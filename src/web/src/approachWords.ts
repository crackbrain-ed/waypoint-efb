// The words of the approach's four lanes. How they are drawn stands in ui/lib/approach.ts.
import { noPath, pathWords, REASON_WORDS } from './score.ts';
import type { Debrief, Reason } from './state.ts';
import { drawApproach, type ApproachWords } from './ui/lib/approach.ts';
import { formatNumber } from './viewModel.ts';

export const approachWords: ApproachWords<Reason, Debrief> = {
  label: 'The approach from 10 nautical miles to the touchdown in four lanes: path, speed, sink rate and configuration, with the gates.',
  lanes: { path: 'Path', speed: 'Speed', sink: 'Sink rate', configuration: 'Configuration' },
  number: formatNumber,
  ft: (n) => `${n} ft`, kt: (n) => `${n} kt`, fpm: (n) => `${n} ft/min`, nm: (n) => `${n} nm`,
  touchdown: 'Touchdown', atTouchdown: 'at touchdown',
  flaps: (position) => `Flaps position ${position}`,
  trend: { steady: 'steady', notSteady: 'not steady', slowing: 'still slowing', speeding: 'speeding up' },
  path: pathWords, noPath,
  cantTell: (reason) => `Can't tell: ${REASON_WORDS[reason ?? 'notRecorded']}`,
  cantTellOf: (what, reason) => `Can't tell the ${what}: ${REASON_WORDS[reason]}`,
};

export const approachChart = (d: Debrief) => drawApproach(d, approachWords);
