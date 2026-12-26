// The end of the start picture of index.html. The page loads and draws under it all the time; nothing waits for it.

/** How long the drawing stands, from its first frame. */
const DRAWN = 1750;
/** From the start of the page: then the picture goes, whatever is behind it. public/start.js counts the same for a page that never comes. */
export const LONGEST = 5000;
const FADE = 260;
/** The longest the program waits for the two frames after the drawing. */
const FRAMES = 150;

/** Takes the picture over from public/start.js and gives what ends it: called when the page has drawn what the core told. */
export function startPicture(window: Window & typeof globalThis): () => void {
  const { document } = window, root = document.documentElement, picture = document.getElementById('start');
  root.setAttribute('data-start-page', '');
  /** The program asks for it while its splash stands, and then shows its window: said once the
   *  frame is on its way to the screen, or after a moment where no frame comes. */
  const drawn = () => {
    const say = () => root.setAttribute('data-drawn', '');
    window.requestAnimationFrame(() => window.requestAnimationFrame(say));
    window.setTimeout(say, FRAMES);
  };
  if (!picture) return drawn;

  const timers: number[] = [];
  let over = false;
  /** No drawing and no fade: a phone, still mode, a second load, or a pilot who asked for less movement, in Windows or here. */
  const still = () => root.hasAttribute('data-start') || root.getAttribute('data-motion') === 'reduced'
    || window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  const gone = () => {
    picture.remove();
    root.removeAttribute('data-start');
  };
  const end = () => {
    if (over) return;
    over = true;
    timers.forEach((id) => window.clearTimeout(id));
    window.removeEventListener('keydown', end, true);
    // start.js keeps that this window has started.
    document.dispatchEvent(new window.Event('start-ended'));
    if (still()) return gone();
    picture.classList.add('start-leaves');
    window.setTimeout(gone, FADE);
  };

  picture.addEventListener('click', end);
  window.addEventListener('keydown', end, true);
  if (root.getAttribute('data-start') === 'off') end();
  else timers.push(window.setTimeout(end, Math.max(0, LONGEST - window.performance.now())));

  return () => {
    drawn();
    if (over) return;
    if (still()) return end();
    const now = window.performance.now();
    const began = picture.getAnimations?.({ subtree: true })[0]?.startTime;
    timers.push(window.setTimeout(end, Math.max(0, (typeof began === 'number' ? began : now) + DRAWN - now)));
  };
}
