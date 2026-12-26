import { useSyncExternalStore } from 'react';
import { countdownOf } from '../../stage/dialogs.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import type { Actions } from '../../wire/actions.ts';
import type { SentId } from '../../wire/presses/index.ts';
import type { Told } from '../registry.ts';

/** A countdown goes on under a dialog and under a panel of "More", which have the page behind it out of reach: its button stands here too. */
export function Counting({ told, lost, actions }: { told: Told; lost: boolean; actions: Actions }) {
  const shown = countdownOf(told, lost), refusal = useSyncExternalStore(actions.subscribe, () => (shown ? actions.refusal(shown.press) : null));
  if (!shown) return null;
  // The model names a press of the maps with what it is sent with.
  const press = actions.press as (id: SentId, args: unknown) => Promise<unknown>;
  return (
    <div className="wl-page-around__counting">
      <Sentence tone="caution" icon="needs-you" second={shown.second}>{shown.text}</Sentence>
      <Button kind="quiet" press={shown.press} onPress={() => void press(shown.press, shown.args)}>{shown.label}</Button>
      {refusal && <Sentence tone="failed" icon="needs-you">{refusal.says}</Sentence>}
    </div>
  );
}
