// The app for the tablet inside the sim: how it stands, and the one press that fits. On the PC only.
import { TRY_AGAIN } from '../phrases.ts';
import type { tablet as reader } from '../wire/select.ts';
import { tablet } from '../wire/select.ts';
import { unreadRow, type RowPress, type SettingRow } from './settings.ts';

export type TabletView = Parameters<typeof reader.state>[0];
const LABEL = "In the sim's tablet", KEY = 'tablet-app';

/** MSFS runs, or nothing says whether it does: then wayPoint doesn't say that it does. */
const waits = ({ unsure }: TabletView, does: string) => (unsure
  ? `wayPoint doesn't know if MSFS is running. wayPoint ${does} the app when MSFS is closed.`
  : `MSFS is running. wayPoint ${does} the app when MSFS is closed.`);

export function tabletWords(view: TabletView): string {
  const now = tablet.state(view);
  switch (now) {
    case 'off': return "Show wayPoint in the tablet inside MSFS 2024. wayPoint adds one small app to your Community folder. An icon in the sim's toolbar comes with it.";
    case 'adds': case 'updates': case 'removes': return waits(view, now);
    case 'added': return 'Added. MSFS shows it after its next start.';
    case 'notFound': return `wayPoint can't find your Community folder.${view.removing ? ' It removes the app once the folder is there.' : ''}`;
    case 'foreign': return `A folder named ${view.folder} is there and is not wayPoint's. wayPoint leaves it alone.`;
    case 'failed': return `Windows did not let wayPoint write there: ${(tablet.reason(view) ?? '').replace(/\.$/, '')}.`;
    case 'someLeft': return "Removed. Some files in that folder are not wayPoint's. They were left.";
    case 'leftOut': return "This copy of wayPoint doesn't hold the app for the tablet.";
  }
}

const button = (press: string, text: string): RowPress => ({ press, args: {}, text, name: `${text}: ${LABEL}` });
export function tabletRows(view: TabletView | null, why: string | null): SettingRow[] {
  if (!view) return [unreadRow(KEY, LABEL, why, 'set.tablet.read')];
  const now = tablet.state(view), { wanted } = view;
  const remove = now === 'added' || now === 'updates' || (wanted && ['foreign', 'failed', 'leftOut'].includes(now));
  const main = now === 'off' || now === 'someLeft' ? button('set.tablet.add', 'Add to the tablet')
    : now === 'adds' ? button('set.tablet.remove', 'Stop')
      : now === 'notFound' ? button('set.tablet.folder', 'Choose the folder')
        : now === 'failed' ? button(wanted ? 'set.tablet.add' : 'set.tablet.remove', TRY_AGAIN)
          : remove ? button('set.tablet.remove', 'Remove') : null;
  return [{
    key: KEY, label: LABEL, wide: true, note: tabletWords(view), ...(remove && { more: 'Remove it here before you uninstall wayPoint.' }),
    ...(main && { control: { kind: 'button', quiet: true, ...main } }), ...(remove && now === 'failed' && { links: [button('set.tablet.remove', 'Remove')] }),
  }];
}
