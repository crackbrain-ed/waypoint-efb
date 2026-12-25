import { Sentence } from '../base/Sentence.tsx';
import { Row } from '../form/Row.tsx';
import { Switch } from '../form/Switch.tsx';
import { TextField } from '../form/TextField.tsx';
import { Dialog } from './Dialog.tsx';

interface Press { text: string; press: string; onPress: () => void }
export interface ResetAskProps {
  title: string;
  says: string;
  /** What goes, what stays. An empty one is not drawn. */
  lists: readonly { title: string; lines: readonly string[] }[];
  copy: { on: boolean; label: string; note: string; press: string; onPress: (on: boolean) => void };
  /** The word that must be typed first. The page compares it. */
  word?: { label: string; press: string; onType: (typed: string) => void };
  /** Why it was refused, or why it can't be done now. */
  fault?: string;
  /** What happens now that it is done. */
  note?: string;
  busy?: boolean;
  /** It was done: nothing can be pressed any more. */
  over?: boolean;
  keep: Press;
  go: Press & { disabled?: boolean };
}

/** The question before something is taken away for good: what goes and what stays, a copy first, and a word to type. */
export function ResetAsk({ title, says, lists, copy, word, fault, note, busy = false, over = false, keep, go }: ResetAskProps) {
  const closed = busy || over;
  return (
    <Dialog title={title} onClose={closed ? undefined : keep.onPress} actions={[{ ...keep, disabled: closed }, { ...go, danger: true, busy, disabled: over || go.disabled }]}>
      <div className="wl-reset-ask">
        <p>{says}</p>
        {lists.filter(({ lines }) => lines.length).map(({ title: name, lines }) => (
          <div key={name}>
            <h3 className="wl-reset-ask__title">{name}</h3>
            <ul>{lines.map((line) => <li className="wl-reset-ask__line" key={line}>{line}</li>)}</ul>
          </div>
        ))}
        <ul><Row label={copy.label} note={copy.note}><Switch on={copy.on} press={copy.press} disabled={closed} onPress={copy.onPress} /></Row></ul>
        {word && <TextField label={word.label} press={word.press} disabled={closed} onType={word.onType} onSave={() => { if (!go.disabled) go.onPress(); }} />}
        {fault && <Sentence tone="caution" icon="needs-you">{fault}</Sentence>}
        {note && <Sentence tone="working" work>{note}</Sentence>}
      </div>
    </Dialog>
  );
}
