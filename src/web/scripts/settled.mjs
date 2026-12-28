/** In the page: the next frame as it stands, every box with its name, and what is still on its way; null where none is drawn. */
const frame = `new Promise((ok) => {
  const late = setTimeout(() => ok(null), 1000), name = (e) => e.localName + [...e.classList].map((c) => '.' + c).join('');
  requestAnimationFrame(() => {
    // React draws what it measured in the last frame by such a message, so this one comes after it.
    const { port1, port2 } = new MessageChannel();
    port1.onmessage = () => {
      clearTimeout(late);
      port1.close();
      ok({
        width: innerWidth, height: innerHeight,
        boxes: [...document.querySelectorAll('body *')].map((e) => { const r = e.getBoundingClientRect(); return name(e) + ' ' + [r.left, r.top, r.width, r.height].map((n) => n.toFixed(1)).join(' '); }),
        gliding: document.getAnimations().filter((a) => a.playState === 'running' && a.effect.getComputedTiming().endTime !== Infinity).map((a) => name(a.effect.target)),
      });
    };
    port2.postMessage(0);
  });
})`;

/** Until the page stands in a window of this size: two frames of that size, one after the other, are alike. Throws with what moved last. */
export async function settled(page, width, height, ms = 5000) {
  let last = null, moves = 'no frame was drawn';
  for (const from = Date.now(); Date.now() - from < ms;) {
    const now = await page.evaluate(frame);
    if (!now) { last = null; moves = 'no frame was drawn'; continue; }
    if (now.width !== width || now.height !== height) { last = null; moves = `the window is ${now.width} x ${now.height}`; continue; }
    const other = last && now.boxes.filter((box, i) => box !== last[i]);
    if (other && !other.length && now.boxes.length === last.length && !now.gliding.length) return;
    moves = [...new Set([...now.gliding, ...other ?? []])].slice(0, 3).join(', ') || 'only one frame was drawn';
    last = now.boxes;
  }
  throw new Error(`the page does not stand at ${width} x ${height} after ${ms / 1000} s: ${moves}`);
}
