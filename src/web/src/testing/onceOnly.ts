// What a stage may not say or offer twice, for every scene of it: the same press, the same sentence, two filled buttons, a sentence that
// names a button that isn't there, and a press the core would refuse. It reads the model the page draws.
import type { AwayView, Snapshot } from '../state.ts';
import type { StageButton } from '../stage/buttons.ts';

export interface Seen {
  /** Every sentence with its second one. */
  said: (string | null | undefined)[];
  steps: { name: string; words?: string }[];
  /** All that can be pressed for it. */
  presses: StageButton[];
  /** How many of them are drawn filled. */
  filled: number;
  /** Values to copy, and what is pressed after them in the other program. */
  copies?: { name: string; shown: string }[];
}

/** Buttons of the other programs, which a sentence may name. */
const THEIRS = ['Connect', 'Complete Flight', 'Submit', 'Send', 'Next', 'Start Flight', 'Generate', 'Create Booking', 'File Plan', 'Fly'];
const sentences = (text: string) => text.split(/(?<=[.!?])\s+/).map((t) => t.replace(/[.!?]$/, '').trim()).filter(Boolean);
const twice = <T>(all: T[]): T[] => [...new Set(all.filter((x, i) => all.indexOf(x) !== i))];

/** What the core takes at each step of a time away (FlightSession.Away.cs, PressAway). */
const AWAY: Record<string, (a: AwayView, b: StageButton) => boolean> = {
  'away.back': (a, b) => a.step === 'away' || (a.step === 'taken' && b.first === 'away.cancel' && !a.unasked), 'net.reconnect': (a) => a.step === 'away',
  'away.now': (a) => a.step === 'askLeave', 'away.stay': (a) => ['askLeave', 'leaveByHand'].includes(a.step) || (a.step === 'away' && !!a.unasked),
  'away.connect': (a) => ['planNotFiled', 'taken', 'connectedAs', 'coordinate', 'observer', 'cantTellAtc'].includes(a.step), 'away.cancel': (a) => ['filingFirst', 'planNotFiled', 'checking', 'taken', 'connectedAs', 'coordinate', 'observer', 'cantTellAtc', 'connecting', 'connectByHand'].includes(a.step),
  'away.keep': (a) => a.step === 'planChanged', 'away.file': (a) => !a.byHand && ['planChanged', 'planGone'].includes(a.step),
  'away.end': (a) => ['lookingForPlan', 'planUnread', 'planWaits', 'planChanged', 'planGone', 'planByHand', 'filing', 'filingUnknown'].includes(a.step),
};

/** What the core would refuse, by its own state. */
export function refused(s: Snapshot, b: StageButton): string | null {
  const f = s.flight, ask = f?.asks?.find((a) => a.id === b.args.ask);
  if (b.disabled) return null;
  // The last flight's open report has presses of its own.
  if (['fly.openTracker', 'fly.reportSent', 'fly.withoutReport'].includes(b.press) && b.args.flight && b.args.flight === s.unsentReportFlight) return null;
  if (b.args.flight !== undefined && b.args.flight !== f?.id) return 'is for another flight';
  if (b.press === 'away.leave') return f?.canStepAway && !f.away ? null : 'leaves where the core does not let go';
  if (Object.hasOwn(AWAY, b.press)) return f?.away && AWAY[b.press](f.away, b) ? null : `is not taken at the step ${f?.away?.step}`;
  if (b.press === 'dis.done' || b.press === 'dis.skip') {
    if (!ask || !['current', 'waiting'].includes(ask.state)) return `answers "${b.args.ask}", which is not open`;
    if (b.press === 'dis.done' && !ask.canDone && ask.kind !== 'done') return `says "${b.args.ask}" is done, which only the core sees`;
  }
  return null;
}

export function faults(s: Snapshot, { said, steps, presses, filled, copies = [] }: Seen): string[] {
  const texts = [...said.filter((t) => !!t).flatMap((t) => sentences(t!)), ...steps.map((x) => x.name), ...steps.flatMap((x) => (x.words ? sentences(x.words) : []))];
  const labels = [...presses.map((b) => b.label), ...copies.map((c) => c.shown), ...THEIRS];
  const named = said.filter((t) => !!t).flatMap((t) => [...t!.matchAll(/(?<!not )\b[Pp]ress (?=[A-Z])([^.:,]*)/g)].map((m) => m[1]));
  return [
    ...twice(presses.map((b) => `${b.press} ${JSON.stringify(b.args)}`)).map((x) => `two buttons press ${x}`),
    ...twice(texts).map((x) => `said twice: ${x}`),
    ...(filled > 1 ? [`${filled} filled buttons`] : []),
    ...named.filter((n) => !labels.some((l) => n === l || n.startsWith(`${l} `))).map((n) => `names a button that isn't there: ${n}`),
    ...presses.flatMap((b) => { const why = refused(s, b); return why ? [`"${b.label}" ${why}`] : []; }),
  ];
}
