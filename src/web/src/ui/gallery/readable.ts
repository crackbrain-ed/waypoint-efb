// Whether the words of a drawn page can be read on what is really behind them: a ground of their own, or the page's sky.
type Colour = [red: number, green: number, blue: number, share: number];
const LEAST = 4.5;
interface Place { left: number; top: number; right: number; bottom: number }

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
/** The two ends of a picture behind a place, as it fills the window from its middle. */
function picture(image: HTMLImageElement): (at: Place) => Colour[] {
  const canvas = document.createElement('canvas'), pen = canvas.getContext('2d', { willReadFrequently: true })!, wide = image.naturalWidth || innerWidth, high = image.naturalHeight || innerHeight, by = Math.max(innerWidth / wide, innerHeight / high);
  [canvas.width, canvas.height] = [innerWidth, innerHeight];
  pen.drawImage(image, (innerWidth - wide * by) / 2, (innerHeight - high * by) / 2, wide * by, high * by);
  return ({ left, top, right, bottom }) => {
    const x = Math.min(innerWidth - 1, Math.max(0, Math.floor(left))), y = Math.min(innerHeight - 1, Math.max(0, Math.floor(top)));
    return endsOf(pen.getImageData(x, y, Math.max(1, Math.min(innerWidth, Math.ceil(right)) - x), Math.max(1, Math.min(innerHeight, Math.ceil(bottom)) - y)).data);
  };
}

/** How far a picture is faded behind a place, 0 to 1, as it is drawn: the least of the fade's points in it and right around it. */
function fade(): (at: Place) => number {
  const canvas = document.querySelector<HTMLCanvasElement>('.wl-sky-ground__fade');
  if (!canvas) return () => 0;
  const { width, height } = canvas, points = canvas.getContext('2d')!.getImageData(0, 0, width, height).data, box = canvas.getBoundingClientRect(), x = width / box.width, y = height / box.height;
  return (at) => {
    let least = 255;
    const [left, right] = [at.left, at.right].map((v) => (v - box.left) * x), [top, bottom] = [at.top, at.bottom].map((v) => (v - box.top) * y);
    for (let row = Math.max(0, Math.floor(top - 0.5)); row <= Math.min(height - 1, Math.floor(bottom + 0.5)); row++)
      for (let col = Math.max(0, Math.floor(left - 0.5)); col <= Math.min(width - 1, Math.floor(right + 0.5)); col++) least = Math.min(least, points[(row * width + col) * 4 + 3]);
    return least / 255;
  };
}

