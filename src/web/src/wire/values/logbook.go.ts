// The Logbook, its first tab: before the next flight, and where to fly.
import type { ValueRow } from '../rows.ts';

export const logbookGo = {
  'ins.go.sub': { shows: 'How often the pilot landed where the next flight goes, else its name; without one, where the pilot stands', reads: ['insights.before', 'insights.flyNext', 'airports.name'], shape: ['stage/insights/go.ts'], missing: { says: 'why it can\'t be told where the pilot stands' }, pace: 'open' },
  'ins.go.before': { shows: "What the pilot's flights say of the one that is planned, and the goals", reads: ['insights.before', 'insights.goals'], shape: ['stage/insights/go.ts', 'stage/insights/focus.ts'], missing: { says: 'First time for you.' }, pace: 'open' },
  'ins.go.waits': { shows: 'Which flights there are still being worked out', reads: ['insights.before'], shape: ['stage/insights/go.ts'], missing: 'hide', pace: 'open' },
  'ins.go.next': { shows: 'Up to three flights to think about, each with its reason', reads: ['insights.flyNext'], shape: ['stage/insights/go.ts'], missing: { says: 'Your flights have no other airport that wayPoint knows.' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
