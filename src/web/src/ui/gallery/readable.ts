// Whether the words of a drawn page can be read on what is really behind them: a ground of their own, or the page's sky.
type Colour = [red: number, green: number, blue: number, share: number];
const LEAST = 4.5;

/** "rgb(1, 2, 3)" and "rgba(1, 2, 3, 0.5)" as the browser gives them; null for anything else. */
export function colourOf(text: string): Colour | null {
  const all = /^rgba?\(([^)]+)\)$/.exec(text.trim())?.[1].split(/[\s,/]+/).map(Number);
  return all && all.length >= 3 && all.every(Number.isFinite) ? [all[0], all[1], all[2], all[3] ?? 1] : null;
}
const over = (a: Colour, b: Colour): Colour => [0, 1, 2].map((i) => a[i] * a[3] + b[i] * (1 - a[3])).concat(1) as Colour;
const light = (c: Colour) => { const [r, g, b] = c.map((v) => ((v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
export function contrast(a: Colour, b: Colour): number {
  const x = light(a), y = light(b);
  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
}

/** How much of the tone from the top lies over the sky so far down the page, as in sky-ground.css. */
const TONE = [[0, 1], [0.28, 0.82], [0.62, 0.38], [1, 0]];
export function toneAt(down: number): number {
  const y = Math.min(1, Math.max(0, down)), i = Math.max(1, TONE.findIndex(([at]) => at >= y)), [from, was] = TONE[i - 1], [to, is] = TONE[i];
  return was + ((is - was) * (y - from)) / (to - from);
}
/** The darkest and the lightest point of a picture. */
export function endsOf(pixels: ArrayLike<number>): Colour[] {
  let darkest: Colour = [255, 255, 255, 1], lightest: Colour = [0, 0, 0, 1], least = Infinity, most = -Infinity, before = -1;
  for (let i = 0; i + 3 < pixels.length; i += 4) {
    const same = pixels[i] * 65536 + pixels[i + 1] * 256 + pixels[i + 2];
    if (same === before) continue;
    before = same;
    const c: Colour = [pixels[i], pixels[i + 1], pixels[i + 2], 1], l = light(c);
    if (l < least) [least, darkest] = [l, c];
    if (l > most) [most, lightest] = [l, c];
  }
  return [darkest, lightest];
}
function picture(image: HTMLImageElement): Colour[] {
  const canvas = document.createElement('canvas'), pen = canvas.getContext('2d')!;
  [canvas.width, canvas.height] = [1280, 800];
  pen.drawImage(image, 0, 0, 1280, 800);
  return endsOf(pen.getImageData(0, 0, 1280, 800).data);
}

/** The colours that can lie behind a word so far down the page: the three of the sky with the tone over them, and under them the picture's two ends. */
function sky(): (y: number) => Colour[] {
  const ground = document.querySelector<HTMLElement>('.wl-sky-ground'), image = ground?.querySelector('img');
  const own = (part: string) => ground && colourOf(ground.style.getPropertyValue(`--wl-sky-ground-${part}`)), flat = ground && colourOf(getComputedStyle(ground).backgroundColor), tone = own('tone');
  const skies = ['left', 'middle', 'right'].map(own).filter((c) => c !== null), veil = image ? Number(ground!.style.getPropertyValue('--wl-sky-ground-veil')) : 1;
  if (!tone || skies.length < 3) return () => [flat ?? [0, 0, 0, 1]];
  const under = image ? picture(image) : [];
  return (y) => {
    const top: Colour = [tone[0], tone[1], tone[2], toneAt(y / innerHeight)];
    return skies.map((c) => over(top, c)).flatMap((c) => (under.length ? under.map((from) => over([c[0], c[1], c[2], veil], from)) : [c]));
  };
}

/** What lies behind an element: the grounds of its own and of those around it, over the first that is solid, or over every colour of the sky. */
function behind(one: Element, skies: () => Colour[]): Colour[] {
  const grounds: Colour[] = [];
  for (let at: Element | null = one; at; at = at.parentElement) {
    if (at.matches('.wl-app-shell, .g-scene')) break;
    const c = colourOf(getComputedStyle(at).backgroundColor);
    if (!c || !c[3]) continue;
    grounds.push(c);
    if (c[3] === 1) break;
  }
  const solid = grounds.at(-1)?.[3] === 1 ? [grounds.pop()!] : skies();
  return solid.map((from) => grounds.reduceRight((under, c) => over(c, under), from));
}

/** A sentence for each word with less than 4.5 to 1 to what is behind it. Drawings behind a word (clouds, rain, a city, the line, a chart) are not counted. What can't be pressed now and what only a screen reader hears are left out. */
export function readable(): string[] {
  const skies = sky(), wrong = new Set<string>();
  const words = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  for (let node = words.nextNode(); node; node = words.nextNode()) {
    const one = node.parentElement!, text = node.textContent!.trim();
    if (!text || one.closest('.wl-said, script, style, template, :disabled, [aria-disabled="true"]') || !one.checkVisibility()) continue;
    const drawn = one instanceof SVGElement, style = getComputedStyle(one), colour = colourOf(drawn ? style.fill : style.color);
    if (!colour) { wrong.add(`the colour of "${text}" can't be read`); continue; }
    const { top, bottom } = one.getBoundingClientRect(), here = () => skies((top + bottom) / 2), grounds = drawn ? here() : behind(one, here);
    let share = colour[3];
    for (let at: Element | null = one; at; at = at.parentElement) share *= Number(getComputedStyle(at).opacity || 1);
    const least = Math.min(...grounds.map((ground) => contrast(over([colour[0], colour[1], colour[2], share], ground), ground)));
    if (least < LEAST) wrong.add(`"${text}" has ${least.toFixed(2)} to 1 to what is behind it`);
  }
  return [...wrong];
}

/** The arrows of the wind in a light sky: 3 to 1 at the least, at their full strength. In a dark one they are fainter, as drawn there. */
export function arrowsSeen(): string[] {
  const words = [...document.querySelectorAll('.wl-line text')].map((t) => ({ said: t.textContent, at: t.getBoundingClientRect() }));
  const crossed = [...document.querySelectorAll('.wl-wind-arrow--sky')].flatMap((arrow) => {
    const { left, right, top, bottom } = arrow.getBoundingClientRect(), y = (top + bottom) / 2;
    return words.filter(({ at }) => at.left < right && at.right > left && at.top < y + 5 && at.bottom > y - 5).map(({ said }) => `an arrow of the wind crosses "${said}"`);
  });
  return [...crossed, ...faint()];
}
function faint(): string[] {
  if (document.documentElement.getAttribute('data-wl-theme') !== 'light') return [];
  const skies = sky();
  return [...document.querySelectorAll('.wl-wind-arrow--sky')].flatMap((arrow) => {
    const style = getComputedStyle(arrow), [r, g, b] = colourOf(style.color)!, { top, bottom } = arrow.getBoundingClientRect();
    const least = Math.min(...skies((top + bottom) / 2).map((ground) => contrast(over([r, g, b, Number(style.opacity)], ground), ground)));
    return least < 3 ? [`an arrow of the wind has ${least.toFixed(2)} to 1 to the sky`] : [];
  });
}