/** The colours that can lie behind a word at its place: the three of the sky with the tone over them, and under them what is left of the picture's two ends. */
function sky(): (at: Place) => Colour[] {
  const ground = document.querySelector<HTMLElement>('.wl-sky-ground'), image = ground?.querySelector('img');
  const own = (part: string) => ground && colourOf(ground.style.getPropertyValue(`--wl-sky-ground-${part}`)), flat = ground && colourOf(getComputedStyle(ground).backgroundColor), tone = own('tone');
  const skies = ['left', 'middle', 'right'].map(own).filter((c) => c !== null), veil = image ? Number(ground!.style.getPropertyValue('--wl-sky-ground-veil')) : 1;
  if (!tone || skies.length < 3) return () => [flat ?? [0, 0, 0, 1]];
  const ends = image && picture(image), faded = fade();
  return (at) => {
    const under = ends ? ends(at) : [], top: Colour = [tone[0], tone[1], tone[2], toneAt((at.top + at.bottom) / 2 / innerHeight)], share = (1 - veil) * (under.length ? 1 - faded(at) : 1);
    return skies.map((c) => over(top, c)).flatMap((c) => (under.length ? under.map((from) => over([c[0], c[1], c[2], 1 - share], from)) : [c]));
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

/** What is seen of a place: the rest is cut off by the window or by what the word stands in, as the other figures of a reel. Null where nothing is. */
function seenOf(one: Element, { left, top, right, bottom }: Place): Place | null {
  const cut = { left: Math.max(0, left), top: Math.max(0, top), right: Math.min(innerWidth, right), bottom: Math.min(innerHeight, bottom) };
  for (let at = one.parentElement; at; at = at.parentElement) {
    if (at instanceof SVGElement || getComputedStyle(at).overflowX === 'visible') continue;
    const b = at.getBoundingClientRect();
    [cut.left, cut.top, cut.right, cut.bottom] = [Math.max(cut.left, b.left), Math.max(cut.top, b.top), Math.min(cut.right, b.right), Math.min(cut.bottom, b.bottom)];
  }
  return cut.right > cut.left && cut.bottom > cut.top ? cut : null;
}

/** A sentence for each word with less than 4.5 to 1 to what is behind it. Drawings behind a word (clouds, rain, a city, the line, a chart) are not counted. What can't be pressed now and what only a screen reader hears are left out. */
export function readable(): string[] {
  const skies = sky(), wrong = new Set<string>(), faded = document.querySelector('.wl-sky-ground__fade') !== null;
  const words = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  for (let node = words.nextNode(); node; node = words.nextNode()) {
    const one = node.parentElement!, text = node.textContent!.trim();
    if (!text || one.closest('.wl-said, script, style, template, :disabled, [aria-disabled="true"]') || !one.checkVisibility()) continue;
    const drawn = one instanceof SVGElement, style = getComputedStyle(one), colour = colourOf(drawn ? style.fill : style.color);
    if (!colour) { wrong.add(`the colour of "${text}" can't be read`); continue; }
    const range = document.createRange();
    range.selectNodeContents(node);
    const place = drawn ? one.getBoundingClientRect() : range.getBoundingClientRect(), at = faded ? seenOf(one, place) : place;
    if (!at) continue;
    const here = () => skies(at), grounds = drawn ? here() : behind(one, here);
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
    const style = getComputedStyle(arrow), [r, g, b] = colourOf(style.color)!;
    const least = Math.min(...skies(arrow.getBoundingClientRect()).map((ground) => contrast(over([r, g, b, Number(style.opacity)], ground), ground)));
    return least < 3 ? [`an arrow of the wind has ${least.toFixed(2)} to 1 to the sky`] : [];
  });
}

/**
 * A sentence for each route and each line of a flight that stands without its aircraft in view: one on the route itself, one on the line from the
 * stand on. Before the stand the line has a mark at its stop instead. All it needs is in it: scripts/sitePictures.mjs runs it in the program's page.
 */
export function aircraftSeen(): string[] {
  const wrong: string[] = [];
  // In a low window the page scrolls, and the line may begin under its edge.
  const scrolls = (one: Element): boolean => { for (let at = one.parentElement; at; at = at.parentElement) if (at.scrollHeight > at.clientHeight + 1 && /auto|scroll/.test(getComputedStyle(at).overflowY)) return true; return false; };
  type Rgb = [number, number, number, number];
  const rgb = (text: string): Rgb | null => { const all = /^rgba?\(([^)]+)\)$/.exec(text.trim())?.[1].split(/[\s,/]+/).map(Number); return all && all.length >= 3 && all.every(Number.isFinite) ? [all[0], all[1], all[2], all[3] ?? 1] : null; };
  const light = (c: number[]) => { const [r, g, b] = c.map((v) => ((v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
  // The colours of the sky with the tone over it, or of the ground the drawing stands on.
  const groundsAt = (one: Element): Rgb[] => {
    const sky = document.querySelector<HTMLElement>('.wl-sky-ground'), all = ['left', 'middle', 'right', 'tone'].map((part) => rgb(sky?.style.getPropertyValue(`--wl-sky-ground-${part}`) ?? '')).filter((c) => c !== null);
    if (all.length === 4) return all;
    for (let at: Element | null = sky ?? one; at; at = at.parentElement) { const c = rgb(getComputedStyle(at).backgroundColor); if (c?.[3] === 1) return [c]; }
    return [];
  };
  // Its colour is seen: 3 to 1 to all that can be behind it. An aircraft of a flight that has stopped is faint on purpose, and counts at its full strength.
  const drawn = (one: Element) => {
    const grounds = groundsAt(one), dim = one.getAttribute('data-dim') === 'true';
    return grounds.length > 0 && [...one.querySelectorAll('path')].some((path) => {
      const style = getComputedStyle(path), fill = rgb(style.fill);
      if (!fill || !path.checkVisibility() || style.visibility !== 'visible') return false;
      let share = fill[3] * Number(style.fillOpacity || 1);
      for (let at: Element | null = path; at; at = at.parentElement) if (!(dim && at === one)) share *= Number(getComputedStyle(at).opacity || 1);
      return grounds.every((ground) => { const a = light([0, 1, 2].map((i) => fill[i] * share + ground[i] * (1 - share))), b = light(ground.slice(0, 3)); return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05) >= 3; });
    });
  };
  const seen = (one: Element | undefined, room: Element) => {
    if (!one || !one.checkVisibility() || !drawn(one)) return false;
    const box = one.getBoundingClientRect(), { left, top, right, bottom } = room.getBoundingClientRect(), x = (box.left + box.right) / 2, y = (box.top + box.bottom) / 2;
    let share = 1;
    for (let at: Element | null = one; at; at = at.parentElement) share *= Number(getComputedStyle(at).opacity || 1);
    return share >= 0.3 && box.width >= 20 && x > Math.max(0, left) && x < Math.min(innerWidth, right) && y > top && y < bottom && (y < innerHeight || scrolls(room));
  };
  for (const route of document.querySelectorAll<SVGPathElement>('.wl-line-activity__route')) {
    if (!route.checkVisibility()) continue;
    const plane = route.parentElement!.querySelector('.wl-aircraft') ?? undefined, room = route.ownerSVGElement!;
    if (!seen(plane, room)) { wrong.push('the route stands without an aircraft'); continue; }
    const box = plane!.getBoundingClientRect(), from = room.getBoundingClientRect(), x = (box.left + box.right) / 2 - from.left, y = (box.top + box.bottom) / 2 - from.top;
    let near = Infinity;
    for (let i = 0; i <= 200; i++) { const at = route.getPointAtLength((route.getTotalLength() * i) / 200); near = Math.min(near, Math.hypot(at.x - x, at.y - y)); }
    if (near > box.height) wrong.push(`the aircraft stands ${Math.round(near)} px off the route`);
  }
  for (const line of document.querySelectorAll('.wl-line[data-flight="true"]')) {
    if (line.checkVisibility() && !seen([...line.querySelectorAll('.wl-aircraft')].find((a) => !a.closest('.wl-line-activity')), line)) wrong.push('the line of the flight stands without an aircraft');
  }
  return wrong;
}

/** One thing to be read: its place, its colour, how much it needs, and the grounds of its own that lie between it and the sky. */
export interface Read { what: string; at: [left: number, top: number, right: number, bottom: number]; colour: Colour; least: number; grounds: Colour[] }
/** All there is to read on the sky, for scripts/behindWords.mjs, which looks at the pixels behind it: words 4.5 to 1, signs 3 to 1. */
export function groundsOf(): Read[] {
  const all: Read[] = [], shell = document.querySelector('.wl-app-shell')!;
  const put = (one: Element, box: DOMRect, text: string, least: number, colour: Colour | null) => {
    const grounds: Colour[] = [];
    for (let at: Element | null = one; at && at !== shell; at = at.parentElement) {
      const c = at instanceof SVGElement ? null : colourOf(getComputedStyle(at).backgroundColor);
      if (c?.[3] === 1) return;
      if (c?.[3]) grounds.push(c);
    }
    let share = colour?.[3] ?? 1;
    for (let at: Element | null = one; at; at = at.parentElement) share *= Number(getComputedStyle(at).opacity || 1);
    const cut = seenOf(one, box);
    if (colour && cut) all.push({ what: text, at: [cut.left, cut.top, cut.right, cut.bottom], colour: [colour[0], colour[1], colour[2], share], least, grounds });
  };
  const left = '.wl-said, script, style, template, :disabled, [aria-disabled="true"], .wl-app-shell__pictures, .wl-conditions, .wl-sun-mark__stars', nodes = document.createTreeWalker(shell, NodeFilter.SHOW_TEXT);
  for (let node = nodes.nextNode(); node; node = nodes.nextNode()) {
    const one = node.parentElement!, text = node.textContent!.trim();
    if (!text || one.closest(left) || !one.checkVisibility()) continue;
    const range = document.createRange(), style = getComputedStyle(one);
    range.selectNodeContents(node);
    for (const box of one instanceof SVGElement ? [one.getBoundingClientRect()] : range.getClientRects()) put(one, box as DOMRect, `"${text}"`, LEAST, colourOf(one instanceof SVGElement ? style.fill : style.color));
  }
  // The aircraft of a flight that has stopped is drawn at 40 % on purpose: over the bare sky it has no 3 to 1 either, and the sentence says it.
  for (const sign of shell.querySelectorAll('.wl-icon, .wl-line__path, .wl-line-node__mark, .wl-aircraft:not([data-dim="true"]), .wl-line__start, .wl-line__point')) {
    // A sign on the mark of a stop lies on that mark.
    if (sign.closest(left) || sign.closest('.wl-line-node__sign') || !sign.checkVisibility()) continue;
    const style = getComputedStyle(sign), colour = colourOf(sign instanceof HTMLElement || sign.matches('.wl-icon') ? style.color : style.stroke === 'none' ? style.fill : style.stroke), path = sign.matches('.wl-line__path');
    if (!path) { put(sign, sign.getBoundingClientRect(), sign.getAttribute('class')!, 3, colour); continue; }
    // A long line is looked at in short pieces: the picture beside it is not behind it.
    const line = sign as SVGPathElement, from = line.ownerSVGElement!.getBoundingClientRect();
    for (let i = 0, long = line.getTotalLength(); i < long; i += 10) { const { x, y } = line.getPointAtLength(i); put(sign, new DOMRect(from.left + x - 2, from.top + y - 2, 4, 4), sign.getAttribute('class')!, 3, colour); }
  }
  return all;
}
