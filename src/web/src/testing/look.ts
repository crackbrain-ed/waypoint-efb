// Settings, Look, for its tests: pictures with a light of the test's own, own pictures that are read or not, and what the core answers.
import type { SetupView, Snapshot, Wallpaper } from '../state.ts';
import { act, window } from './dom.ts';
import { core, openSettings, tick, type Core } from './settings.ts';
import { load, loadSetup } from './snapshots.ts';

export type Look = Partial<SetupView['wallpaper']>;
/** One colour of a picture, or two: the left half and the right half. */
export type Lights = Record<string, readonly (readonly [number, number, number])[] | 'refused'>;
export const uuid = (n: number) => `3f2504e0-4f89-41d3-9a0c-0305e82c33${String(n).padStart(2, '0')}`;
export const own = (n: number) => `own-${n}`;
/** What a canvas was asked for, and how large it was. */
export const measured: { src: string; width: number; height: number }[] = [];

/** How long a picture whose address begins with the first takes to load, in ms. */
export const slow: { of: string; ms: number } = { of: '', ms: 0 };
/** Pictures load, and a canvas reads the light the test gave them, by a part of their address. Any other picture is grey. */
export function lit(lights: Lights): void {
  measured.length = 0;
  /** A picture is read in many pieces, all of them alike here. */
  const pieces = new Map<string, Uint8ClampedArray>();
  Object.defineProperty(window, 'Image', { configurable: true, value: class {
    onload?: () => void; onerror?: () => void; at = '';
    get src() { return this.at; }
    set src(to: string) { this.at = to; const done = () => (to.includes('gone') ? this.onerror?.() : this.onload?.()); if (slow.of && to.startsWith(slow.of)) setTimeout(done, slow.ms); else queueMicrotask(done); }
  } });
  window.HTMLCanvasElement.prototype.getContext = function getContext(this: HTMLCanvasElement) {
    let src = '';
    return {
      drawImage: (image: { src?: string }) => { src = image.src ?? ''; if (src && src !== measured.at(-1)?.src) measured.push({ src, width: this.width, height: this.height }); }, fillRect: () => {}, createImageData: (width: number, height: number) => ({ data: new Uint8ClampedArray(width * height * 4) }), putImageData: () => {},
      getImageData: (_: number, __: number, width: number, height: number) => {
        const light = Object.entries(lights).find(([part]) => src.includes(part))?.[1] ?? [[128, 128, 128]];
        if (light === 'refused') throw new Error('tainted');
        const piece = `${width} ${height} ${JSON.stringify(light)}`, had = pieces.get(piece);
        if (had) return { data: had };
        const data = Uint8ClampedArray.from({ length: width * height * 4 }, (_x, i) => (i % 4 === 3 ? 255 : light[Math.floor(((i >> 2) % width) / (width / light.length))][i % 4]));
        pieces.set(piece, data);
        return { data };
      },
    };
  } as never;
}

const wall = (more: Look): SetupView['wallpaper'] => ({ picture: null, strength: 45, tint: 'theme', plainInFlight: false, showAircraft: true, own: [], panelOpacity: 100, showTips: true, reduceMotion: false, ...more });
/** What the core sends with this setup. `flying`: between off blocks and on blocks. */
export function told(snapshot: Snapshot, look: Look, flying = false): Snapshot {
  const now = wall(look), { picture, strength, tint, showAircraft, panelOpacity, showTips, reduceMotion } = now;
  const shown: Wallpaper | undefined = picture === null || (now.plainInFlight && flying) ? undefined : { id: picture, own: now.own.includes(picture), strength, tint, showAircraft };
  return { ...snapshot, wallpaper: shown, look: { panelOpacity, showTips, reduceMotion } };
}
export interface LookOptions { look?: Look; view?: Partial<SetupView>; snapshot?: Snapshot; flying?: boolean; device?: boolean; lost?: boolean; /** Own pictures that never come, and those that can't be read. */ waits?: string[]; broken?: string[]; holds?: (view: SetupView, snapshot: Snapshot) => Core }

export async function openLook({ look = {}, view: more, snapshot = load('start-empty'), flying, device, lost, waits = [], broken = [], holds }: LookOptions = {}) {
  let made = 0;
  const names = new Map<Blob, string>();
  Object.assign(URL, { createObjectURL: (blob: Blob) => `blob:http://127.0.0.1/${uuid(names.has(blob) ? Number(names.get(blob)!.split('-')[1]) : 90 + made++)}`, revokeObjectURL: () => {} });
  const base = loadSetup('done'), view: SetupView = { ...base, callMe: device ? undefined : null, chartsButton: true, ...more, wallpaper: wall(look) }, first = told(snapshot, look, flying);
  const picture = async (id: string) => {
    if (waits.includes(id)) return new Promise<Blob | null>(() => {});
    if (broken.includes(id)) return null;
    const blob = new Blob(['x'], { type: 'image/jpeg' });
    names.set(blob, id);
    return blob;
  };
  const opened = await openSettings({ snapshot: first, holds: holds?.(view, first) ?? core(view, undefined, first, device), lock: { here: device ? 'device' : 'pc' }, lost, wallpaper: picture, wallpaperThumb: picture });
  // A picture is read in pieces, with a pause after each.
  for (let i = 0; i < 20; i++) await tick();
  let now = look;
  const { page, holds: held, sent } = opened;
  return {
    ...opened,
    /** The core has taken the newest press: the answer has it, and so has what is told next. */
    take: async (change: Look, more: Partial<SetupView> = {}) => {
      now = { ...now, ...change };
      held.view = { ...held.view, ...more, version: `${held.view.version}+`, wallpaper: wall(now) };
      await sent.at(-1)!.answer(held.view);
      act(() => page.update(told(snapshot, now, flying)));
      await tick();
      await tick();
    },
    refuse: async (message: string) => {
      await sent.at(-1)!.answer({ error: { code: 'refused', message } }, 409);
      await tick();
      await tick();
    },
    sky: () => page.find<HTMLElement>('.wl-sky-ground'),
    /** How much of the picture shows, in percent; null without one. */
    share: () => (page.all('.wl-sky-ground__picture').length ? Math.round(100 * (1 - Number(page.find<HTMLElement>('.wl-sky-ground').style.getPropertyValue('--wl-sky-ground-veil')))) : null),
    range: (key: string) => opened.row(key).querySelector<HTMLInputElement>('input[type="range"]')!,
    tiles: () => page.all('#look-pictures [role="radio"]').map((t) => t.textContent),
  };
}
/** A slider under the finger: each value on its way, and where it is let go. */
export function slide(range: HTMLInputElement, values: number[], letGo = true): void {
  const put = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  for (const value of values) act(() => { put.call(range, String(value)); range.dispatchEvent(new window.Event('input', { bubbles: true })); });
  if (letGo) act(() => { range.dispatchEvent(new window.Event('change', { bubbles: true })); });
}
export const wait = (ms: number) => act(async () => { await new Promise((ok) => setTimeout(ok, ms)); });
