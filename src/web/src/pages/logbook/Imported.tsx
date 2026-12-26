// The sessions that were brought in, apart from the flights: each with its mark, so many at a time.
import { useState } from 'react';
import { importedRows, list, PAGE } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { FlightList } from '../../ui/data/FlightList.tsx';
import type { TabProps } from './tab.ts';
import { useNames } from './useNames.ts';

export function Imported({ view }: Pick<TabProps, 'view'>) {
  const [shown, setShown] = useState(PAGE), names = useNames(), rows = view.imported?.rows ?? [];
  if (!rows.length) return null;
  return (
    <section aria-label={list.imported} data-v="log.imported">
      <FlightList rows={importedRows(rows.slice(0, shown), view.today, names)} press="log.open" onOpen={() => {}} />
      {rows.length > shown && <Button kind="quiet" press="log.more" onPress={() => setShown(shown + PAGE)}>{list.more}</Button>}
    </section>
  );
}
