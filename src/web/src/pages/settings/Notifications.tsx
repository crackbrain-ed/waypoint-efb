// Notifications: where they appear, a test of it, and one switch for each. A phone may change the switches too, but not the place and not the sound.
import { useState } from 'react';
import { notifyRows, SAMPLES, type Placed } from '../../stage/setNotify.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import type { ArgsOf } from '../../wire/presses/index.ts';
import type { GroupProps } from './group.ts';
import { SetRows, whereOf } from './SetRows.tsx';
import { useAnswer } from './useAnswer.ts';

/** How often the page looks whether MSFS can show one: it changes by itself. */
const LOOK = 3000;

export function Notifications(group: GroupProps) {
  const { held, page: { actions, lost } } = group, where = whereOf(group), send = actions.press, [open, setOpen] = useState<ReadonlySet<string>>(new Set());
  const sim = useAnswer(where === 'pc' && !lost ? (turn) => send('set.notify.read', { turn }) : null, held.run, () => LOOK);
  const [sent, setSent] = useState<Placed['sent']>(null), [sending, setSending] = useState(false);
  if (!held.view) return null;
  const press = (key: string, id: string, args: Record<string, unknown>, value: unknown) => {
    if (id === 'set.notify.samples') setOpen(open.has(SAMPLES) ? new Set() : new Set([SAMPLES]));
    if (id === 'set.notify') void held.save(key, ({ view: { version } }) => send('set.notify', { version, which: args.which as ArgsOf<'set.notify'>[0]['which'], on: value === true }));
    if (id === 'set.notify.sound') void held.save(key, ({ view: { version } }) => send(id, { version, on: value === true }));
    if (id === 'set.notify.where') {
      setSent(null);
      void held.save(key, ({ view: { version } }) => send(id, { version, where: value as ArgsOf<'set.notify.where'>[0]['where'] }));
    }
    if (id === 'set.notify.test') {
      setSent(null);
      setSending(true);
      const going = send(id);
      void held.run(key, going).then(() => going).then((out) => { if (out.end === 'done') setSent(out.answer); }).finally(() => setSending(false));
    }
    if (id === 'set.notify.read') sim.read();
    if (id === 'set.tablet.add') void held.run(key, send(id)).then(sim.read);
  };
  const { rows, flight } = notifyRows(group.page.told, held.view, open, where, { sim: lost ? null : sim.view, why: sim.why, sent, sending }), draw = (some: typeof rows) => <SetRows group={group} rows={some} onPress={press} />;
  return <div data-v="set.rows"><RowGroup title="Notifications" parts={[{ title: 'In flight', rows: draw(flight) }]}>{draw(rows)}</RowGroup></div>;
}
