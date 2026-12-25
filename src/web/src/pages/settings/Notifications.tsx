// Notifications: one switch for each that Windows shows. A phone may change them too.
import { useState } from 'react';
import { notifyRows, SAMPLES } from '../../stage/setNotify.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import type { ArgsOf } from '../../wire/presses/index.ts';
import type { GroupProps } from './group.ts';
import { SetRows } from './SetRows.tsx';

export function Notifications(group: GroupProps) {
  const { held, page: { actions } } = group, [open, setOpen] = useState<ReadonlySet<string>>(new Set());
  if (!held.view) return null;
  const press = (key: string, id: string, args: Record<string, unknown>, value: unknown) => {
    if (id === 'set.notify.samples') setOpen(open.has(SAMPLES) ? new Set() : new Set([SAMPLES]));
    if (id === 'set.notify') void held.save(key, ({ view: { version } }) => actions.press('set.notify', { version, which: args.which as ArgsOf<'set.notify'>[0]['which'], on: value === true }));
  };
  const { rows, flight, foot } = notifyRows(held.view, open), draw = (some: typeof rows) => <SetRows group={group} rows={some} onPress={press} />;
  return <div data-v="set.rows"><RowGroup title="Notifications" parts={[{ title: 'In flight', note: foot, rows: draw(flight) }]}>{draw(rows)}</RowGroup></div>;
}
