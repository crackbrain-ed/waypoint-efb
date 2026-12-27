// The script as it ships, run on a stand-in for the tablet.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { script } from '../build.mjs';
import { rules } from '../testing/rules.mjs';
import { tablet } from '../testing/standIn.mjs';

const built = await script();
const HOLD = ['trigger', 'FOCUS_INPUT_FIELD', { title: 'wayPoint', description: '', default_text: '', is_numeric: false, is_efb: true }];
const RELEASE = ['trigger', 'UNFOCUS_INPUT_FIELD', 'waypoint-field'];

test('the app: its name, its icon and its style file, for every aircraft, asleep when put away', async () => {
  const t = await tablet(built);
  assert.equal(t.app.name, 'wayPoint');
  assert.equal(t.app.internalName, 'WayPointApp');
  assert.equal(t.app.icon, 'coui://html_ui/efb_ui/efb_apps/WayPointApp/Assets/app-icon.svg');
  assert.equal(t.css.href, 'coui://html_ui/efb_ui/efb_apps/WayPointApp/WayPointApp.css');
  assert.equal(t.app.compatibleAircraftModels, undefined);
  assert.equal(t.app.SuspendMode, 0);
  assert.equal(t.asked.length, 0, "nothing but the cards' question before the pilot opens it");
});

rules({
  built, make: (how) => tablet(built, how), HOLD, RELEASE, ways: ['onPause', 'onClose', 'destroy'],
  installed: [['trigger', 'EFB_APP_INSTALLED', 'wayPoint', 'WayPointApp', '1.0.3', '']],
  cards: true,
  plain: ['Coherent', 'Map', 'Object', 'Promise', 'clearInterval', 'document', 'fetch', 'msfssdk', 'setInterval', 'window', 'RegisterViewListener', 'PopUp',
    'Array', 'JSON', 'Number', 'Set'],
});

test('the sim\'s top strip stays free', () => {
  const css = readFileSync(new URL('WayPointApp.css', import.meta.url), 'utf8');
  assert.match(css, /^\.waypoint-app__room \{ position: absolute; left: 0; right: 0; top: 6\.05%; bottom: 0; \}$/m);
});
