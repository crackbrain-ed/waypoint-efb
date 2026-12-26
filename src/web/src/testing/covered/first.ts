// The first start for the check of the maps, on the PC and on a phone: each question, the picks, and what is asked about imported history.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { openFirst, openView } from '../firstLine.ts';
import { firstViews } from '../firstViews.ts';

export default async function first(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const [name, view] of Object.entries(firstViews)) for (const place of ['pc', 'device'] as const) {
    if (place === 'device' && name === 'name') continue;
    const make = () => {
      const told = view();
      if (place === 'device' && !told.device) {
        Object.assign(told, { device: true }, told.view.apps!.canChange = false);
        delete told.view.callMe;
      }
      return told;
    };
    if (place === 'pc' && make().device) continue;
    const { page, end } = await openView(make), add = (what: string) => scenes.push({ name: `First start, ${name}${what}, on ${place}`, place, markup: document.body.innerHTML });
    add('');
    const where = page.all('[data-press="acct.where"]')[0];
    if (where) { page.click(where); add(', where it stands'); }
    end();
  }
  for (const how of ['Next', 'Skip']) {
    const told = firstViews.network();
    Object.assign(told.view, { vatsim: 'saved', vatsimId: '100' });
    const { title, press, write, end } = await openFirst(told, { imported: true });
    for (let i = 0; i < 8 && title() !== 'Your ExNet ID'; i++) await press('Next');
    if (how === 'Next') write('200');
    await press(how);
    scenes.push({ name: `First start, the question of the history, ${how}`, place: 'pc', markup: document.body.innerHTML });
    if (how === 'Next') {
      await press('Keep it');
      scenes.push({ name: 'First start, the past flights', place: 'pc', markup: document.body.innerHTML });
    }
    end();
  }
  return scenes;
}
