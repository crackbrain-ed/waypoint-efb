import { AskBar } from './AskBar.tsx';

/** It closes by itself when the sim connects. Its buttons launch nothing. */
export function SimAsk({ title, onDismiss }: { title: string; onDismiss: () => void }) {
  return (
    <AskBar tool="msfs2024" id="sim-ask-title" title={title} icon="sim" tint="slate" line="wayPoint keeps listening for it." close="wayPoint will see it"
      actions={[{ words: 'Not this time', go: onDismiss }]} />
  );
}
