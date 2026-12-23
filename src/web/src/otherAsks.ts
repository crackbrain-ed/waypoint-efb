// The asks that are not the core's plan: the page's own to start the sim, and a time away from VATSIM. Pure.
import type { PlanPost } from './answer.ts';
import { asksAgain } from './askPlace.ts';
import type { AskAction, AskProps } from './askProps.ts';
import type { AwayBar, AwayPressed } from './away.ts';
import { SIM, withRole } from './tools.ts';

/** It closes by itself when the sim connects. Its press launches nothing. */
export const simAskProps = (title: string, onDismiss: () => void): AskProps => ({
  tool: SIM, id: 'sim-ask-title', title, icon: 'sim', tint: 'slate', line: 'wayPoint keeps listening for it.', close: 'wayPoint will see it',
  actions: [{ words: 'Not this time', icon: 'skipped', go: onDismiss }],
});

export function awayAskProps(bar: AwayBar, { busy, post, onCopy }: { busy: boolean; post: (what: PlanPost) => void; onCopy: (text: string) => void }): AskProps {
  const action = ({ words, what, icon }: AwayPressed, primary = false): AskAction => ({ words, icon, primary, disabled: busy, again: asksAgain(what), go: () => post(what) });
  return {
    tool: withRole('client'), icon: 'headset', tint: 'indigo', id: 'away', title: bar.title, line: bar.line, reads: bar.reads, ticks: bar.ticks, copies: bar.copies, none: 'not known', onCopy,
    waits: bar.waits ?? (!bar.main && !bar.others && !bar.copies),
    actions: bar.main ? [action(bar.main, true)] : [], ways: bar.others?.map((o) => action(o)),
  };
}
