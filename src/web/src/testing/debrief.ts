// A debrief under jsdom: the flight that has just ended on Fly, or a stored one as the pilot opens it, from the Logbook.
import type { Options } from './dom.ts';
import type { DebriefView, UnreadView } from './debriefViews.ts';
import { openLine } from './line.ts';
import { historyAt, twenty } from './logbookViews.ts';
import { openLogbook, settle } from './logbook.ts';

type More = NonNullable<Parameters<typeof openLine>[1]> & Partial<Options>;

export async function openDebrief({ told, debrief, own, ...of }: DebriefView | UnreadView, options: More = {}) {
  const read = { debrief: () => (debrief ? Promise.resolve(structuredClone(debrief)) : Promise.reject(new Error((of as UnreadView).unread))), ...options };
  if (own) {
    const line = await openLine(told, read);
    // The page opens where the one before it was left.
    line.page.click(line.page.button('Fly'));
    await settle();
    return line;
  }
  const line = await openLogbook({ told, insights: twenty({}), history: historyAt() }, 'Insights', read);
  line.page.click(line.page.find('[data-press="ins.last.open"]'));
  for (const end = Date.now() + 20_000; Date.now() < end && !line.page.all('.wl-app-shell__line > *').length;) await settle();
  return { ...line, end: () => { line.page.click(line.page.button('Fly')); line.end(); } };
}
