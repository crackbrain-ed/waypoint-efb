// How a flight ended, and the way to correct it. The debrief and the page of a flight both draw it. It has no words of its own.
import { Button } from '../base/Button.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Choice, type Option } from '../form/Choice.tsx';
import { LineOrBox, type SelectBoxProps } from '../form/SelectBox.tsx';
import { TextField } from '../form/TextField.tsx';
import { Dialog } from '../overlay/Dialog.tsx';

export interface EndLines { title: string; rows: { id: string; name: string | null; seen: string | null }[]; /** Who said so, and when. */ said: string | null; fix: string }
/** `airport` and `report`: null where there is nothing to say of them. */
export interface EndAskView {
  title: string; note: string;
  end: { label: string; value: string | null; options: { id: string; text: string }[]; words: SelectBoxProps['words']; placeholder: string };
  airport: { label: string; hint: string; value: string } | null;
  report: { label: string; value: string | null; options: [Option, Option] } | null;
  save: string; undo: string | null; close: string;
}

export const EndSaid = ({ lines: { rows, said, fix }, lost, open, onOpen }: { lines: EndLines; lost: boolean; open: boolean; onOpen: () => void }) => (
  <div className="wl-page-logbook__group">
    {rows.map((r) => <p key={r.id}>{r.name && <><b>{r.name}</b> </>}{r.seen}</p>)}
    {said && <p className="wl-page-logbook__quiet">{said}</p>}
    <div><Button kind="link" press="fix.open" opens={open} disabled={lost} onPress={onOpen}>{fix}</Button></div>
  </div>
);

export interface EndAskProps {
  ask: EndAskView;
  refused: string | null;
  /** The press that is on its way. */
  busy: 'fix.save' | 'fix.undo' | null;
  lost: boolean;
  onEnd: (id: string) => void;
  onAirport: (code: string) => void;
  onReport: (id: string) => void;
  onSave: () => void;
  onUndo: () => void;
  onClose: () => void;
}
export function EndAsk({ ask: { title, note, end, airport, report, save, undo, close }, refused, busy, lost, onEnd, onAirport, onReport, onSave, onUndo, onClose }: EndAskProps) {
  const off = lost || busy !== null;
  return (
    <Dialog title={title} onClose={busy ? undefined : onClose} actions={[
      { text: close, press: 'fix.close', disabled: busy !== null, onPress: onClose },
      ...(undo ? [{ text: undo, press: 'fix.undo', busy: busy === 'fix.undo', disabled: off, onPress: onUndo }] : []),
      { text: save, press: 'fix.save', main: true, busy: busy === 'fix.save', disabled: off, onPress: onSave },
    ]}>
      <div className="wl-page-around__report">
        <p>{note}</p>
        <div className="wl-page-insights__usual"><LineOrBox label={end.label} placeholder={end.placeholder} value={end.options.find((o) => o.id === end.value)} options={end.options} words={end.words} press="fix.end" onPick={onEnd} /></div>
        {airport && <TextField label={airport.label} hint={airport.hint} value={airport.value} kind="code" most={4} press="fix.airport" onType={onAirport} />}
        {report && <Choice boxed label={report.label} value={report.value} options={report.options} press="fix.report" onPick={onReport} />}
        {refused && <Sentence tone="failed" icon="needs-you">{refused}</Sentence>}
      </div>
    </Dialog>
  );
}
