// What is wrong with wayPoint itself while a flight is open: the flight is not saved, or the file of the settings can't be read. It stands
// until it is over, and goes by itself.
import type { Snapshot } from '../state.ts';
import { banners } from '../viewModel.ts';
import type { StageSentence } from './sentence.ts';
import { settingsUnread } from './settings.ts';

/** Without the settings nobody knows which service is switched on. */
export const UNREAD = { title: "Your settings can't be read", body: 'No service is asked until they can.' } as const;

/** That the flight is not saved, in one line: it stands under the sentence of a page that has lost the core, as nobody can say it is over. */
export const notSaved = (s: Snapshot): string | undefined => banners({ ...s, backup: undefined }, false, false).map((b) => `${b.title}. ${b.body}`)[0];

/** Of the two the flight comes first, and the other stands under it: neither hides the other. */
export function trouble(s: Snapshot): StageSentence | null {
  // A backup is the start page's, so here its line does not take the place of this one.
  const all = [...banners({ ...s, backup: undefined }, false, false), ...(settingsUnread(s) ? [UNREAD] : [])], [first, other] = all;
  return first ? { tone: 'failed', icon: 'failed', text: `${first.title}.`, second: [first.body, other && `${other.title}. ${other.body}`].filter(Boolean).join(' ') } : null;
}
