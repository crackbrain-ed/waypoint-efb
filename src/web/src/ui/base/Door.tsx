import { Fragment } from 'react';

export interface DoorProps {
  /** The number as it stands in its sentence. */
  text: string;
  /** What a screen reader says in place of it: "12, show these flights". */
  name: string;
  press: string;
  onPress: () => void;
}

/** A number that opens what is behind it. It stands in the words around it and moves none of them. */
export const Door = ({ text, name, press, onPress }: DoorProps) => <button type="button" className="wl-door" data-press={press} aria-label={name} onClick={onPress}>{text}</button>;

/** `before` is all that stands right before the number and tells it from the others; empty for one that begins the sentence. */
export interface Opening { before: string; text: string; name: string }

/** The sentence in pieces: its words, and the numbers that open something, in their order. A number that is not where it should be stays plain. */
export function openingsIn<Way extends Opening>(text: string, ways: readonly Way[]): (string | Way)[] {
  const out: (string | Way)[] = [];
  let rest = 0;
  // A number may keep its unit on its line by a space that does not break.
  const plain = text.replaceAll('\u00a0', ' ');
  for (const way of ways) {
    const found = way.before ? plain.indexOf(way.before + way.text) : plain.startsWith(way.text) ? 0 : -1, from = found + way.before.length, end = from + way.text.length;
    if (found < 0 || from < rest || /^(\d|[,.]\d)/.test(plain.slice(end))) continue;
    if (from > rest) out.push(text.slice(rest, from));
    out.push(way);
    rest = end;
  }
  if (rest < text.length || !out.length) out.push(text.slice(rest));
  return out;
}

export interface DoorsProps<Way extends Opening> {
  text: string;
  ways?: readonly Way[];
  press: string;
  onOpen: (way: Way) => void;
}
/** A sentence with the numbers in it that open something. */
export const Doors = <Way extends Opening>({ text, ways = [], press, onOpen }: DoorsProps<Way>) =>
  openingsIn(text, ways).map((p, i) => (typeof p === 'string' ? <Fragment key={i}>{p}</Fragment> : <Door text={p.text} name={p.name} press={press} onPress={() => onOpen(p)} key={i} />));
