// The booking is gone, or is another one, as the tracker starts. Until it is answered this is the one question of the flight, at the stop where
// the apps start. Whether it is asked, and what can be pressed, is the core's.
import { doneByWayPoint } from '../asks.ts';
import type { BookingStanding, Snapshot } from '../state.ts';
import { isOnline } from '../viewModel.ts';
import { calledFor, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { pluginOff, type AskPress } from './asks.ts';
import { whyUnread } from './found.ts';
import { withoutLabel } from './starting.ts';
import type { StageStep } from './step.ts';
import { kinds } from './stepNote.ts';
import type { Page } from './values.ts';

const joined = (...parts: (string | null | undefined | false)[]) => parts.filter(Boolean).join(' ') || undefined;
/** The latest look told nothing: why, before what stands there still. */
const looked = ({ why }: BookingStanding) => why && (whyUnread(why) ?? say('{airline} was not read again.'));

function gone(its: BookingStanding, again: boolean) {
  return { text: say('{airline} no longer has your booking.'), second: joined(looked(its), again && 'Book again: wayPoint looks once more, then books once.', 'Without a booking, no report will be sent.') };
}
function changed(s: Snapshot, its: BookingStanding, flies: boolean) {
  const plan = live.plan(s) ?? live.start(s), route = plan?.from && plan.to ? `${plan.from} to ${plan.to}` : null, callsign = live.callsign(s)?.value ?? live.planCallsign(s);
  // Each pair of airports once: where the sentence has the plan's, the line under it has the callsign alone.
  const mine = its.sameAirports ? callsign : [callsign, route].filter(Boolean).join(', ');
  const files = isOnline(live.start(s)?.scenario) && doneByWayPoint('submitFiling', live.switches(s)) && !pluginOff(s, 'file');
  return {
    text: say(its.from && its.to ? `Your booking in {airline} is now ${its.from} to ${its.to}.` : its.sameAirports && route ? `{airline} now has a different booking for ${route}.` : '{airline} now has a different booking.'),
    second: joined(looked(its), route && mine && `Your plan is for ${mine}.`, flies && (files ? 'Fly this booking takes its plan and files it.' : 'Fly this booking takes its plan.')),
  };
}

/** Null while nothing is asked of the booking. */
export function standingStep(s: Snapshot, page: Page, flight: string): StageStep | null {
  const its = live.standing(s);
  if (!its?.asks) return null;
  const other = its.at === 'changed', may = (press: BookingStanding['presses'][number]) => its.presses.includes(press), flies = may('flyBooking') || its.looks;
  const go = (press: string, label: string, icon: string, args: object = {}): AskPress => ({ press, label, icon, args: { flight, ...args }, disabled: page.lost });
  const fly = (): AskPress => ({ ...go('dis.flyBooking', 'Fly this booking', 'play', { from: its.from ?? null, to: its.to ?? null }), ...(its.looks && { busy: true }) });
  return {
    key: 'standing', stop: 'start', act: null, look: 'turn', activity: null, steps: [{ name: 'Booking', state: 'turn' }], quiet: null, copies: [],
    sentence: { ...kinds.needs, icon: 'needs-you', ...(other ? changed(s, its, flies) : gone(its, may('bookAgain'))) },
    filled: other ? (flies ? fly() : null) : may('bookAgain') ? go('dis.bookAgain', 'Book again', 'refresh') : null,
    ways: may('goOn') ? [{ ...go('dis.withoutBooking', other ? withoutLabel([calledFor('tracker')]) : 'Go on without a booking', 'skipped'), again: true }] : [],
  };
}
