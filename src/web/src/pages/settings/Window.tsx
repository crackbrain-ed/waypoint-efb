// Window: what wayPoint's own window does, and the PC it runs on.
import { windowRows } from '../../stage/setWindow.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import type { GroupProps } from './group.ts';
import { SetRows, whereOf } from './SetRows.tsx';

export function Window(group: GroupProps) {
  const { held, page: { actions } } = group;
  if (!held.view) return null;
  const press = (key: string, id: string, _: unknown, value: unknown) => {
    if (id === 'set.window.onTop' || id === 'set.window.keepAwake' || id === 'set.window.closeToTray' || id === 'set.window.startWithWindows') void held.save(key, ({ view: { version } }) => actions.press(id, { version, on: value === true }));
  };
  return <div data-v="set.rows"><RowGroup title="Window"><SetRows group={group} rows={windowRows(group.page.told, held.view, whereOf(group))} onPress={press} /></RowGroup></div>;
}
