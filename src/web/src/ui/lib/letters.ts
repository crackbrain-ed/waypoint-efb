// What the letters of the typeface measure, where a part has to end on a line and not only near it. letters.test.ts holds the figures to the typeface.

/** The empty side before a figure or a capital in the bold face, in thousandths of its size. */
const SIDE: Record<string, number> = {
  0: 19, 1: 69, 2: 56, 3: 75, 4: 20, 5: 71, 6: 42, 7: 70, 8: 41, 9: 35, A: 3, B: 44, C: 12, D: 49, E: 42, F: 42, G: 12, H: 40, I: 39, J: -30, K: 44, L: 43, M: 35, N: 49, O: 31, P: 41, Q: 31, R: 42, S: 15, T: 7, U: 39, V: -8, W: 2, X: -17, u: 65, n: 65, Y: -10, Z: -2,
};
/** Takes it off, but for the pixel a small letter has as well: so a very large word begins where the small ones over and under it do. */
export const atEdge = (text: string) => ({ style: { position: 'relative' as const, left: `calc(var(--wl-size-hair) - ${(SIDE[text[0]] ?? 0) / 1000}em)` } }).style;
/** The same for a frequency, which ends at the right edge as well: a figure has at least so much air after it. */
export const atEdges = (text: string) => ({ style: { ...atEdge(text), marginRight: `calc(var(--wl-size-hair) - ${((SIDE[text[0]] ?? 0) + 60) / 1000}em)` } }).style;

/** How wide the plain face draws a letter, in thousandths of its size. */
const WIDTHS: Record<string, number> = {
  ',': 250, '.': 300, ':': 300, I: 300, i: 300, j: 300, ' ': 350, l: 350, f: 400, r: 400, t: 400, '-': 450, J: 450, s: 450, c: 500, z: 500, a: 525,
  F: 550, L: 550, S: 550, e: 550, k: 550, v: 550, x: 550, y: 550, 0: 650, 3: 650, 6: 650, 9: 650, 2: 650, 5: 650, 8: 650, 1: 650, 4: 650, 7: 650, A: 650,
  B: 650, D: 650, G: 650, R: 650, V: 650, X: 650, H: 700, U: 700, N: 750, w: 750, O: 800, Q: 800, M: 900, m: 900,
  W: 950,
};
export const widthOf = (text: string, size: number) => ([...text].reduce((sum, l) => sum + (WIDTHS[l] ?? 600), 0) * size) / 1000;
