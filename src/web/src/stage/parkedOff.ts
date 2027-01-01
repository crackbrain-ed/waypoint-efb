// The disconnect after parking: the warning in the minutes before it, and that wayPoint did it. It stands on every page of the flight, and on
// the form where the pilot has ended the flight already.
import type { Snapshot } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { StageButton } from './buttons.ts';
import { question } from './drawing.ts';
import type { LineNode } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import type { StageSentence } from './sentence.ts';
import type { Page } from './values.ts';

/** `ways`: the presses of the warning. Null: it is done. */
export interface ParkedOff { sentence: StageSentence; ways: { stay: StageButton; now: StageButton } | null }

/** Null: nothing disconnects after parking. Without the core nothing can be stopped. */
export function parkedOff(s: Snapshot, lost: boolean): ParkedOff | null {
  const off = live.parkedDisconnect(s);
  if (!off || lost) return null;
  const said = (text: string, second?: string): StageSentence => ({ tone: 'plain', icon: 'headset', text: say(text), ...(second && { second }) });
  if (!off.at) return off.doneAt ? { sentence: said(`wayPoint disconnected {client} at ${formatTime(off.doneAt)}.`), ways: null } : null;
  const press = (id: string, label: string, icon: string): StageButton => ({ press: id, label, icon, args: { flight: off.flightId }, disabled: false });
  return {
    sentence: said(`wayPoint disconnects {client} at ${formatTime(off.at)}.`, off.since ? `Parked with engines off since ${formatTime(off.since)}.` : 'Parked with engines off.'),
    ways: { stay: press('end.stay', 'Stay connected', 'check'), now: press('end.disconnect', say('Disconnect {client} now'), 'x') },
  };
}

/** The time at the stand stands in the warning: not a second time under its stop on the line. */
export const untimed = <N extends { id: string; time: LineNode['time'] | string }>(nodes: N[], { second }: StageSentence): N[] =>
  nodes.map((n) => (n.id === 'on' && n.time && second?.includes(typeof n.time === 'string' ? n.time : formatTime(n.time.at)) ? { ...n, time: null } : n));

const other = (b: StageButton | null) => (b?.press === 'end.disconnect' ? null : b);
/** Over the drawing of a flight that is parked. The question of the end keeps its place and its answers; the disconnect stands once, at the warning. */
export function withParked(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  const off = parkedOff(s, page.lost), { sentence, buttons, step, over = [] } = d;
  if (!off) return d;
  if (!off.ways) return { ...d, sentence: sentence ? { ...sentence, second: [sentence.second, off.sentence.text].filter(Boolean).join(' ') } : off.sentence };
  const { stay, now } = off.ways, drawn = { ...d, line: { ...d.line, nodes: untimed(d.line.nodes, off.sentence) }, picture: { ...d.picture, model: { ...d.picture.model, nodes: untimed(d.picture.model.nodes, off.sentence) } } };
  if (!sentence) return { ...drawn, sentence: off.sentence, buttons: { ...buttons, filled: stay, link: now } };
  return {
    ...drawn, buttons: { ...buttons, quiet: other(buttons.quiet) }, ...(step && { step: { ...step, ways: step.ways.filter(other) } }),
    over: [{ ...question('parked', off.sentence, [now]), [buttons.filled ? 'quiet' : 'filled']: stay }, ...over],
  };
}
