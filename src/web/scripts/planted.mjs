// Faults planted into a page as it stands, one of each kind a run guards: a run that lets one through finds nothing either. Each has what does it, in
// the page, and what the run must say then. They are set by script, which the tablet's policy allows: it has no inline styles.
const button = (words, css, more = '') => `(() => { const b = document.createElement('button'); b.type = 'button'; b.textContent = ${JSON.stringify(words)}; Object.assign(b.style, ${JSON.stringify({ position: 'fixed', zIndex: 99, ...css })}); ${more} document.querySelector('main').append(b); })()`;
const plain = { left: '40%', top: '40%', width: '60px', height: '60px' };
/** A button of 60 by 30 px as the tablet draws it, with room for a finger that stands out by so much. */
const within = (words, inset, css, more = '') => button(words, { ...plain, height: '30px', ...css }, `const s = new CSSStyleSheet(); s.replaceSync('.planted${-inset} wl-in::after { content: ""; position: absolute; inset: ${inset}px 0; ${more} }'); document.adoptedStyleSheets.push(s); const i = document.createElement('wl-in'); i.append(...b.childNodes); b.append(i); b.className = 'planted${-inset}';`);

export const PLANTED = {
  small: ['a control under 44 px', button('Planted', { ...plain, height: '30px' }), /"Planted" is (60 x )?30/],
  sideways: ['a page that scrolls sideways', `(() => { const p = document.createElement('p'); p.textContent = 'Planted'; p.style.width = innerWidth + 200 + 'px'; document.querySelector('main').append(p); })()`, /scrolls sideways|cut off at the side/],
  taller: ['a page one pixel higher than its window', `{ const p = document.createElement('p'); Object.assign(p.style, { position: 'absolute', top: '100%', width: '1px', height: '1px' }); document.body.append(p); }`, /the window scrolls beside the page/],
  words: ['words that run out of their box', `(() => { const p = document.createElement('p'); p.textContent = 'Planted words that have no room'; Object.assign(p.style, { width: '60px', whiteSpace: 'nowrap' }); const d = document.createElement('div'); d.append(p); document.querySelector('main').prepend(d); })()`, /"Planted words.*runs out of its box/],
  column: ['words that stand one under the other', `(() => { const p = document.createElement('p'); p.textContent = 'Planted words without any room'; p.style.width = '10px'; document.querySelector('main').prepend(p); })()`, /"Planted words.*one word per line/],
  covered: ['a button over another one', `${button('Planted', plain)}; ${button('Second', plain)}`, /"Planted" overlaps .*"Second"/],
  cut: ['words cut off by their box', `(() => { const d = document.createElement('div'), p = document.createElement('p'); p.textContent = 'Planted words'; p.style.height = '80px'; Object.assign(d.style, { height: '20px', overflow: 'hidden' }); d.append(p); document.querySelector('main').prepend(d); })()`, /"Planted words" is cut off by/],
  hover: ['a press that shows only under a mouse', button('Planted', plain, `b.className = 'planted'; b.onmouseenter = () => { const s = document.createElement('button'); s.textContent = 'Only here'; b.after(s); };`), /planted.*shows only under a mouse: the press Only here/],
  title: ['a title no finger can read', button('Planted', plain, "b.title = 'Only here';"), /has a title.*Only here/],
  unseen: ['a control drawn without anything to see', button('Planted', { ...plain, opacity: 0 }), /"Planted" can be pressed and not be seen/],
  endless: ['a movement without end', `document.querySelector('main').animate([{ opacity: 1 }, { opacity: 0.9 }], { duration: 500, iterations: Infinity })`, /moves without end/],
  late: ['a movement without end that begins after 8 s', `setTimeout(() => document.querySelector('main').animate([{ opacity: 1 }, { opacity: 0.9 }], { duration: 500, iterations: Infinity }), 8000)`, /moves without end/],
  sized: ['a movement without end that begins with another size', `addEventListener('resize', () => document.querySelector('main').animate([{ opacity: 1 }, { opacity: 0.9 }], { duration: 500, iterations: Infinity }), { once: true })`, /moves without end/],
  restless: ['a page that never stands', button('Planted', { ...plain, height: '30px' }, "b.className = 'planted'; let n = 0; const on = () => { b.style.left = (n = (n + 1) % 100) + 'px'; requestAnimationFrame(on); }; on();"), /does not stand at 1392 x 814 after 5 s: button\.planted/],
  // Some frames pass between the new size and the fault, as while something glides to its new place.
  narrowed: ['words without room once the page has glided to its new size', `{ const p = document.createElement('p'), d = document.createElement('div'); p.textContent = 'Planted words that have no room'; p.style.width = '60px'; d.append(p); document.querySelector('main').prepend(d); addEventListener('resize', () => { let n = 0; const on = () => { p.style.marginTop = ++n + 'px'; if (n < 20) requestAnimationFrame(on); else p.style.whiteSpace = innerWidth === 700 ? 'nowrap' : 'normal'; }; on(); }); }`, /^700 x 450: .*"Planted words.*runs out of its box/],
  // What a style puts over a button in the tablet is on the element its content stands in; the last regular expression is what must not be said.
  reach: ['a button whose room for a finger is too small, beside one with enough', within('Planted small', -3) + '; ' + within('Planted large', -10, { top: '60%' }), /"Planted small" is 60 x 36/, /"Planted large" is/],
  untouched: ['a button whose room for a finger lets the press through', within('Planted', -10, {}, 'pointer-events: none;'), /"Planted" is 60 x 30/],
  stops: ['a stop under another one, without another way in', `{ ${button('First stop', { ...plain, width: '44px', height: '44px', margin: 0 }, "b.className = 'wl-line__press';")}; ${button('Second stop', { ...plain, width: '44px', height: '44px', margin: '-15px 0 0' }, "b.className = 'wl-line__press';")} }`, /"First stop" has \d+ % of its button for itself, and no other way in/],
  steps: ['a list of small steps under a stop', `{ ${button('Planted steps', plain, "b.className = 'wl-steps-under__all';")}; ${button('Stop', { ...plain, width: '44px', height: '44px', margin: '8px 0 0 8px' }, "b.className = 'wl-line__press';")} }`, /"Planted steps" has no 44 by 44 px that no stop lies over/],
  twice: ['a state said twice', `document.querySelector('main').insertAdjacentHTML('afterbegin', '<p class="wl-row"><svg class="wl-icon" width="24" height="24"><use href="#wl-i-check"></use></svg><span>Done</span></p>')`, /Done/],
  dispatch: ['Dispatch pushed out of sight', `Object.assign(document.querySelector('[data-press="fly.dispatch"]').style, { position: 'relative', top: '2000px' })`, /Dispatch is out of sight/],
  barred: ['Dispatch half under the bar with the places', `{ const d = document.querySelector('[data-press="fly.dispatch"]'), by = document.querySelector('.wl-nav-rail').getBoundingClientRect().top - d.getBoundingClientRect().top - 24; Object.assign(d.style, { position: 'relative', top: by + 'px' }); }`, /Dispatch is out of sight/],
};

/** Plants each of `which` into its own fresh page, and asks the run: `fresh` draws the page anew, `found` gives what the run says of it. */
export async function tryPlanted(page, which, fresh, found, say) {
  for (const name of which) {
    const [what, plant, says, never] = PLANTED[name];
    try {
      await fresh();
      const clean = (await found()).filter((p) => says.test(p));
      await page.evaluate(`${plant}; 0`);
      const all = await found();
      say(!clean.length && all.some((p) => says.test(p)) && !(never && all.some((p) => never.test(p))), `planted, and found: ${what}`, clean.length ? clean : all);
    } catch (e) { say(false, `planted: ${what}`, [e.message]); }
  }
}
