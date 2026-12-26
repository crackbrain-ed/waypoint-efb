// Every colour of the themes and its job in words, by group. themes.test.ts holds it to tokens.css.
export const JOBS: Record<string, Record<string, string>> = {
  'The ground and what lies on it': {
    ground: 'the page without a sky, and the inside of a stop on the line',
    panel: 'what opens over the page: a list, a dialog, a sheet',
    box: 'a box in a form; over your own picture as solid as you set it',
    raised: 'a row or a button under the pointer',
    picked: 'the chosen one in a list',
    rule: 'the hairline between two rows',
    edge: 'the frame of a control, a stop still ahead, the line where ATC is not known',
    'edge-strong': 'the same frame under the pointer, and the line flown offline',
  },
  'Words': {
    text: 'what you read first, and the line where no ATC is seen',
    muted: 'labels, units, old values',
    inverse: 'the ground of Your turn, and the stop you are at',
    'on-inverse': 'words on that ground',
  },
  'Colours with a meaning': {
    accent: 'what wayPoint does, and where you are',
    'accent-strong': 'the same under the pointer',
    'on-accent': 'words on the accent',
    caution: 'look at this',
    danger: 'it failed',
    ok: 'online, done well',
  },
  'Over the page': {
    dim: 'the page behind a dialog',
    shadow: 'the one shadow, under a list that opens',
    mask: 'how the line fades at its ends; never seen itself',
  },
  'Drawings behind the words': {
    'city-far': 'the houses far away', 'city-mass': 'the houses in front', 'city-landmark': 'the building you know the city by',
    cloud: 'cloud', storm: 'the cloud of a thunderstorm', bolt: 'its bolt', rain: 'the strokes of rain', snow: 'the dots of snow', fog: 'fog over the ground', star: 'stars at night; none in Light',
  },
  'Charts, the globe and codes': {
    chart: 'the figures of a chart', 'chart-newest': 'the newest one', 'chart-band': 'the band to aim for', 'chart-grid': 'the lines of a scale',
    sea: 'the sea on the globe', land: 'the land on the globe', 'qr-ground': 'the paper of a code to scan', 'qr-mark': 'its squares',
  },
};
