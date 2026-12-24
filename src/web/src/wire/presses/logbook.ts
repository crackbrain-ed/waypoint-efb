// The presses of the Logbook: the goals, the notes, the history.
import {
  getApproaches, getInsights, postBringIn, postDropHistory, postGoals, postHistoryRead, postRemoveHistory, postUnmute,
} from '../../answer.ts';
import type { GoalChoice, MuteTopic } from '../../state.ts';
import type { PressRow } from '../rows.ts';

export const logbook = {
  'ins.goals.save': { on: 'Goal sheet: Save, "Use wayPoint\'s pick"', does: 'save the goals', who: 'all', kind: 'choice', send: ({ goals, version }: { goals: GoalChoice[]; version: string }) => postGoals(goals, version), until: 'H3' },
  'ins.unmute': { on: '"Turn on" at a muted note', does: 'tell it again', who: 'all', each: ({ topic }: { topic: MuteTopic }) => topic, send: ({ topic }: { topic: MuteTopic }) => postUnmute(topic), until: 'H6' },
  'app.again': { on: '"Try again" at the approaches', does: 'read them again', who: 'all', send: () => getApproaches(), until: 'H5' },
  'log.again': { on: '"Try again" at the flights', does: 'read them again', who: 'all', send: () => getInsights(), until: 'F2' },
  'hist.read': { on: '"See what" the network has', does: "read the network's history", who: 'all', works: 'act.history', send: () => postHistoryRead(), until: 'F2' },
  'hist.bring': { on: '"Bring in" the history, "Bring in again"', does: 'bring in the preview that was shown', who: 'all', works: 'act.backup', send: ({ preview }: { preview: string }) => postBringIn(preview), until: 'F2' },
  'hist.drop': { on: '"Not now"', does: 'put the preview away', who: 'all', send: () => postDropHistory(), until: 'F2' },
  'hist.remove': { on: '"Remove the imported history" in its dialog', does: 'remove it', who: 'all', send: () => postRemoveHistory(), until: 'F2' },
  'ap.turn': { on: 'The globe: drag, arrow keys, plus, minus', does: 'turn the globe, or choose an airport', who: 'all', until: 'H8' },
} as const satisfies Record<string, PressRow>;
