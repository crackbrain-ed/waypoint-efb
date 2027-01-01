// "This is not right" on how a flight ended: the open correction, and its two presses. The debrief and the page of a flight use it.
import { useState, type ReactNode } from 'react';
import { askOf, chosen, endLines, formOf, sentOf, type EndAbove, type EndForm } from '../../stage/debrief/endSaid.ts';
import type { EndAs, EndTold } from '../../state.ts';
import { EndAsk, type EndLines } from '../../ui/lib/endSaid.tsx';
import type { Actions } from '../../wire/actions.ts';

export interface EndFix { lines: EndLines; lost: boolean; open: boolean; onOpen: () => void }
/** `told`: null while its question is open, and before it is read. `again` reads the flight anew. */
export function useEndFix(flight: string, told: EndTold | null, { actions, lost, again, above }: { actions: Actions; lost: boolean; again: () => void; above?: EndAbove }): { end: EndFix | null; ask: ReactNode } {
  const [form, setForm] = useState<EndForm | null>(null), [refused, setRefused] = useState<string | null>(null), [busy, setBusy] = useState<'fix.save' | 'fix.undo' | null>(null);
  if (!told) return { end: null, ask: null };
  const open = form?.flight === flight, close = () => setForm(null), change = (now: Partial<EndForm>) => { setRefused(null); setForm({ ...form!, ...now }); };
  const send = async (id: 'fix.save' | 'fix.undo') => {
    setBusy(id);
    setRefused(null);
    const went = await (id === 'fix.save' ? actions.press(id, sentOf(form!, told)) : actions.press(id, { flight }));
    setBusy(null);
    if (went.end === 'done') { close(); again(); }
    else if (went.end === 'refused') setRefused([went.says, went.fix].filter(Boolean).join(' '));
  };
  return {
    end: { lines: endLines(told, above), lost, open, onOpen: () => { setRefused(null); setForm(formOf(flight, told)); } },
    ask: open && <EndAsk ask={askOf(form!, told)} refused={refused} busy={busy} lost={lost} onEnd={(id) => change(chosen(form!, id as EndAs, told))} onAirport={(airport) => change({ airport, ended: true })}
      onReport={(id) => change({ report: id as EndForm['report'], reported: true })} onSave={() => void send('fix.save')} onUndo={() => void send('fix.undo')} onClose={close} />,
  };
}
