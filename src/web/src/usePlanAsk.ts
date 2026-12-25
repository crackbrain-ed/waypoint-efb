import { useContext, useState } from 'react';
import type { PlanPost } from './answer.ts';
import { asksAgain } from './askPlace.ts';
import type { AskAction, AskProps, Fact } from './askProps.ts';
import type { AskItem } from './asks.ts';
import { SILENT } from './lost.ts';
import { ASK } from './oldNames.ts';
import { readingWords } from './reading.ts';
import { clock } from './startFields.ts';
import type { FlightValues, Snapshot } from './state.ts';
import { withRole } from './tools.ts';
import { ClosingContext } from './useClosing.ts';
import { formatTime, isAirline, isOnline, networkOf, shortDate } from './viewModel.ts';

/** The values the ask lists, in the frame's order; only those with a value. Undefined when none has one. */
function facts(values?: FlightValues, profile?: string): [string, string][] | undefined {
  if (!values) return undefined;
  const off = values.departureTime.value;
  const list: [string, string | null][] = [
    ['From', values.departure.value], ['To', values.destination.value], ['Type', values.aircraftType.value], ['Profile', profile ?? null],
    ['Reg', values.registration.value], ['Callsign', values.callsign.value], ['Off blocks', off && `${shortDate(off)} ${formatTime(off)}`],
  ];
  const known = list.filter((f): f is [string, string] => !!f[1]);
  return known.length > 0 ? known : undefined;
}

/**
 * The values the airline's booking needs, in the booking page's own order; the departure is copied as the time
 * alone. With wayPoint's own window on, also what is left to set and press there, so a stopped booking can be
 * finished by hand. No press is named while the booking may exist.
 */
function bookingFacts(values?: FlightValues, network?: string, mayBeBooked?: boolean): Fact[] | undefined {
  if (!values) return undefined;
  const off = values.departureTime.value;
  const list: [string, string | null, string?][] = [
    ['From', values.departure.value], ['To', values.destination.value], ['Reg', values.registration.value], ['Type', values.aircraftType.value],
    ['Departure', off && `${shortDate(off)} ${formatTime(off)}`, off ? clock(off) : undefined],
  ];
  if (network) list.push(['Network', network]);
  if (network && !mayBeBooked) list.push(['Then press', 'Create Booking']);
  const known = list.filter((f): f is Fact => !!f[1]);
  return known.length > 0 ? known : undefined;
}

export const bookedWords = "I've booked it", generatedWords = "I've generated it";
/** The pilot files: on the airline's site, whose Send to VATSIM files the plan, or on myVATSIM filled in. */
const myselfWords = 'File it myself';

/** The filled button stands last, at the same place in every ask. */
const filledLast = (actions: AskAction[]) => [...actions.filter((a) => !a.primary), ...actions.filter((a) => a.primary)];

/** In place of the press that reads the plan, while it is read. */
const readingPress: AskAction = { words: readingWords('plan'), reads: true, disabled: true, go: () => {} };

/** The presses that bring the plan in, and "Use this plan" for an older one it found. Filled unless the core names something to do first. */
export function planPresses(snapshot: Snapshot, busy: boolean, post: (what: PlanPost) => void): AskAction[] {
  const { planRead, asks = [], start, active } = snapshot.flight!;
  const ask = asks.find((a) => a.id === 'makePlan' && (a.state === 'current' || a.state === 'waiting'));
  if (!ask || ask.window || active) return [];
  const checking = planRead?.state === 'checking';
  return [
    ...(ask.offers ? [{ words: 'Use this plan', disabled: busy || checking, go: () => post({ type: 'usePlan', requestId: ask.offers!.requestId }) }] : []),
    checking ? readingPress
      : { words: isAirline(start?.scenario) ? bookedWords : generatedWords, primary: !ask.open, disabled: busy, go: () => post({ type: 'read' }) },
  ];
}

export interface PlanAskInput {
  item: AskItem; snapshot: Snapshot; busy: boolean; lost: boolean; post: (what: PlanPost) => void; onCopy: (text: string) => void;
  /** Brings another ask of the flight forward. */
  onBring: (id: string) => void;
}

