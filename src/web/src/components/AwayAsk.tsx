import type { PlanPost } from '../answer.ts';
import type { AwayBar, AwayPressed } from '../away.ts';
import { BarFrame } from './ActionBar.tsx';
import { AskBar, type AskAction } from './AskBar.tsx';
import { Icon } from './Icon.tsx';

interface AwayProps { bar: AwayBar; busy: boolean; post: (what: PlanPost) => void; onCopy: (text: string) => void }

/** The same while Dispatch runs, where the page has no bar of its own. */
export function AwayBarAlone(props: AwayProps) {
  const { bar, busy, post } = props;
  if (!bar.quiet) return <BarFrame><AwayAsk {...props} /></BarFrame>;
  return (
    <BarFrame quiet>
      <p className="wp-action-bar__next">
        <span className="wp-action-bar__icon"><Icon name="globe" /></span><span className="wp-action-bar__text">{bar.line}</span>
      </p>
      {bar.main && (
        <div className="wp-action-bar__actions">
          <button type="button" className="wp-button wp-button--ghost" disabled={busy} onClick={() => post(bar.main!.what)}>{bar.main.words}</button>
        </div>
      )}
    </BarFrame>
  );
}

/** A time away from VATSIM in the bar. */
export function AwayAsk({ bar, busy, post, onCopy }: AwayProps) {
  const action = ({ words, what, icon }: AwayPressed, primary = false): AskAction => ({ words, icon, primary, disabled: busy, go: () => post(what) });
  return (
    <AskBar tool="vpilot" icon="headset" tint="indigo" id="away" title={bar.title} line={bar.line} reads={bar.reads} ticks={bar.ticks} copies={bar.copies} none="not known" onCopy={onCopy}
      waits={bar.waits ?? (!bar.main && !bar.others && !bar.copies)}
      actions={bar.main ? [action(bar.main, true)] : []} ways={bar.others?.map((o) => action(o))} />
  );
}
