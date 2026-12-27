import Before from './before.tsx';

/** The page before a flight on the narrowest phone, where the link to the events and the way to a jumpseat do not fit beside each other. */
export const views = ['eventsJump'];
export const sizes: [number, number][] = [[360, 740]];
export const kept = sizes;

export default function Scene({ view = 'eventsJump' }: { view?: string }) {
  return <Before view={view} />;
}

/** On a phone each link under the boxes stands whole between the edges of the page, on one line, as high as a finger needs, and over no other one; Dispatch is above the places. */
export function check(): string[] {
  if (innerWidth > 700) return [];
  const wrong: string[] = [], edge = document.querySelector('.wl-page-before__under')!.getBoundingClientRect(), stage = document.querySelector('.wl-app-shell__stage')!;
  const links = [...document.querySelectorAll('.wl-page-before__under button')].map((e) => { const words = document.createRange(); words.selectNodeContents(e); return { name: e.textContent, at: e.getBoundingClientRect(), words: words.getBoundingClientRect(), lines: new Set([...words.getClientRects()].map((r) => Math.round(r.top))).size }; });
  if (!links.some((l) => l.name === 'Jumpseat to another airport')) wrong.push('no way to a jumpseat is there');
  if (stage.scrollWidth > stage.clientWidth) wrong.push(`the page scrolls sideways by ${stage.scrollWidth - stage.clientWidth} px`);
  for (const [i, { name, at, words, lines }] of links.entries()) {
    if (at.left < edge.left - 0.5 || at.right > edge.right + 0.5) wrong.push(`"${name}" stands from ${at.left} to ${at.right}, the page from ${edge.left} to ${edge.right}`);
    if (lines > 1 || words.left < at.left - 0.5 || words.right > at.right + 0.5) wrong.push(`the words "${name}" are cut or broken`);
    if (at.height < 44) wrong.push(`"${name}" is ${at.height} px high`);
    for (const other of links.slice(i + 1)) if (at.left < other.at.right - 0.5 && at.right > other.at.left + 0.5 && at.top < other.at.bottom - 0.5 && at.bottom > other.at.top + 0.5) wrong.push(`"${name}" and "${other.name}" lie over each other`);
  }
  const send = document.querySelector('[data-press="fly.dispatch"]')?.getBoundingClientRect(), bar = document.querySelector('.wl-nav-rail')!.getBoundingClientRect();
  if (!send || send.bottom > bar.top) wrong.push('Dispatch is not in the first screen');
  return wrong;
}
