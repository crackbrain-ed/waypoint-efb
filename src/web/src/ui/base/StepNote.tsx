import type { ReactNode } from 'react';
import { usePhone } from '../lib/phone.ts';
import { AppIcon } from './AppIcon.tsx';
import { Button } from './Button.tsx';
import { Icon } from './Icon.tsx';
import { Sentence, type SentenceProps } from './Sentence.tsx';

/** One press: its id for the wiring, and its words. */
export interface StepPress { press: string; label: string; /** What a screen reader says in its place. */ name?: string; icon?: string | null; disabled?: boolean; busy?: boolean; /** It opens something in the page: whether that is open. */ opens?: boolean; onPress: () => void }
/** The ways out. They stand in this order, whatever order they are given in. */
export interface StepOuts { /** On with the step in another way. */ on?: StepPress[]; /** On without it. */ without?: StepPress[]; /** The end of it all. */ stop?: StepPress[] }
/** One place that was looked at: its sign, its name, what is there, and when it was read. */
export interface StepRow { icon?: string; /** The sign of an app, in place of `icon`. */ app?: string; name: string; text: string; /** Nothing is known there: its words stand back. */ quiet?: boolean; at?: string }

export interface StepNoteProps extends Omit<SentenceProps, 'under' | 'children'> {
  /** The first line. Only its presses need none. */
  children?: string;
  /** The one filled button. A second has nowhere to go. */
  filled?: StepPress | null;
  /** A button that must not be missed beside it: to stop a countdown. */
  quiet?: StepPress | null;
  /** Several answers that weigh the same: quiet buttons under the words, on a phone each over the whole width. */
  answers?: StepPress[];
  outs?: StepOuts;
  rows?: StepRow[];
  /** Where a page has a place of its own for the button: its words there, its presses here. Left out it draws both. 'row': the words in the frame of both, so that they stay when a button comes. */
  part?: 'words' | 'row' | 'presses';
  /** The button stands under the words on a PC too, first in the row of the answers. */
  below?: boolean;
  /** On a phone its words have the height of a button, for the one that may come beside them. */
  steady?: boolean;
}

const press = (kind: 'filled' | 'quiet' | 'link', { press: id, label, icon, ...p }: StepPress, small = false): ReactNode => <Button kind={kind} start={kind === 'link' && !small} beside={small} icon={icon ?? undefined} press={id} key={`${id} ${label}`} {...p}>{label}</Button>;

/** The ways out, in one row. */
const waysOf = (links: StepPress[], phone: boolean): ReactNode => links.length > 0 && <span className="wl-step-note__outs">{links.map((p) => <span className="wl-step-note__out" key={`${p.press} ${p.label}`}>{press('link', p, phone)}</span>)}</span>;
const inTurn = ({ on = [], without = [], stop = [] }: StepOuts): StepPress[] => [...on, ...without, ...stop];

const name = (r: StepRow) => <span className="wl-step-note__small">{r.name}</span>, text = (r: StepRow) => <span className={`wl-step-note__text${r.quiet ? ' wl-step-note__small' : ''}`}>{r.text}</span>;
/** Whether its presses take a place of their own: on a phone the links stand there too. */
export const hasPresses = ({ filled, quiet, answers, outs }: Pick<StepNoteProps, 'filled' | 'quiet' | 'answers' | 'outs'>, phone: boolean): boolean => !!filled || !!quiet || (phone && !!(answers?.length || outs?.on?.length || outs?.without?.length || outs?.stop?.length));

/** So many letters stand beside each other on a phone, the sign of a link as three of them; more would break, so they stand under each other. */
const PAIR = 35;

/**
 * One state of a step: what happened or what to do, why and what comes next, one filled button at most, and the ways out as links. The button is at
 * the right on a PC, with the links under the words; on a phone it stands under the words, and the links under it.
 */
