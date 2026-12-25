// The short message about what wayPoint saw for itself: an ask that closed, or the sim that is there now. The page of today and the new one
// share its words and its rule: one at a time, and in a critical phase the newest waits for the first quiet-free snapshot.
import type { ToastText } from '../components/Toast.tsx';
import type { PlanAsk, Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';

/** What the page has seen of this flight so far. `sim`: the ask for the sim was on this page. */
export interface Seen { flight: string | null; open: readonly string[]; held: ToastText | null; sim: boolean }
export const NOTHING_SEEN: Seen = { flight: null, open: [], held: null, sim: false };

/** The two asks of Prepare are silent unless the flight is open: they close with it. */
function closedToast(ask: PlanAsk, s: Snapshot): ToastText | null {
  if (!ask.fact) return null;
  const open = live.status(s) === 'open', icon = 'eye';
  switch (ask.id) {
    case 'submitFiling': {
      const matches = live.checks(s)?.some((c) => c.id === 'filing' && c.state === 'matches');
      return !open ? null : { title: ask.fact, body: matches ? 'Same airports, alternate, level, aircraft and route as the plan.' : '', icon };
    }
    case 'connect':
      return !open ? null : { title: ask.fact, body: '', icon };
    default:
      return { title: ask.title, body: ask.fact, icon };
  }
}

/** `simAsked`: the page asks for the sim now, and the pilot has not put that away. */
export function seenNow(was: Seen, s: Snapshot, simAsked: boolean): { seen: Seen; tell: ToastText | null } {
  const flight = live.flightId(s) ?? null, same = was.flight === flight;
  if (!flight) return { seen: NOTHING_SEEN, tell: null };
  const all = live.asks(s) ?? [], quiet = !!live.raisesNothing(s);
  // The booking is told first: the jumpseat closes with it and would hide "plan picked up".
  const newly = same ? all.filter((a) => a.state === 'seen' && was.open.includes(a.id)) : [], one = newly.find((a) => a.id === 'makePlan') ?? newly[0], toast = one ? closedToast(one, s) : null;
  const held = toast ?? (same && live.status(s) !== 'interrupted' ? was.held : null);
  // Told only when the ask was on this page and the connection closed it.
  const sim = same && was.sim && !simAsked && live.sim(s) !== 'off' ? { title: `${live.simName(s) ?? live.simLastName(s) ?? 'MSFS'} is running`, body: 'wayPoint is connected to it.', icon: 'eye' } : null;
  return {
    seen: { flight, open: all.filter((a) => a.state === 'current' || a.state === 'waiting').map((a) => a.id), held: quiet ? held : null, sim: simAsked },
    tell: (quiet ? null : held) ?? sim,
  };
}

/** The sentence of the page has it in these words already. */
export const saidBy = (toast: ToastText, sentence: string | undefined): boolean => [toast.title, toast.body].some((t) => t !== '' && !!sentence?.includes(t.replace(/\.$/, '')));
