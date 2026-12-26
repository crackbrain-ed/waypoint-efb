import { sleep } from './edge.mjs';

/**
 * Stops of the line closer than a finger is wide: the list that opens has a press for each of the others, and each opens the list of that stop.
 * One of each crowd is pressed as a finger presses it, in the middle of the crowd. `small` gives what is too small for a finger while a list is open.
 */
export async function crowded(page, small) {
  let count = 0;
  const problems = [], stop = (id) => `document.querySelector('.wl-line__press[data-stop="${id}"]')`, over = `[...document.querySelectorAll('.wl-popover, .wl-bottom-sheet')].at(-1)`;
  // What lies over the page already covers its line.
  if (await page.evaluate(`!!document.querySelector('.wl-popover, .wl-bottom-sheet, .wl-dialog')`)) return { count, problems };
  for (const crowd of await page.evaluate(`[...new Set([...document.querySelectorAll('.wl-line__press[data-crowd]')].map((e) => e.dataset.crowd))].map((c) => c.split(' '))`)) {
    count++;
    const names = await page.evaluate(`${JSON.stringify(crowd)}.map((id) => document.querySelector('.wl-line__press[data-stop="' + id + '"]').getAttribute('aria-label').split(',')[0])`);
    await page.evaluate(`${stop(crowd[0])}.scrollIntoView({ block: 'center' })`);
    await sleep(200);
    const at = await page.evaluate(`(() => { const all = ${JSON.stringify(crowd)}.map((id) => document.querySelector('.wl-line__press[data-stop="' + id + '"]').getBoundingClientRect()); return [(Math.min(...all.map((r) => r.left)) + Math.max(...all.map((r) => r.right))) / 2, (Math.min(...all.map((r) => r.top)) + Math.max(...all.map((r) => r.bottom))) / 2]; })()`);
    for (const type of ['mouseMoved', 'mousePressed', 'mouseReleased']) await page.send('Input.dispatchMouseEvent', { type, x: at[0], y: at[1], ...(type !== 'mouseMoved' && { button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 }) });
    await sleep(300);
    const opened = () => page.evaluate(`(() => { const o = ${over}; return o ? { title: o.querySelector('h2').textContent, others: [...o.querySelectorAll('[data-press="more.beside"]')].map((b) => b.textContent) } : null; })()`);
    const met = new Set();
    for (let n = 0; n < crowd.length; n++) {
      const now = await opened(), others = names.filter((one) => one !== now?.title);
      if (!now || others.length !== crowd.length - 1 || JSON.stringify(now.others) !== JSON.stringify(others)) { problems.push(`the stops ${names.join(', ')}: a press opened ${JSON.stringify(now)}`); break; }
      problems.push(...await small());
      met.add(now.title);
      const next = others.find((one) => !met.has(one));
      if (next) { await page.evaluate(`[...${over}.querySelectorAll('[data-press="more.beside"]')].find((b) => b.textContent === ${JSON.stringify(next)}).click()`); await sleep(200); }
    }
    await page.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await page.send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await sleep(200);
    if (await page.evaluate(`!!${over}`)) { problems.push('the list of a stop does not close'); break; }
  }
  return { count, problems };
}
