// The Logbook: the approaches in depth.
import type { ValueRow } from '../rows.ts';

export const logbookApproach = {
  'app.how': { shows: 'How it is measured', reads: ['insights.method'], shape: ['insights.measure', 'stage/insights/approach.ts'], missing: 'never', pace: 'open' },
  'app.height': { shows: 'The height lane', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open' },
  'app.speed': { shows: 'The speed lane', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open' },
  'app.config': { shows: 'Flaps and gear along the approach', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open' },
  'app.reads': { shows: 'What the approaches show', reads: ['approaches.flown'], shape: ['approaches.settled', 'stage/insights/approach.ts'], missing: { says: 'Too little was recorded to say.' }, pace: 'open' },
  'app.gates': { shows: 'The gates of the last 20 with one type, and what was out at them', reads: ['insights.answers', 'insights.stable'], page: 'the page of its question', shape: ['approaches.gatesText', 'stage/insights/approach.ts'], missing: { says: 'Too little was recorded to say.' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
