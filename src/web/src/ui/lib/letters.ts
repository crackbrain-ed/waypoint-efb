// What the letters of the typeface measure, where a part has to end on a line and not only near it. letters.test.ts holds the figures to the typeface.

/** The empty side before a figure or a capital in the bold face, in thousandths of its size. */
const SIDE: Record<string, number> = {
  0: 19, 1: 69, 2: 56, 3: 75, 4: 20, 5: 71, 6: 42, 7: 70, 8: 41, 9: 35, A: 3, B: 44, C: 12, D: 49, E: 42, F: 42, G: 12, H: 40, I: 39, J: -30, K: 44, L: 43, M: 35, N: 49, O: 31, P: 41, Q: 31, R: 42, S: 15, T: 7, U: 39, V: -8, W: 2, X: -17, u: 65, n: 65, Y: -10, Z: -2,
};
/** Takes it off, but for the pixel a small letter has as well: so a very large word begins where the small ones over and under it do. */
export const atEdge = (text: string) => ({ position: 'relative' as const, left: `calc(var(--wl-size-hair) - ${(SIDE[text[0]] ?? 0) / 1000}em)` });
/** The same for a frequency, which ends at the right edge as well: a figure has at least so much air after it. */
export const atEdges = (text: string) => ({ ...atEdge(text), marginRight: `calc(var(--wl-size-hair) - ${((SIDE[text[0]] ?? 0) + 60) / 1000}em)` });

/** How wide the plain face draws a letter, in thousandths of its size. */
const WIDTHS: Record<number, string> = { 250: ',', 300: '.:Iij', 350: ' l', 400: 'frt', 450: '-Js', 500: 'cz', 525: 'a', 550: 'FLSekvxy', 650: '0369258147ABDGRVX', 700: 'HU', 750: 'Nw', 800: 'OQ', 900: 'Mm', 950: 'W' };
const wide = new Map(Object.entries(WIDTHS).flatMap(([width, letters]) => [...letters].map((l) => [l, Number(width)] as const)));
export const widthOf = (text: string, size: number) => ([...text].reduce((sum, l) => sum + (wide.get(l) ?? 600), 0) * size) / 1000;
