// The line of a stage as the page draws it: its times and states in words, and the whole of it as sentences for who can't see it.
import { formatNumber, formatTime } from '../wire/format.ts';
import { forked, forkSaid } from './fork.ts';
import type { StageHead } from './head.ts';
import type { LineMark, LineModel, LineNode, LineStretch } from './linePlace.ts';

/** The words of the looks. The line has none of its own. */
export const lineWords = {
  states: { ahead: 'to come', at: 'here', done: 'done', working: 'at work', turn: 'your turn', failed: 'failed', skipped: 'skipped' },
  stretches: { flownOffline: 'offline', turbulence: 'turbulence', storms: 'thunderstorms' },
  likely: 'likely',
} as const;

/** The two stops a place lies between. */
function beside(nodes: LineNode[], at: number): [string, string] | null {
  const behind = nodes.filter((n) => n.at <= at).at(-1), ahead = nodes.find((n) => n.at > at);
  return behind && ahead ? [behind.label, ahead.label] : null;
}

/** The dots of a part without ATC have no word on the line: who can't see them is told. */
const NO_ATC = 'No ATC online';
/** What is said of a stretch. One that claims nothing has nothing to say. */
function stretchSaid(nodes: LineNode[], { from, to, kind, label }: LineStretch): string[] {
  const said = label ?? (kind === 'aheadNoAtc' ? NO_ATC : kind === 'flownOffline' ? lineWords.stretches[kind] : null);
  if (!said) return [];
  const [a] = beside(nodes, from) ?? [], [, b] = beside(nodes, to) ?? [], what = said[0].toUpperCase() + said.slice(1);
  return [a && b ? `${what} between ${a} and ${b}` : what];
}

/** Where the pilot has to be back, as words. */
function awaySaid(nodes: LineNode[], away: LineModel['away']): string[] {
  const [a, b] = (away && beside(nodes, away.at)) ?? [];
  return away ? [a && b ? `Be back between ${a} and ${b}` : 'Be back here'] : [];
}

/** Where a sector begins, as words. */
function sectorSaid(nodes: LineNode[], { at, label, frequency, likely }: LineMark): string {
  const between = beside(nodes, at), name = [label, frequency, likely && lineWords.likely].filter(Boolean).join(', ');
  return between ? `Sector ahead: ${name}, between ${between[0]} and ${between[1]}` : `Sector ahead: ${name}`;
}

/** An estimate, and a time of the plan that has gone by, say what they are. */
const timeSaid = ({ at, kind, passed }: NonNullable<LineNode['time']>): string => `${kind === 'estimate' ? 'about ' : passed ? 'plan ' : ''}${formatTime(at)}`;

type PicturedNode = Omit<LineNode, 'time'> & { time: string | null };
export interface StagePicture { model: Omit<LineModel, 'nodes' | 'left' | 'fork'> & { words: typeof lineWords; nodes: PicturedNode[]; left?: (Omit<NonNullable<LineModel['left']>, 'nodes'> & { nodes: PicturedNode[] }) | null }; label: string; list: string[] }
const pictured = (nodes: LineNode[]): PicturedNode[] => nodes.map((n) => ({ ...n, time: n.time && timeSaid(n.time) }));

export function pictureOf(told: LineModel, head: Pick<StageHead, 'from' | 'to'> & Partial<StageHead>, toGoNm: number | null): StagePicture {
  const { fork, left, ...line } = forked(told), { aircraft, nodes, stretches, marks, winds, away } = line, between = beside(nodes, aircraft.at), here = nodes.find((n) => n.state === 'at'), none = nodes.some((n) => n.id === 'gateOut' && n.at === aircraft.at && !here);
  const way = (head.from && head.from === head.to ? `The flight from ${head.from} back to ${head.to} as one line` : head.from && head.to ? `The flight from ${head.from} to ${head.to} as one line` : 'The flight as one line') + forkSaid(fork, head.from, head.to);
  return {
    model: { ...line, words: lineWords, nodes: pictured(nodes), ...(left && { left: { ...left, nodes: pictured(left.nodes) } }) },
    label: aircraft.placed && toGoNm !== null ? `${way}, ${formatNumber(toGoNm)} NM to go` : way,
    // What reads the same is said once.
    list: [...new Set([
      ...(!aircraft.placed ? ["The aircraft can't be placed on the line now"] : here ? [`The aircraft is here: ${here.label}`] : between && !none ? [`The aircraft is between ${between[0]} and ${between[1]}`] : []),
      ...stretches.flatMap((s) => stretchSaid(nodes, s)), ...awaySaid(nodes, away),
      ...marks.filter((m) => m.kind === 'sector').map((m) => sectorSaid(nodes, m)),
      ...marks.filter((m) => m.kind === 'point' && m.label).map((m) => `Next waypoint ${m.label}`), ...winds.map((w) => w.label),
    ])],
  };
}