/** What the core's current ask says, with the presses that go with it: for the card, and for the open step of the ticket. */
export function usePlanAsk({ item, snapshot, busy, lost, post, onCopy, onBring }: PlanAskInput): AskProps {
  const { stop } = useContext(ClosingContext);
  const [opened, setOpened] = useState(false);
  const { planRead, network, active, values, flow = [], start } = snapshot.flight!;
  const checking = planRead?.state === 'checking';
  const planReads = item.ask!.id === 'makePlan' && checking;
  // Where wayPoint is not at work in its window, the core's line can be from before this read.
  // In its window wayPoint reads and works by itself: while it doesn't answer, nobody knows whether it still does.
  const inWindow = item.ask!.window === 'working' && (item.ask!.id === 'makePlan' || item.ask!.id === 'submitFiling');
  const ask = inWindow && lost ? { ...item.ask!, line: SILENT }
    : planReads && item.ask!.window !== 'working' ? { ...item.ask!, line: readingWords('plan') } : item.ask!;
  const airline = isAirline(start?.scenario);
  const filesOnBooking = airline && network?.filing.onBooking !== false;
  const reads: AskAction[] = planPresses(snapshot, busy, post);
  // Skipping goes on without the filing, the booking or the plan; a flight that is booked only misses its plan.
  const skips = ask.id === 'submitFiling' ? 'Skip filing' : ask.id !== 'makePlan' ? 'Not this time' : airline && ask.window !== 'booked' ? 'Skip booking' : 'Skip the plan';
  const skip: AskAction = { words: skips, icon: 'skipped', disabled: busy, again: asksAgain({ type: 'skip', ask: ask.id }), go: () => post({ type: 'skip', ask: ask.id }) };
  const done: AskAction = { words: 'Done', primary: true, disabled: busy, again: asksAgain({ type: 'done', ask: ask.id }), go: () => post({ type: 'done', ask: ask.id }) };
  // While wayPoint works nothing is to be pressed: the ask can only be skipped.
  const works = ask.window === 'working' || (ask.window === 'booked' && !ask.reads);
  // One filled button, the thing to do now: what the core names, else another try, else the press that reads the plan.
  const next = works ? null : ask.open ? 'open' : ask.canRetry ? 'retry' : 'read';
  const open = (words: string): AskAction => ({ words: ask.open ?? words, primary: next === 'open', icon: 'external', disabled: busy, go: () => post({ type: 'open' }) });
  const read = (words: string): AskAction => (checking ? readingPress : { words, primary: next === 'read', disabled: busy, go: () => post({ type: 'read' }) });
  const shared = { tool: item.tool, id: 'ask-title', title: item.title, icon: item.icon, tint: item.tint, seen: ask.kind === 'seen',
    // The core's words for the booking, the plan and the filing in wayPoint's window, and for a read of SimBrief: with the ring.
    reads: !lost && (planReads || inWindow) };

  const run = snapshot.flight!.starting;
  const startRest: AskAction = { words: 'Start the rest', disabled: busy, go: () => post({ type: 'startRest' }) };
  if (ask.id === 'startRest') {
    // One of them alone is started in Windows, and wayPoint sees it: these bring its own ask forward.
    const single = (snapshot.flight!.asks ?? []).filter((a) => a.inRest);
    const many = (run?.missing.length ?? 0) > 1;
    const running: AskAction = { ...done, words: many ? 'They run already' : 'It runs already', primary: !run?.canRest };
    return {
      ...shared,
      line: ask.line,
      ways: [
        ...(many ? single.map((a): AskAction => ({ words: `${a.title} myself`, icon: 'hand', disabled: busy, go: () => onBring(a.id) })) : []),
        ...(run?.canRest ? [running] : []), skip,
      ],
      actions: [run?.canRest ? { ...startRest, primary: true } : running],
    };
  }

  // Another press on its way never holds Stop back.
  if (ask.countdown) {
    const { round } = ask.countdown;
    return {
      ...shared,
      line: ask.line,
      seconds: ask.countdown.secondsLeft,
      actions: [{ words: 'Stop', primary: true, disabled: lost, go: () => stop(snapshot.flight!.id, round) }],
    };
  }
  if (ask.id === 'submitFiling' && ask.window) {
    const copy = network?.filing.copy?.map((v): Fact => [v.name, v.value]);
    // The way round, where wayPoint needs the pilot: the airline's site in the browser. Not once the plan may be filed: it would be filed twice.
    const site: AskAction = { words: myselfWords, icon: 'external', disabled: busy, go: () => post({ type: 'filingOpen', site: true }) };
    // Nothing is to be pressed here: at wayPoint's own limit, or while the pilot is still connected under another callsign.
    if (ask.window === 'limited' || (ask.window === 'waiting' && !ask.open)) {
      return { ...shared, line: ask.line, facts: copy, onCopy, close: 'wayPoint will see it', actions: network?.filing.canOpen ? [skip, site] : [skip] };
    }
    return {
      ...shared,
      line: ask.line,
      facts: copy,
      onCopy,
      close: 'wayPoint will see it',
      actions: works ? [skip] : [
        skip,
        ...(filesOnBooking && network?.filing.canOpen && !ask.mayBeFiled && ask.open !== myselfWords ? [site] : []),
        // Where wayPoint does not go on by itself after its limit, its window opens again only after the time in the line.
        ...(ask.canRetry ? [{ words: 'Look at the form', icon: 'external', disabled: busy, go: () => post({ type: 'filingOpen' }) }] : []),
        ask.open === myselfWords ? { ...site, primary: true }
          : { words: ask.open ?? 'Look at myVATSIM', primary: true, icon: 'external', disabled: busy, go: () => post({ type: 'filingOpen' }) },
      ],
    };
  }
  if (ask.id === 'makePlan' && !ask.window && !active) {
    const opens = airline ? 'Open vAMSYS' : 'Open SimBrief';
    return {
      ...shared,
      line: ask.line,
      close: 'Nothing is read until you press',
      closeIcon: 'hand',
      values: airline ? undefined : facts(values, snapshot.flight!.simBriefProfile),
      remind: airline && flow.includes(withRole('tracker')) ? 'Pegasus flies your oldest open booking first.' : undefined,
      actions: [skip, ...(ask.open ? [...reads, open(opens)] : [open(opens), ...reads])],
    };
  }
  if (ask.id === 'makePlan' && airline) {
    return {
      ...shared,
      line: ask.line,
      close: ask.window ? 'wayPoint sees the booking' : undefined,
      // Copied only where the pilot books: by their own choice, or to finish a booking that stopped.
      facts: ask.window === 'working' || ask.window === 'booked' ? undefined
          : bookingFacts(values, ask.window && (isOnline(start!.scenario) ? networkOf(start!.scenario) : 'Offline'), ask.mayBeBooked),
      onCopy,
      remind: flow.includes(withRole('tracker')) ? 'Pegasus flies your oldest open booking first.' : undefined,
      actions: works ? [skip] : filledLast([
        skip,
        read(bookedWords),
        ...(ask.canRetry ? [{ words: 'Try again', primary: next === 'retry', disabled: busy, go: () => post({ type: 'retry' }) }] : []),
        open('Open vAMSYS'),
      ]),
    };
  }
  if (ask.id === 'makePlan') {
    return {
      ...shared,
      line: ask.line,
      values: facts(values, snapshot.flight!.simBriefProfile),
      actions: works ? [skip] : filledLast([
        skip,
        ...(ask.window === 'stopped' ? [{ words: 'Use my browser instead', disabled: busy, go: () => post({ type: 'browser' }) }] : []),
        read(generatedWords),
        open('Open SimBrief again'),
      ]),
    };
  }
  // With the network's plugin off nobody sees the filing or the connection: the core has the pilot say that it is done.
  const unseen = ask.kind === 'done';
  const filingSeen = unseen ? "wayPoint can't see it: press Done" : 'wayPoint will see it, about 2 min after Submit';
  const filingPresses = (canOpen: boolean): AskAction[] => [
    skip,
    ...(canOpen ? [{ words: myselfWords, primary: !unseen, icon: 'external' as const, disabled: busy, go: () => post({ type: 'filingOpen' }) }] : []),
    ...(unseen ? [done] : []),
  ];
  // Sent already and never to be seen: the core's line says so, and nothing here opens a page to file it once more.
  const sent = unseen && !!ask.mayBeFiled;
  if (ask.id === 'submitFiling' && filesOnBooking) {
    const canOpen = !!network?.filing.canOpen && !sent;
    return {
      ...shared,
      line: canOpen || sent ? ask.line : `Press Send to ${networkOf(start?.scenario)} on your booking at your airline's site.`,
      close: filingSeen,
      actions: filingPresses(canOpen),
    };
  }
  if (ask.id === 'submitFiling') {
    const canOpen = !!network?.filing.canOpen && !sent;
    return {
      ...shared,
      line: canOpen || sent ? ask.line : 'Submit the filing at myVATSIM.',
      close: filingSeen,
      actions: filingPresses(canOpen),
    };
  }
  if (ask.id === 'connect') {
    const { callsign = null, type = null } = network?.connect ?? {};
    if (ask.anyway) {
      return { ...shared, line: ask.line, actions: [skip, { words: 'Connect anyway', primary: true, disabled: busy, go: () => post({ type: 'connectAnyway' }) }] };
    }
    const line = ask.said || ask.anyway === false ? ask.line : callsign && type ? 'Paste both in vPilot, then press Connect.'
      : callsign ? 'Paste the callsign in vPilot, then press Connect.'
        : type ? 'Paste the type in vPilot with your callsign, then press Connect.' : 'Press Connect in vPilot.';
    return {
      ...shared,
      line,
      copies: [['Callsign', callsign], ['Type', type]],
      onCopy,
      close: unseen ? "wayPoint can't see it: press Done" : 'wayPoint will see it',
      actions: [skip, ...(ask.canRetry ? [{ words: 'Try again', primary: true, disabled: busy, go: () => post({ type: 'connectAgain' }) }] : []), ...(unseen ? [done] : [])],
    };
  }
  if (ask.id === ASK.start && ask.amber) {
    // The line names Done, so it is there from the start; once Pegasus has been opened, it is the thing to do.
    const tracker: AskAction = { words: 'Open Pegasus', primary: !opened, icon: 'external', disabled: busy, go: () => { setOpened(true); post({ type: 'trackerOpen' }); } };
    return {
      ...shared,
      tone: 'warning',
      when: 'Parking brake released.',
      line: ask.line,
      closeIcon: ask.kind === 'seen' ? 'eye' : 'eye-off',
      close: ask.kind === 'seen' ? 'wayPoint will see it' : "wayPoint can't see this",
      actions: filledLast([skip, tracker, { ...done, icon: 'check', primary: opened }]),
    };
  }
  const canDone = ask.canDone || ask.kind === 'done';
  // Pegasus runs with its window hidden: only the pilot opens it, from here or from the tray.
  const hidden = ask.open === 'Open Pegasus' && /Pegasus$/.test(ask.id);
  const openTracker: AskAction = { words: 'Open Pegasus', primary: true, icon: 'external', disabled: busy, go: () => { setOpened(true); post({ type: 'trackerOpen' }); } };
  return {
    ...shared,
    line: ask.line,
    close: ask.kind === 'seen' ? 'wayPoint will see it' : ask.id === 'jumpseat' ? 'Press Done, or it closes when your booking is seen' : "wayPoint can't see it: press Done",
    closeIcon: ask.kind === 'seen' ? 'eye' : 'hand',
    actions: [skip, ...(ask.inRest && run?.canRest ? [startRest] : []), ...(hidden ? [openTracker] : []), ...(canDone ? [done] : [])],
  };
}
