// The invented airports, reports and skies of the scenes, and what is measured where they stand together in the foot of a page.
import { useContext } from 'react';
import sky from '../../../../../design-system/line/sky.json';
import { SkyGround, type SkyColour } from '../shell/SkyGround.tsx';
import { Over } from './over.ts';
import type { Weather } from '../weather/shapes.ts';
import { WeatherBlock, type WeatherBlockProps, type WeatherCell } from '../weather/WeatherBlock.tsx';
import { WindArrow } from '../line/WindArrow.tsx';

/** The six heights of the sun the sky has a colour for, from the night to the day. */
export const LIGHTS = ['night', 'nautical', 'twilight', 'horizon', 'low', 'day'] as const;
export type Light = (typeof LIGHTS)[number];
const theme = () => (document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark');
/** The colours of a sky of three lights, from the left to the right, and its tone, in the theme of now. */
export function skyOf([left, middle = left, right = middle]: [Light, Light?, Light?]) {
  const at = (light: Light) => sky[theme()][LIGHTS.indexOf(light)], c = (light: Light) => at(light).sky as unknown as SkyColour;
  return { colors: [c(left), c(middle), c(right)] as const, ground: at(middle).ground as unknown as SkyColour };
}
export function Sky({ lights, ...more }: { lights: [Light, Light?, Light?] } & Omit<Parameters<typeof SkyGround>[0], 'colors' | 'ground'>) {
  return <SkyGround {...skyOf(lights)} {...more} {...useContext(Over)} />;
}

export const MODES = { label: 'Weather as', brief: 'Briefing', metar: 'METAR', press: 'example' };
export interface Airport { block: Omit<WeatherBlockProps, 'mode' | 'onMode' | 'modes'>; weather: Weather; city: string }
const cell = (key: string, icon: WeatherCell['icon'], label: string, text: string | null, more: Partial<WeatherCell> = {}): WeatherCell => ({ key, icon, label, text, ...more });
const wind = (from: number, kt: number, gustKt?: number) => <WindArrow toDeg={(from + 180) % 360} kt={kt} gustKt={gustKt} />;

export const DRY: Airport = {
  city: 'sofia', weather: {},
  block: {
    name: 'XEXA', word: 'dry', icon: 'weather-sun', metar: 'XEXA 100950Z 09008KT 9999 SKC 09/02 Q1013',
    times: { local: { time: '11:50', word: 'local' }, zulu: '09:50Z', note: 'now', said: 'Local 11:50, 09:50 UTC, now' },
    cells: [cell('dep.wind', wind(90, 8), 'Wind', '090° 8 kt, crosswind 3'), cell('dep.visibility', 'eye', 'Visibility', 'over 10 km'), cell('dep.cloud', 'cloud', 'Cloud', 'clear'), cell('dep.runway', 'runway', 'Runway', '07, ILS'), cell('dep.qnh', 'gauge', '', 'QNH 1013'), cell('dep.atis', 'radio', '', 'ATIS C')],
  },
};
export const RAIN: Airport = {
  city: 'cologne', weather: { clouds: [{ cover: 'broken', baseFt: 1800 }], precip: { kind: 'rain', strength: 'light' } },
  block: {
    name: 'XEXB', word: 'light rain', icon: 'weather-rain', metar: 'XEXB 100950Z 29012G22KT 9999 -RA BKN018 07/05 Q1012',
    times: { local: { time: '11:39', word: 'local' }, zulu: '10:39Z', note: 'landing, dark', said: 'Local 11:39, 10:39 UTC, landing, dark' },
    cells: [cell('arr.wind', wind(290, 12, 22), 'Wind', '290° 12 kt, gusts 22, crosswind 9'), cell('arr.visibility', 'eye', 'Visibility', 'over 10 km'), cell('arr.cloud', 'cloud', 'Cloud', '1,800 ft', { muted: 'then rain, 1,400' }), cell('arr.runway', 'runway', 'Runway', '34, ILS'), cell('arr.qnh', 'gauge', '', 'QNH 1012, TL 70'), cell('arr.atis', 'radio', '', 'ATIS K')],
  },
};
/** The same airport with another weather in its words and in its picture. */
export const other = (a: Airport, weather: Weather, word: string, icon: string, visibility: string, cloud: string, more: Partial<Airport['block']> = {}): Airport => ({
  ...a, weather, block: { ...a.block, word, icon, cells: a.block.cells.map((c) => (c.key.endsWith('visibility') ? { ...c, text: visibility } : c.key.endsWith('cloud') ? { ...c, text: cloud, muted: undefined } : c)), ...more },
});
export const Block = ({ of, mode = 'brief', ...more }: { of: Airport; mode?: 'brief' | 'metar' } & Partial<WeatherBlockProps>) => <WeatherBlock {...of.block} mode={mode} onMode={() => {}} modes={MODES} {...more} />;

/** Every condition by the words its report has. */
export const CONDITIONS: Record<string, Weather> = {
  'Few clouds at 12,000 ft': { clouds: [{ cover: 'few', baseFt: 12000 }] }, 'Scattered at 4,500 ft': { clouds: [{ cover: 'scattered', baseFt: 4500 }] }, 'Broken at 1,800 ft': { clouds: [{ cover: 'broken', baseFt: 1800 }] }, 'Overcast at 600 ft': { clouds: [{ cover: 'overcast', baseFt: 600 }] },
  'Broken, no height given': { clouds: [{ cover: 'broken', baseFt: null }] }, 'Few at 1,500, broken at 9,000 ft': { clouds: [{ cover: 'few', baseFt: 1500 }, { cover: 'broken', baseFt: 9000 }] },
  'Light rain': { clouds: [{ cover: 'broken', baseFt: 1800 }], precip: { kind: 'rain', strength: 'light' } }, 'Rain': { clouds: [{ cover: 'overcast', baseFt: 1800 }], precip: { kind: 'rain', strength: 'plain' } }, 'Heavy rain': { clouds: [{ cover: 'overcast', baseFt: 1800 }], precip: { kind: 'rain', strength: 'heavy' } },
  'Light snow': { clouds: [{ cover: 'broken', baseFt: 1800 }], precip: { kind: 'snow', strength: 'light' } }, 'Heavy snow': { clouds: [{ cover: 'overcast', baseFt: 1200 }], precip: { kind: 'snow', strength: 'heavy' } },
  'Mist': { fog: 'mist' }, 'Fog': { fog: 'fog' }, 'Fog, overcast at 200 ft': { fog: 'fog', clouds: [{ cover: 'overcast', baseFt: 200 }] },
  'Thunderstorm': { clouds: [{ cover: 'broken', baseFt: 2500 }], storm: true }, 'Thunderstorm, heavy rain': { clouds: [{ cover: 'overcast', baseFt: 2500 }], storm: true, precip: { kind: 'rain', strength: 'heavy' } },
};

const NEAR = 2;
const boxOf = (e: Element | null | undefined) => e?.getBoundingClientRect();
const cross = (a: DOMRect, b: DOMRect, by = 0) => Math.min(a.right, b.right) - Math.max(a.left, b.left) > by && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > by;
/** The landmarks, the weather's heads and the ends of the route stand on the two axes (on a phone the route spans the window), the middle is free, and every row of both airports stands at the same height. */
export function measureFoot(landmarks: { left: number; right: number }): string[] {
  const wrong: string[] = [], one = innerWidth <= 700, token = (name: string) => parseFloat(getComputedStyle(document.documentElement).getPropertyValue(name));
  const area = { left: one ? 0 : token('--wl-size-rail'), right: innerWidth }, axis = token('--wl-size-axis'), axes = { left: area.left + axis, right: area.right - axis };
  const near = (what: string, x: number | undefined, at: number) => { if (x === undefined) wrong.push(`${what} is not there`); else if (Math.abs(x - at) > NEAR) wrong.push(`${what} stands ${Math.round(x - at)} px off its axis`); };
  const blocks = [...document.querySelectorAll('.wl-weather-block')], sides = (one ? ['left'] : ['left', 'right']) as ('left' | 'right')[], shown = sides.slice(0, Math.max(blocks.length, 1));
  shown.forEach((side, i) => {
    const city = boxOf(document.querySelector(`.wl-city-backdrop[data-side="${side}"]`)), head = boxOf(blocks[i]?.querySelector('.wl-weather-block__head'));
    near(`the landmark at the ${side}`, city && city.left + (city.width * landmarks[side]) / 400, axes[side]);
    near(`the middle of the weather's head at the ${side}`, head && (head.left + head.right) / 2, axes[side]);
  });
  const arc = document.querySelector<SVGPathElement>('.wl-app-shell__pictures .wl-line-activity__route');
  if (arc) {
    const { x: from } = arc.getPointAtLength(0), { x: to } = arc.getPointAtLength(arc.getTotalLength()), { left } = arc.ownerSVGElement!.getBoundingClientRect();
    near('the start of the route', left + from, one ? innerWidth * 0.1 : axes.left);
    near('the end of the route', left + to, one ? innerWidth * 0.9 : axes.right);
  }
  const middle = boxOf(document.querySelector('.wl-between'));
  // With one airport there is no middle: distance and time stand over its words, and the city is behind both.
  if (middle) for (const part of document.querySelectorAll(one ? '.wl-weather-block' : '.wl-city-backdrop, .wl-weather-block')) if (cross(boxOf(part)!, middle)) wrong.push(`${part.getAttribute('aria-label') ?? 'a city'} stands in the free middle`);
  wrong.push(...footApart());
  return wrong;
}

/** No words of a weather block are cut, and none leave it. */
export function wordsCut(): string[] {
  return [...document.querySelectorAll('.wl-weather-block')].flatMap((block) => {
    const { left, right } = boxOf(block)!, walk = document.createTreeWalker(block, NodeFilter.SHOW_TEXT), wrong: string[] = [];
    while (walk.nextNode()) {
      const text = walk.currentNode, around = document.createRange();
      if (text.parentElement!.closest('.wl-said, .wl-weather-block__event')) continue;
      around.selectNodeContents(text);
      if ([...around.getClientRects()].some((r) => r.right > right + 1 || r.left < left - 1)) wrong.push(`"${text.textContent}" leaves its block`);
    }
    for (const e of block.querySelectorAll('.wl-weather-block__row, .wl-weather-block__row :not(.wl-said, svg, svg *)')) if (getComputedStyle(e).overflowX !== 'visible' && e.scrollWidth > e.clientWidth) wrong.push(`"${e.textContent}" is cut`);
    return wrong;
  });
}
/** Each row of one airport stands beside the same row of the other. */
export function rowsLevel(): string[] {
  const [one, two] = [...document.querySelectorAll('.wl-weather-block')].map((b) => [...b.querySelectorAll<HTMLElement>('.wl-weather-block__row')].map((r) => ({ name: r.dataset.row, top: Math.round(boxOf(r)!.top) })));
  return (one ?? []).flatMap((r) => { const other = two?.find((x) => x.name === r.name); return other && Math.abs(other.top - r.top) > 1 ? [`the row "${r.name}" of the two airports is ${other.top - r.top} px apart`] : []; });
}

/** Nothing of the line and nothing over it stands on an event of the foot: no word, no button, no value, no distance. The press on all the steps is as large as their list, and its last row has room under its words. */
const OVER_EVENTS = '.wl-line text, .wl-aircraft, .wl-line-node, .wl-line__apps, .wl-steps-under__name, .wl-steps-under__why, .wl-steps-under__count, .wl-app-shell__line button:not(.wl-steps-under__all), .wl-app-shell__top button, .wl-value, .wl-lead-value, .wl-between > *';
/** From a finger's middle on these words, so many pixels up and down lead to its press. */
function reach(press: HTMLElement, words: Element): number {
  const { left, top, bottom } = words.getBoundingClientRect(), hits = (y: number) => press.contains(document.elementFromPoint(left + 8, y));
  let [up, down] = [(top + bottom) / 2, (top + bottom) / 2];
  if (!hits(up)) return 0;
  while (hits(up - 1)) up--;
  while (hits(down + 1)) down++;
  return down - up + 1;
}
export function eventsFree(): string[] {
  const wrong: string[] = [], stage = boxOf(document.querySelector('.wl-app-shell__stage'));
  for (const event of document.querySelectorAll<HTMLElement>('.wl-event-line')) {
    const box = boxOf(event)!;
    if (!box.height) continue;
    for (const over of document.querySelectorAll(OVER_EVENTS)) if (cross(boxOf(over)!, box, 1)) wrong.push(`"${over.textContent || over.getAttribute('class')}" stands on the event "${event.textContent}"`);
    // The event and the name under it each have the whole height a finger needs, and each its own. What an open list covers, and what is scrolled away, is not asked.
    const name = event.closest('.wl-weather-block')!.querySelector<HTMLElement>('.wl-weather-block__open');
    if (document.querySelector('.wl-popover, .wl-bottom-sheet, .wl-dialog, [role="listbox"]') || !stage || (name ? boxOf(name)! : box).bottom > stage.bottom || box.top < stage.top) continue;
    for (const [press, words] of [[event, event.querySelector('.wl-event-line__name')!], ...(name ? [[name, name.firstElementChild!] as const] : [])] as const) { const high = reach(press, words); if (high < 43) wrong.push(`a press on "${words.textContent}" has ${high} px`); }
  }
  return wrong;
}

/** No words of the foot cover each other or leave the page, and none reaches into the line. */
export function footApart(): string[] {
  const wrong: string[] = [], area = { left: innerWidth <= 700 ? 0 : parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--wl-size-rail')), right: innerWidth };
  const texts = [...document.querySelectorAll('.wl-weather-block__title, .wl-weather-block__age, .wl-weather-block .wl-choice, .wl-weather-block__time, .wl-weather-block__word, .wl-weather-block__words, .wl-weather-block__metar, .wl-weather-block__none, .wl-weather-block__event, .wl-between > *')].map((e) => ({ e, box: boxOf(e)! }));
  texts.forEach((a, i) => { for (const b of texts.slice(i + 1)) if (cross(a.box, b.box, 1)) wrong.push(`"${a.e.textContent}" and "${b.e.textContent}" cover each other`); });
  for (const { e, box } of texts) if (box.right > area.right || box.left < area.left) wrong.push(`"${e.textContent}" does not fit the page`);
  wrong.push(...eventsFree(), ...rowsLevel(), ...wordsCut());
  const stage = document.querySelector('.wl-app-shell__stage');
  // A low window scrolls to all of the weather.
  if (stage && !stage.scrollTop && innerHeight > 700) for (const c of document.querySelectorAll('.wl-weather-block__caution')) if (c.textContent && boxOf(c)!.bottom > boxOf(stage)!.bottom) wrong.push(`"${c.textContent}" is not on the first screen`);
  for (const over of document.querySelectorAll('.wl-line text, .wl-aircraft')) for (const block of document.querySelectorAll('.wl-weather-block')) if (cross(boxOf(over)!, boxOf(block)!, 2)) wrong.push(`"${over.textContent || 'the aircraft'}" of the line stands on the weather`);
  return wrong;
}
