/** More than this of the picture, in percent, never comes or goes from one pixel to the next: a white picture under a black sky then changes by four steps of 255 at the most. */
export const MOST_FADE_STEP = 1.5;

/** The largest step of the drawn fade between two neighbouring pixels of the window, in percent of the picture. 0 without a fade. */
export function stepsOf(): number {
  const canvas = document.querySelector<HTMLCanvasElement>('.wl-sky-ground__fade');
  if (!canvas) return 0;
  const { width, height } = canvas, points = canvas.getContext('2d')!.getImageData(0, 0, width, height).data, box = canvas.getBoundingClientRect(), veil = Number(canvas.parentElement!.style.getPropertyValue('--wl-sky-ground-veil'));
  const at = (x: number, y: number) => points[(y * width + x) * 4 + 3] / 255;
  let most = 0;
  for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
    if (x) most = Math.max(most, Math.abs(at(x, y) - at(x - 1, y)) * (width / box.width));
    if (y) most = Math.max(most, Math.abs(at(x, y) - at(x, y - 1)) * (height / box.height));
  }
  return most * (1 - veil) * 100;
}
