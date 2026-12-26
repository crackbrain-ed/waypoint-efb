// The Logbook: the pilot.
import { postUnmute } from '../../answer.ts';
import type { MuteTopic } from '../../state.ts';
import type { PressRow } from '../rows.ts';

export const logbookYou = {
  'ins.unmute': { on: '"Turn on" at a muted note', does: 'tell it again', who: 'all', each: ({ topic }: { topic: MuteTopic }) => topic, send: ({ topic }: { topic: MuteTopic }) => postUnmute(topic) },
  'you.how': { on: 'A figure at the top of You', does: 'say where it comes from', who: 'all' },
  'you.landing': { on: 'A landing in "Every landing"', does: 'choose it; a second press opens its debrief, which reads itself', who: 'all' },
  'you.firsts': { on: '"Show all" under the milestones', does: 'show all of them', who: 'all' },
  'you.day': { on: 'A day in "When you flew"', does: 'say what was flown on it, under the grid', who: 'all' },
  'you.score': { on: 'A flight in "Your scores"', does: 'choose it; a second press opens its debrief, which reads itself', who: 'all' },
} as const satisfies Record<string, PressRow>;
