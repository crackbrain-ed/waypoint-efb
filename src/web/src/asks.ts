// The asks of a flight as one queue: at most one is current, the rest wait or are closed.
import type { AskId, PlanAsk, Snapshot } from './state.ts';
import { formatTime, isAirline } from './viewModel.ts';
import { toolOf } from './tools.ts';

export interface AskItem {
  /** 'away' is the step of a time away from VATSIM, while it stands on the card. */
  id: PlanAsk['id'] | 'sim' | 'away';
  title: string;
  /** The tool it is at. */
  tool: string;
  icon: string;
  tint: string;
  when: string;
  /** The core's ask; null for the page's own ask to start the sim. */
  ask: PlanAsk | null;
  state: 'current' | 'later' | 'closed';
  /** wayPoint does it itself with the pilot's switches as they are; otherwise it is for the pilot. */
  byWayPoint: boolean;
}

export interface AskQueueView { current: AskItem | null; later: AskItem[]; closed: AskItem[]; items: AskItem[] }

/** The asks that wait on stand, after the flight is completed and until Done. */
export const onStandAsks: AskId[] = ['completePegasus', 'disconnect'];

// Typed on every id: an ask the page does not place fails the type check.
const askTools: Record<AskId, { plain: string; airline: string }> = {
  startRest: { plain: 'starting', airline: 'starting' },
  startActiveSky: { plain: 'activeSky', airline: 'activeSky' },
  startMsfs: { plain: 'msfs2024', airline: 'msfs2024' },
  startVpilot: { plain: 'vpilot', airline: 'vpilot' },
  startPegasusApp: { plain: 'pegasus', airline: 'pegasus' },
  jumpseat: { plain: 'vamsys', airline: 'vamsys' },
  makePlan: { plain: 'simbrief', airline: 'vamsys' },
  submitFiling: { plain: 'myVatsim', airline: 'vamsys' },
  refreshPegasus: { plain: 'pegasus', airline: 'pegasus' },
  loadAtOrigin: { plain: 'msfs2024', airline: 'msfs2024' },
  startPegasus: { plain: 'pegasus', airline: 'pegasus' },
  connect: { plain: 'vpilot', airline: 'vpilot' },
  completePegasus: { plain: 'pegasus', airline: 'pegasus' },
  disconnect: { plain: 'vpilot', airline: 'vpilot' },
};

/** The tool an ask is at; on an airline flight the booking and the filing are the airline's site. */
export const toolOfAsk = (id: AskId, scenario: string | null | undefined): string =>
  askTools[id][isAirline(scenario) ? 'airline' : 'plain'];

const startAskIds: AskId[] = ['startRest', 'startActiveSky', 'startMsfs', 'startVpilot', 'startPegasusApp'];
export const isStartAsk = (id: AskId): boolean => startAskIds.includes(id);

/**
 * The plan's ask that is due: the current one, or while an ask to start a program holds the bar, the first of the
 * plan's waiting behind it. Null when none is.
 */
export function dueAsk(asks: PlanAsk[]): AskId | null {
  const current = asks.find((a) => a.state === 'current');
  if (!current) return null;
  return (isStartAsk(current.id) ? asks.find((a) => a.state === 'waiting' && !isStartAsk(a.id)) : current)?.id ?? null;
}

/** Which asks wayPoint takes on itself, by the switch that hands it over. The sim, the jumpseat and loading stay the pilot's. */
export function doneByWayPoint(id: AskItem['id'], setup: Snapshot['setup'] | undefined): boolean {
  if (!setup) return false;
  switch (id) {
    // Booked in vAMSYS or generated in SimBrief by the pilot.
    case 'makePlan': return false;
    case 'submitFiling': return !!setup.fileForMe;
    case 'connect': case 'disconnect': return !!setup.connectForMe;
    case 'startPegasus': case 'completePegasus': case 'refreshPegasus': return !!setup.handlePegasus;
    case 'startActiveSky': case 'startMsfs': case 'startVpilot': case 'startPegasusApp': return !!setup.startTools;
    default: return false;
  }
}

// Only words that say more than the mark beside them: the check is "done", the skipped mark says "Skipped" itself.
const closedWords: Partial<Record<string, string>> = { seen: 'Seen by wayPoint' };

/**
 * The core's asks in their order, then the page's ask to start the sim. `front` is an ask brought forward from the
 * queue by hand.
 */
export function askQueue(s: Snapshot, sim: { title: string } | null, front: string | null = null): AskQueueView {
  const f = s.flight;
  // An open flight shows its open asks, moved or not; on stand only the disconnect ask is left to do.
  const prepare = !!f && f.status === 'open';
  const onStand = f?.status === 'completed' && !f.closed;
  const core: AskItem[] = (f?.asks ?? []).map((ask) => {
    const at = toolOfAsk(ask.id, f?.start?.scenario);
    const tool = toolOf(at);
    const open = ask.state === 'current' || ask.state === 'waiting';
    return {
      id: ask.id, ask, tool: at, icon: tool.icon, tint: tool.tint, byWayPoint: doneByWayPoint(ask.id, s.setup),
      title: ask.title,
      state: open ? 'later' : 'closed',
      when: open ? (f?.active ? 'Later' : 'Later in Prepare')
        : [closedWords[ask.state], ask.closedAt && formatTime(ask.closedAt)].filter(Boolean).join(' '),
    };
  });
  const own: AskItem[] = sim
    ? [{ id: 'sim', ask: null, tool: 'msfs2024', title: sim.title, icon: 'sim', tint: 'slate', state: 'later', when: 'Later in Prepare', byWayPoint: false }] : [];
  const items = [...core, ...own];
  const onStandId = (id: string) => (onStandAsks as string[]).includes(id);
  // "Start the rest" speaks for the single programs: one of them is in the queue only while the pilot has chosen it.
  const behind = (i: AskItem) => !!i.ask?.inRest && i.id !== front;
  const open = items.filter((i) => i.state === 'later' && !behind(i) && (prepare ? !onStandId(i.id) : onStand && onStandId(i.id)));
  // In a critical phase the core raises nothing: the open asks wait behind the quiet line.
  // A countdown is never counted out of sight: it takes the bar even over an ask brought forward, or the quiet line.
  const current = open.find((i) => i.ask?.countdown)
    ?? (f?.quiet ? null : open.find((i) => i.id === front) ?? open.find((i) => i.ask?.state === 'current') ?? open[0] ?? null);
  if (current) {
    current.state = 'current';
    current.when = 'Now, on this page';
  }
  // On stand the queue lists only what can still be done there: open Prepare asks would be buttons that do nothing.
  const shown = onStand ? items.filter((i) => i.state === 'closed' || onStandId(i.id)) : items.filter((i) => !behind(i));
  return { current, later: open.filter((i) => i !== current), closed: items.filter((i) => i.state === 'closed'), items: shown };
}

/** The count wears the needs-you fill only when a later item is the pilot's to do, not a step wayPoint does in its own window. */
export const forYou = (queue: AskQueueView) => queue.later.some((i) => !i.ask || (i.ask.window !== 'working' && i.ask.window !== 'limited' && !i.ask.countdown));
