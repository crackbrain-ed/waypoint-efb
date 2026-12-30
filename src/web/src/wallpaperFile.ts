// The pilot's file as wayPoint keeps it: a JPEG no larger than the screens need, and a small one for Settings.
const TYPES = ['image/jpeg', 'image/png', 'image/webp'];
export const ACCEPT = TYPES.join(',');
const MAX_BYTES = 20 * 1024 * 1024;
const THUMB_WIDTH = 400;
// JPEG has no transparency: what was see-through gets the dark theme's app background.
const BEHIND = '#0a0b0d';
const NOT_A_PICTURE = 'That file is not a picture wayPoint can use.';

/** At most 2560 wide and 8192 high, never enlarged. */
export function fit(width: number, height: number) {
  const by = Math.min(1, 2560 / width, 8192 / height);
  return { width: Math.max(1, Math.round(width * by)), height: Math.max(1, Math.round(height * by)) };
}

function written(picture: ImageBitmap, width: number, height: number): Promise<Blob> {
  const canvas = document.createElement('canvas');
  [canvas.width, canvas.height] = [width, height];
  const context = canvas.getContext('2d');
  if (!context) return Promise.reject(new Error(NOT_A_PICTURE));
  context.fillStyle = BEHIND;
  context.fillRect(0, 0, width, height);
  context.drawImage(picture, 0, 0, width, height);
  return new Promise((resolve, reject) => canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error(NOT_A_PICTURE))), 'image/jpeg', 0.85));
}

/** Throws with the words to show. */
export async function prepare(file: File): Promise<{ picture: Blob; thumb: Blob }> {
  if (!TYPES.includes(file.type)) throw new Error('Choose a JPG, PNG or WebP picture.');
  if (file.size > MAX_BYTES) throw new Error('The picture is too large: 20 MB at most.');
  const source = await createImageBitmap(file).catch(() => { throw new Error(NOT_A_PICTURE); });
  try {
    const whole = fit(source.width, source.height);
    const picture = await written(source, whole.width, whole.height);
    const width = Math.min(THUMB_WIDTH, whole.width);
    const thumb = await written(source, width, Math.max(1, Math.round((whole.height * width) / whole.width)));
    return { picture, thumb };
  } finally {
    source.close();
  }
}
