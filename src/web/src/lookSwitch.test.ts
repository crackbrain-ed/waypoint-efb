import assert from 'node:assert/strict';
import { test } from 'node:test';
import { lookFrom } from './lookSwitch.ts';

test('risk 1: the pages of today are drawn unless the address asks for the new ones', () => {
  for (const search of ['', '?', '?motion=still', '?scene=cruise']) assert.equal(lookFrom(search), null, search);
});

test('risk 2: only the exact words count, once each', () => {
  assert.deepEqual([lookFrom('?look=line'), lookFrom('?look=line&motion=still'), lookFrom('?motion=still&look=line')], [{ still: false }, { still: true }, { still: true }]);
  for (const look of ['Line', 'LINE', 'line ', 'lines', 'line%20', '%6Cine', 'l%69ne', '', '1', '../line', '<b>line</b>', 'line/../x']) assert.equal(lookFrom(`?look=${look}`), null, look);
  for (const search of ['?look', '?Look=line', '?xlook=line', '?look=line&look=line', '?look=line&look=old', '?look=line=', '#look=line', '?a?look=line']) assert.equal(lookFrom(search), null, search);
  for (const motion of ['Still', 'reduced', '', 'still ', 'still&motion=still', '1']) assert.deepEqual(lookFrom(`?look=line&motion=${motion}`), { still: false }, motion);
});
