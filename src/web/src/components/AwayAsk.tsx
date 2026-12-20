import type { PlanPost } from '../answer.ts';
import type { AwayBar, AwayPressed } from '../away.ts';
import { AskBar, type AskAction } from './AskBar.tsx';

/** A time away from VATSIM in the bar. */
export function AwayAsk({ bar, busy, post, onCopy }: { bar: AwayBar; busy: boolean; post: (what: PlanPost) => void; onCopy: (text: string) => void }) {
  const action = ({ words, what, icon }: AwayPressed, primary = false): AskAction => ({ words, icon, primary, disabled: busy, go: () => post(what) });
  return (
    <AskBar tool="vpilot" icon="headset" tint="indigo" id="away" title={bar.title} line={bar.line} reads={bar.reads} ticks={bar.ticks} copies={bar.copies} onCopy={onCopy}
      waits={bar.waits ?? (!bar.main && !bar.others && !bar.copies)}
      actions={bar.main ? [action(bar.main, true)] : []} ways={bar.others?.map((o) => action(o))} />
  );
}
