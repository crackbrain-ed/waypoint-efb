// The line of a stage as the page draws it: its times and states in words, and the whole of it as sentences for who can't see it.
import { formatNumber, formatTime } from '../wire/format.ts';
import type { StageHead } from './head.ts';
import type { LineModel, LineNode, LineStretch } from './linePlace.ts';

/** The words of the looks. The line has none of its own. */
export const lineWords = {
  states: { ahead: 'to come', at: 'here', done: 'done', working: 'at work', turn: 'your turn', failed: 'failed', skipped: 'skipped' },
  stretches: { flownOffline: 'offline', aheadNoAtc: 'No ATC seen online', turbulence: 'turbulence', storms: 'storms' },
  likely: 'likely',
} as const;

/** The two stops a place lies between. */
function beside(nodes: LineNode[], at: number): [string, string] | null {
  const behind = nodes.filter((n) => n.at <= at).at(-1), ahead = nodes.find((n) => n.at > at);
  return behind && ahead ? [behind.label, ahead.label] : null;
}

/** What is said of a stretch. One that claims nothing has nothing to say. */
function stretchSaid(nodes: LineNode[], { from, to, label }: LineStretch): string[] {
  if (!label) return [];
  const [a] = beside(nodes, from) ?? [], [, b] = beside(nodes, to) ?? [], what = label[0].toUpperCase() + label.slice(1);
  return [a && b ? `${what} between ${a} and ${b}` : what];
}

export interface StagePicture { model: Omit<LineModel, 'nodes'> & { words: typeof lineWords; nodes: (Omit<LineNode, 'time'> & { time: string | null })[] }; label: string; list: string[] }

export function pictureOf(line: LineModel, head: StageHead, toGoNm: number | null): StagePicture {
  const { aircraft, nodes, stretches, marks, winds } = line, between = beside(nodes, aircraft.at);
  const way = head.from && head.to ? `The flight from ${head.from} to ${head.to} as one line` : 'The flight as one line';
  return {
    model: { ...line, words: lineWords, nodes: nodes.map((n) => ({ ...n, time: n.time && formatTime(n.time.at) })) },
    label: aircraft.placed && toGoNm !== null ? `${way}, ${formatNumber(toGoNm)} nm to go` : way,
    list: [
      ...(!aircraft.placed ? ["The aircraft can't be placed on the line now"] : between ? [`The aircraft is between ${between[0]} and ${between[1]}`] : []),
      ...stretches.flatMap((s) => stretchSaid(nodes, s)),
      ...marks.filter((m) => m.label).map((m) => `${m.label}, on the plan`), ...new Set(winds.map((w) => w.label)),
    ],
  };
}
