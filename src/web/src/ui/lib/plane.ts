// The shipped drawings of the aircraft as outlines, and how one stands on its place. Which drawing belongs to a type is the page's to say.

/** The plane for a type nobody named or knows, in its own units. Its last outline is the wheels. */
export const GENERAL = [
  'M-15.5 -0.9 6.5 -2.6C11 -2.7 14.6 -1.4 16 0.5 14.8 2.2 11.5 2.9 7.5 2.9H-9.5C-12.5 2.9-14.6 1.6-15.5-0.9Z',
  'M-15.2-1-18.2-8.6H-14.6L-8.6-1.6Z',
  'M-9.5 0.4-16.4 -0.9-17 0.3-12 1.7Z',
  'M1.5 1.6-6.2 7.2H-3.4L6.4 1.6Z',
  'M-2.2 4.1H1.9A1.25 1.25 0 0 1 1.9 6.6H-2.2Z',
];
/** The same plane as it stands on the line in the air: its back is level, where the one above rises by 4 degrees to the nose. */
export const LEVEL = ['M-15.5 -2.2H7C11.4 -2.2 14.6 -1.2 16 0.5 14.8 2.2 11.5 2.9 7.5 2.9H-8C-12 2.9-14.8 1-15.5-2.2Z', ...GENERAL.slice(1)];
/** How long it is, and how far its wheels are under its origin. */
export const GENERAL_LENGTH = 34, GENERAL_WHEELS = 6.6;

/** An aircraft seen from above with its nose up, 30 long, around its middle. */
export const FROM_ABOVE = 'M0-15C2-15 2.4-11 2.4-7L15 3V6L2.4 2V9L6 12V14L0 12.5L-6 14V12L-2.4 9V2L-15 6V3L-2.4-7C-2.4-11-2-15 0-15Z';

/** The inside of a shipped drawing, with its gear or without, and its lowest point in drawing units. Seen a little from
 *  below, the near engine of some hangs under the wheels, by a pixel or two at most. */
export function shapeOf(drawing: string, gear: boolean): { markup: string; lowest: number } {
  const body = drawing.replace(/^[\s\S]*?<svg[^>]*>/, '').replace(/<\/svg>\s*$/, '');
  const markup = gear ? body.replace(/<g id="gear" display="none">/, '<g>') : body.replace(/<g id="gear"[\s\S]*?<\/g>/, '');
  return { markup, lowest: Math.max(...Array.from((markup.match(/ d="[^"]*/g) ?? []).join(' ').matchAll(/-?[\d.]+ ?(-?[\d.]+)/g), (m) => Number(m[1]))) };
}

/** The outlines of a shipped drawing, to be drawn one by one: nothing of the file becomes markup. */
export function outlinesOf(drawing: string, gear: boolean): { paths: { d: string; opacity?: string }[]; lowest: number } {
  const { markup, lowest } = shapeOf(drawing, gear);
  const of = (tag: string, name: string) => new RegExp(`\\s${name}="([^"]*)"`).exec(tag)?.[1];
  return { lowest, paths: Array.from(markup.matchAll(/<path\b[^>]*>/g), ([tag]) => ({ d: of(tag, 'd') ?? '', opacity: of(tag, 'opacity') })) };
}

/** Where the shape stands from its place on the line: its wheels on the ground, or its origin on the flown line. */
export function stand(scale: number, lowest: number, pitch: number, grounded: boolean): string {
  const n = (v: number) => +v.toFixed(4);
  return [`translate(${[0, grounded ? n(-lowest * scale) : 0].join(' ')})`, `rotate(${-pitch})`, `scale(${n(scale)})`].join(' ');
}
