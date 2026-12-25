// The Logbook: the pilot.
import { postUnmute } from '../../answer.ts';
import type { MuteTopic } from '../../state.ts';
import type { PressRow } from '../rows.ts';

export const logbookYou = {
  'ins.unmute': { on: '"Turn on" at a muted note', does: 'tell it again', who: 'all', each: ({ topic }: { topic: MuteTopic }) => topic, send: ({ topic }: { topic: MuteTopic }) => postUnmute(topic), until: 'H6' },
} as const satisfies Record<string, PressRow>;
