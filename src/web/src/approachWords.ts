// The words of the approach's four lanes. How they are drawn stands in ui/lib/approach.ts.
import { noPath, pathWords, REASON_WORDS } from './score.ts';
import type { Debrief, Reason } from './state.ts';
import { type ApproachWords } from './ui/lib/approach.ts';
import { formatNumber } from './wire/format.ts';

export const approachWords: ApproachWords<Reason, Debrief> = {
  label: 'The approach from 10 NM to the touchdown: path, speed, sink rate and configuration, with the gates.',
  lanes: { path: 'Path', speed: 'Speed', sink: 'Sink rate', configuration: 'Configuration' },
  number: formatNumber,
  ft: (n) => `${n} ft`, kt: (n) => `${n} kt`, fpm: (n) => `${n} ft/min`, nm: (n) => `${n} NM`,
  touchdown: 'Touchdown', atTouchdown: 'at touchdown',
  flaps: (position) => `Flaps position ${position}`,
  trend: { steady: 'steady', notSteady: 'not steady', slowing: 'still slowing', speeding: 'speeding up' },
  path: pathWords, noPath,
  cantTell: (reason) => `Not known: ${REASON_WORDS[reason ?? 'notRecorded']}`,
  cantTellOf: (what, reason) => `${{ flaps: 'Flaps', gear: 'Gear' }[what]} not known: ${REASON_WORDS[reason]}`,
};

