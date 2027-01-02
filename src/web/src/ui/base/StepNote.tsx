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
  /** Where a page has a place of its own for the button: its words there, its presses here. Left out it draws both. */
  part?: 'words' | 'presses';
  /** The button stands under the words on a PC too, first in the row of the answers. */
  below?: boolean;
}

const press = (kind: 'filled' | 'quiet' | 'link', { press: id, label, icon, ...p }: StepPress, small = false): ReactNode => <Button kind={kind} start={kind === 'link' && !small} beside={small} icon={icon ?? undefined} press={id} key={`${id} ${label}`} {...p}>{label}</Button>;

const name = (r: StepRow) => <span className="wl-step-note__small">{r.name}</span>, text = (r: StepRow) => <span className={`wl-step-note__text${r.quiet ? ' wl-step-note__small' : ''}`}>{r.text}</span>;
/** Whether its presses take a place of their own: on a phone the links stand there too. */
export const hasPresses = ({ filled, quiet, answers, outs }: Pick<StepNoteProps, 'filled' | 'quiet' | 'answers' | 'outs'>, phone: boolean): boolean => !!filled || !!quiet || (phone && !!(answers?.length || outs?.on?.length || outs?.without?.length || outs?.stop?.length));

/** So many letters stand beside each other on a phone, the sign of a link as three of them; more would break, so they stand under each other. */
const PAIR = 35;

/**
 * One state of a step: what happened or what to do, why and what comes next, one filled button at most, and the ways out as links. The button is at
 * the right on a PC, with the links under the words; on a phone it stands under the words, and the links under it.
 */
export function StepNote({ filled, quiet, answers = [], outs = {}, rows = [], part, below, children = '', ...said }: StepNoteProps) {
  const phone = usePhone(), links = [...(outs.on ?? []), ...(outs.without ?? []), ...(outs.stop ?? [])], ways = links.length > 0 && <span className="wl-step-note__outs">{links.map((p) => <span className="wl-step-note__out" key={`${p.press} ${p.label}`}>{press('link', p, phone)}</span>)}</span>;
  // A lone link of a note that stands whole takes the place the button would have.
  const beside = !part && !below && !filled && !quiet && !answers.length && links.length === 1, letters = [filled, quiet, ...links].reduce((n, p) => n + (p?.label.length ?? 0), 0) + (links[0]?.icon ? 3 : 0), pair = !answers.length && [filled, quiet, links.length === 1].filter(Boolean).length === 2 && links.length < 2 && letters <= PAIR;
  // The line can begin right under them: they keep their whole height, where another row may move up to them.
  const last = phone && !pair && !(answers.length && quiet) && (part === 'presses' || !!outs.stop?.length);
  const several = answers.map((p) => press('quiet', p)), row = below && filled ? [press('filled', filled), ...several] : several, under = phone || beside ? null : row.length ? <span className="wl-score-parts"><span className="wl-app-shell__presses">{row}</span>{ways}</span> : ways;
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
  const presses = (phone || !below) && (beside || hasPresses({ filled, quiet, answers, outs }, phone)) && (
    <div className="wl-step-note__presses" data-pair={(phone && pair) || undefined} data-last={last || undefined}>{filled && press('filled', filled)}{phone && several}{!several.length && quiet && press('quiet', quiet)}{(phone || beside) && ways}{several.length > 0 && quiet && press('quiet', quiet)}</div>
  );
  if (part) return part === 'words' ? words : presses || null;
  return <div className="wl-step-note"><div>{words}</div>{presses}</div>;
}