export function StepNote({ filled, quiet, answers = [], outs = {}, rows = [], part, below, steady, children = '', ...said }: StepNoteProps) {
  const phone = usePhone(), links = inTurn(outs), ways = waysOf(links, phone);
  // A lone link of a note that stands whole takes the place the button would have.
  const beside = !part && !below && !filled && !quiet && !answers.length && links.length === 1, letters = [filled, quiet, ...links].reduce((n, p) => n + (p?.label.length ?? 0), 0) + (links[0]?.icon ? 3 : 0), pair = !answers.length && [filled, quiet, links.length === 1].filter(Boolean).length === 2 && links.length < 2 && letters <= PAIR;
  // The line can begin right under them: they keep their whole height, where another row may move up to them.
  const last = phone && !pair && !(answers.length && quiet) && (part === 'presses' || !!outs.stop?.length);
  const several = answers.map((p) => press('quiet', p)), row = below ? [filled && press('filled', filled), ...several, quiet && press('quiet', quiet)].filter(Boolean) : several, under = phone || beside ? null : row.length || (below && ways) ? <span className="wl-score-parts">{row.length > 0 && <span className="wl-app-shell__presses">{row}</span>}{ways}</span> : ways;
  const words = (
    <>
      <Sentence {...said} under={under || undefined}>{children}</Sentence>
      {rows.length > 0 && (
        <ul>
          {rows.map((r) => (
            <li className="wl-step-note__row" key={r.name}>
              <span>{r.app ? <AppIcon id={r.app} /> : r.icon && <Icon name={r.icon} />}</span>
              {phone ? <>{text(r)} {name(r)}</> : <>{name(r)} {text(r)}</>} <span className="wl-step-note__small">{r.at}</span>
            </li>
          ))}
        </ul>
      )}
    </>
  );
  const presses = part !== 'row' && (phone || !below) && (beside || hasPresses({ filled, quiet, answers, outs }, phone)) && (
    <div className="wl-step-note__presses" data-pair={(phone && pair) || undefined} data-last={last || undefined}>{filled && press('filled', filled)}{phone && several}{!several.length && quiet && press('quiet', quiet)}{(phone || beside) && ways}{several.length > 0 && quiet && press('quiet', quiet)}</div>
  );
  if (part === 'words') return words;
  if (part === 'presses') return presses || null;
  return <div className={part ? undefined : 'wl-step-note'}><div className={steady ? 'wl-step-note__said' : undefined}>{words}</div>{presses}</div>;
}

export type Note = Pick<StepNoteProps, 'filled' | 'quiet' | 'answers' | 'outs' | 'below'>;
export interface Ask {
  key: string; id?: string; alone: boolean; said: SentenceProps | null; note: Note;
  /** Its presses stand with it. Left out the page has them at its edge, but for the links under the words. */
  whole: boolean;
  /** A countdown beside the question: on a phone it stands under the presses of that one. */
  late?: boolean;
  /** Its quiet press stops a countdown. */
  counts: boolean;
  /** The countdown that stood here and has ended: its words and the place of its press are kept empty. */
  gone?: { said: ReactNode; press: StepPress } | null;
}
export interface AskRow { key: string; id?: string; alone: boolean; name: string; sentence: ReactNode; presses?: ReactNode[]; outs?: ReactNode; links: boolean; late?: boolean; steady: true }
/** One row of what is asked. What stops a countdown stands right after its words; nothing else moves when it begins or ends. */
export function useAskRow() {
  const phone = usePhone();
  return ({ key, id, alone, said, note, whole, late, counts, gone }: Ask): AskRow => {
    const { filled, quiet, answers, outs = {}, below } = note, ways = inTurn(outs), apart = phone && whole && (counts || !!gone);
    const its: Note = { below, outs: apart ? {} : outs, ...(!gone && { answers, ...(whole && { filled, ...(!counts && { quiet }) }) }) };
    const words = said && <StepNote {...said} {...its} steady part={whole && (phone || below || its.filled || its.quiet) ? undefined : 'row'} />;
    return {
      key, id, alone, late, steady: true, name: said?.children ?? '', links: !phone && ways.length > 0, outs: said && apart ? waysOf(ways, phone) : undefined,
      sentence: <div className={gone ? 'wl-page-around__held' : undefined}>{gone && <div className="wl-page-around__held-was" aria-hidden="true">{gone.said}</div>}<div className={gone ? 'wl-page-around__held-now' : undefined}>{words}</div></div>,
      presses: gone ? [<Button key="gone" kind="quiet" icon={gone.press.icon ?? undefined} press={gone.press.press} onPress={() => {}} gone>{gone.press.label}</Button>] : counts && quiet ? [press('quiet', quiet)] : undefined,
    };
  };
}
