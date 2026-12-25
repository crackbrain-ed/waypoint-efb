// What becomes of the imported history when the network's ID is changed or left out: the core asks before it does either.
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { say } from '../../wire/names.ts';
import type { Held } from './useHeld.ts';

export function HistoryQuestion({ press, answer }: { press: 'hist.question.change' | 'hist.question.skip'; answer: NonNullable<Held['answer']> }) {
  return (
    <Dialog title={say('You have imported {network} history')} onClose={() => answer(null)} actions={[
      { text: "Don't change the ID", press: 'hist.question.leave', onPress: () => answer(null) },
      { text: 'Remove the imported history', press, danger: true, onPress: () => answer('remove') },
      { text: 'Keep it', press, main: true, onPress: () => answer('keep') },
    ]}>{say('It was read for the {network} ID you had. Keep it in your figures, or remove it. Your recorded flights stay either way.')}</Dialog>
  );
}
