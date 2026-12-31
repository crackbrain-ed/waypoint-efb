// The debrief for the check of the maps: the flight that has just ended in all its states, a stored one, and the menu of a note.
import type { Scene } from '../coverage.ts';
import { openDebrief } from '../debrief.ts';
import { debriefViews, unreadViews, whole, type DebriefView } from '../debriefViews.ts';
import { document } from '../dom.ts';

/** The one where the real track can still be fetched. */
const compare = (): DebriefView => ({ ...debriefViews.done(), debrief: whole((d) => { Object.assign(d.real!, { source: 'fr24', profile: null, lines: [], compare: { state: 'available', credits: 8 } }); }) });
/** wayPoint can send the report itself. */
const canSend = (): DebriefView => { const view = debriefViews['your turn'](); view.told.flight!.report!.canSend = true; return view; };

export default async function debrief(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries({ ...debriefViews, compare, canSend, unread: unreadViews.unread })) {
    const { page, end } = await openDebrief(view(), { lock: { here: place } }), add = (what: string) => scenes.push({ name: `debrief, ${name}, ${what} on ${place}`, place, markup: document.body.outerHTML });
    add('whole');
    // What is one press away: the list of each value, the menu of a note, and the question before a flight without its report.
    for (const id of ['more.value', 'deb.muteMenu']) for (let i = 0; i < page.all(`[data-press="${id}"]`).length; i++) {
      page.click(page.all(`[data-press="${id}"]`)[i]);
      add(`${id} ${i}`);
      page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
    }
    if (page.all('[data-press="fix.open"]').length) { page.click(page.find('[data-press="fix.open"]')); add('the correction'); page.click(document.querySelector<HTMLElement>('[data-press="fix.close"]')!); }
    if (name === 'your turn' || name === 'canSend') { page.click(page.all('[data-press="deb.done"]')[0]); add('the question'); }
    end();
  }
  return scenes;
}
