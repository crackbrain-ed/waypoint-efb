// The Logbook: the approaches in depth.
import type { ValueRow } from '../rows.ts';

export const logbookApproach = {
  'app.how': { shows: 'How it is measured', reads: ['insights.method'], shape: ['insights.measure', 'InsightsApproach.approachMeasure'], missing: 'never', pace: 'open', until: 'H5' },
  'app.height': { shows: 'The height lane', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open', until: 'H5' },
  'app.speed': { shows: 'The speed lane', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open', until: 'H5' },
  'app.config': { shows: 'Flaps and gear along the approach', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open', until: 'H5' },
  'app.reads': { shows: 'What the approaches show', reads: ['approaches.flown'], shape: ['approaches.settled', 'stage/insights/approach.ts'], missing: { says: 'Too little was recorded to say.' }, pace: 'open', until: 'H5' },
  'app.gates': { shows: 'The gates of the last 20', reads: ['insights.logbook', 'insights.stable'], shape: ['approaches.gatesText'], missing: { says: 'Too little was recorded to say.' }, pace: 'open', until: 'H5' },
} as const satisfies Record<string, ValueRow>;
