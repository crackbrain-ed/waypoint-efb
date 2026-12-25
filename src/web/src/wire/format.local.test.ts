// The clock's list: the time, the date and the offset of the PC, at midnight, in three zones, and on the day the clocks change.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { yourTime } from './format.local.ts';

const own = process.env.TZ;
after(() => { if (own === undefined) delete process.env.TZ; else process.env.TZ = own; });
/** As a PC in that zone says it. */
const at = (iso: string, zone: string) => { process.env.TZ = zone; return Object.values(yourTime(iso)).join(' | '); };

test('E11b.10: around midnight each zone has its own date', () => {
  assert.equal(at('2026-01-09T23:59:59Z', 'Europe/Amsterdam'), '00:59 | Saturday 10 January | UTC+1');
  assert.equal(at('2026-01-10T00:00:00Z', 'Europe/London'), '00:00 | Saturday 10 January | UTC');
  assert.equal(at('2026-01-10T00:00:00Z', 'America/St_Johns'), '20:30 | Friday 9 January | UTC-3:30');
  assert.equal(at('2025-12-31T23:30:00Z', 'Asia/Kolkata'), '05:00 | Thursday 1 January | UTC+5:30');
  // The furthest from UTC there is, to both sides.
  assert.equal(at('2026-02-28T11:00:00Z', 'Pacific/Kiritimati'), '01:00 | Sunday 1 March | UTC+14');
  assert.equal(at('2026-03-01T10:59:00Z', 'Pacific/Pago_Pago'), '23:59 | Saturday 28 February | UTC-11');
});

test('E11b.10: on the day the clocks change the offset is that of the minute', () => {
  assert.equal(at('2026-03-29T00:59:00Z', 'Europe/Amsterdam'), '01:59 | Sunday 29 March | UTC+1');
  assert.equal(at('2026-03-29T01:00:00Z', 'Europe/Amsterdam'), '03:00 | Sunday 29 March | UTC+2');
  // The same hour twice in autumn: only the offset tells them apart.
  assert.equal(at('2026-10-25T00:30:00Z', 'Europe/Amsterdam'), '02:30 | Sunday 25 October | UTC+2');
  assert.equal(at('2026-10-25T01:30:00Z', 'Europe/Amsterdam'), '02:30 | Sunday 25 October | UTC+1');
  assert.equal(at('2026-03-08T07:00:00Z', 'America/New_York'), '03:00 | Sunday 8 March | UTC-4');
});
