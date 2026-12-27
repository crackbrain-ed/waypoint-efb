// Plugins: what wayPoint may use, in the groups of the catalogue.
import { useEffect, useRef } from 'react';
import { overPlugins, pluginGroups, unknownKinds } from '../../stage/plugins.ts';
import { Button } from '../../ui/base/Button.tsx';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import type { GroupProps } from './group.ts';
import { useRows } from './useRows.tsx';

export function Plugins(props: GroupProps) {
  const { told, draw, press } = useRows(props, 'plugins');
  // Told once, for who builds a plugin: the row shows nothing of it.
  const warned = useRef(new Set<string>()), odd = told && unknownKinds(told.catalogue).join();
  useEffect(() => {
    for (const kind of odd ? odd.split(',') : []) if (!warned.current.has(kind)) { warned.current.add(kind); console.warn(`A plugin has a setting of the kind "${kind}", which this page does not know.`); }
  }, [odd]);
  if (!told) return null;
  const groups = pluginGroups(told), over = overPlugins(groups), parts = groups.map(({ id, title, note, end, rows }) => ({
    title, note, rows: draw(rows, { control: 'plg.use', version: 'plg.version' }),
    end: end && <Button kind="link" press={end.press} name={end.name} onPress={() => press(id, end.press, end.args)}>{end.text}</Button>,
  }));
  return <div data-v="plg.rows"><RowGroup title="Plugins" parts={parts}>{parts.length === 0 ? <li className="wl-page-settings__none">wayPoint has no plugins to show.</li> : over.length > 0 && draw(over)}</RowGroup></div>;
}
