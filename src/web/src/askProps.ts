// What an ask says with its presses, whoever raised it: the card and the ticket draw the same. Pure.
import type { ReactNode } from 'react';

export interface AskAction { words: string; go: () => void;
  /** The thing to do now: filled. One of an ask's buttons at most; all of them are the same size. */
  primary?: boolean; icon?: string; disabled?: boolean;
  /** The read it starts is under way: the ring stands in the icon's place. */
  reads?: boolean;
  /** It can not be taken back: on the phone it asks once more. */
  again?: boolean }

/** A value's name, what is shown, and what is copied when that is not what is shown. */
export type Fact = [name: string, shown: string, copied?: string];

export interface AskProps {
  /** The tool the ask is at, for its picture. */
  tool: string;
  id?: string; seen?: boolean; title: string; icon: string; tint: string; once?: string; line: ReactNode; values?: [string, string][];
  /** Values the pilot types into another page: each is pressed to copy. */
  facts?: Fact[];
  remind?: string;
  /** wayPoint is at it and the pilot waits: no mark that something is wanted. */
  waits?: boolean;
  /** wayPoint reads or works in its own window: the ring stands before the line. */
  reads?: boolean;
  /** The line counts down by itself. */
  ticks?: boolean;
  /** Escalated: amber, with the mismatch icon in the title. */
  tone?: 'warning';
  /** The moment that raised the ask, in front of its line. */
  when?: string;
  /** Values the pilot pastes elsewhere; one that isn't known has no press. */
  copies?: [string, string | null][];
  /** What stands for one that isn't known. */
  none?: string; onCopy?: (text: string) => void;
  close?: string; closeIcon?: string; actions: AskAction[];
  /** Other ways to the same end, behind one press. */
  ways?: AskAction[];
  /** A countdown before wayPoint acts by itself: how long is left. */
  seconds?: number;
}
