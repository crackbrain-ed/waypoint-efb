// The rows of a group, drawn with what the page knows of them: what is being saved, why a change was not made. A link leads to a page outside.
import type { SettingRow } from '../../stage/settings.ts';
import { Button } from '../../ui/base/Button.tsx';
import { SettingRows, type SettingRowsProps } from '../../ui/form/SettingRows.tsx';
import type { ArgsOf } from '../../wire/presses/index.ts';
import { useOutside } from '../outside.tsx';
import type { GroupProps } from './group.ts';

export function SetRows({ rows, group: { held, page: { actions } }, onPress, onMove, onPins }: { rows: readonly SettingRow[]; group: GroupProps; onPress: SettingRowsProps['onPress']; onMove?: SettingRowsProps['onMove']; onPins?: SettingRowsProps['onPins'] }) {
  const outside = useOutside(actions);
  return (
    <SettingRows rows={rows} busy={held.busy} said={held.said} done={held.done} kept={held.kept} words={{ saving: 'Saving', saved: 'Saved' }} onPress={onPress} onMove={onMove} onPins={onPins}
      link={(link) => {
        const { page } = link as typeof link & ArgsOf<'set.page'>[0];
        // The tablet's own browser can't show it: the PC opens it.
        return __TABLET__ ? <Button kind="link" icon="external" press="set.page" onPress={() => void outside('set.page', { page })}>{link.words}</Button>
          : <a className="wl-button wl-button--link" data-press="set.page" href={link.url} target="_blank" rel="noreferrer">{link.words}</a>;
      }} />
  );
}

/** Where this page stands, for the rows. */
export const whereOf = ({ page }: GroupProps) => (__TABLET__ ? 'tablet' : page.place);
