// Logbook: the backups of the flights, and the way to the history.
import { useContext, useEffect, useRef, useState } from 'react';
import { PlacesContext } from '../../components/NavRail.tsx';
import { backupRows, noticeKey } from '../../stage/setBackup.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import type { GroupProps } from './group.ts';
import { SetRows, whereOf } from './SetRows.tsx';
import { useAnswer } from './useAnswer.ts';

/** While a copy is made the page looks until it is there. */
const LOOK = 1000;

export function Backup(group: GroupProps) {
  const { held, page: { actions: { press: send }, lost, told } } = group, where = whereOf(group), go = useContext(PlacesContext);
  const { view, why, read, change } = useAnswer(where !== 'tablet' && !lost ? (turn) => send('set.backup.read', { turn }) : null, held.run);
  const [back, setBack] = useState<number | null>(null), said = noticeKey(told), making = view?.state === 'making';
  const heard = useRef(said);
  // The core has something new to say of a backup.
  useEffect(() => {
    if (heard.current === said) return;
    heard.current = said;
    read();
  }, [read, said]);
  useEffect(() => {
    if (!making) return;
    const id = window.setInterval(read, LOOK);
    return () => window.clearInterval(id);
  }, [making, read]);
  const press = async (key: string, id: string, args: Record<string, unknown>, value: unknown) => {
    switch (id) {
      case 'set.backup.read': return read();
      case 'set.backup.on': return void change(key, () => send('set.backup.on', { on: value === true }));
      case 'set.backup.again': case 'set.backup.leave': case 'set.backup.folder': return void change(key, () => send(id));
      case 'set.backup.use': {
        const out = await change(key, () => send('set.backup.use', { at: args.at as string }));
        if (out.end === 'done') setBack(args.flights as number);
        return;
      }
      case 'set.toLogbook': return go('logbook');
    }
  };
  return (
    <div data-v="set.rows" data-act={making ? 'act.backup' : undefined}>
      <RowGroup title="Logbook"><SetRows group={group} rows={backupRows({ view, why, where, back })} onPress={(...all) => void press(...all as Parameters<typeof press>)} /></RowGroup>
    </div>
  );
}
