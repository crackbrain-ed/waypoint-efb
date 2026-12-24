// Less movement in the new look on the PC: Windows' own setting and the one of wayPoint both put the page in still mode,
// where the parts of src/ui stand still by their styles.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, document, window } from './testing/dom.ts';
import { openLine } from './testing/line.ts';
import { load } from './testing/snapshots.ts';

after(close);

test("less movement by Windows or by wayPoint's setting stands on the root, and neither leaves the page moving", async () => {
  const before = window.matchMedia, less = (matches: boolean) => Object.assign(window, { matchMedia: (query: string) => ({ matches: matches && query.includes('reduced-motion'), addEventListener() {}, removeEventListener() {} }) });
  const look = (reduceMotion: boolean) => ({ ...load('vatsim-cruise'), look: { panelOpacity: 100, showTips: true, reduceMotion } });
  try {
    for (const [windows, own, says] of [[false, false, null], [true, false, 'still'], [false, true, 'still']] as const) {
      less(windows);
      const { end } = await openLine(look(own), { still: false });
      assert.equal(document.documentElement.getAttribute('data-wl-motion'), says, `Windows ${windows}, wayPoint ${own}`);
      end();
    }
  } finally { Object.assign(window, { matchMedia: before }); }
});
