// One status, said once (1.0.11, N2): a check mark is the word "done". Everywhere else a status word stands without a check (N2b, X28b).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { askQueue } from './asks.ts';
import { chainProgress } from './flyModel.ts';
import { load } from './testing/snapshots.ts';
import { ticketView } from './ticket.ts';

test('N2.1: a closed ask in the list says its time, not "Done" again', () => {
  const s = load('vamsys-pegasus-start');
  const when = Object.fromEntries(askQueue(s, null).items.filter((i) => i.state === 'closed').map((i) => [i.ask!.state, i.when]));
  assert.deepEqual(when, { seen: 'Seen by wayPoint 10:00Z', done: '10:00Z' });
  const skipped = askQueue(load('starting-held-skipped'), null).items.filter((i) => i.ask?.state === 'skipped');
  assert.deepEqual(skipped.map((i) => i.when), ['10:00Z']);
});

test('N2.1: Dispatch\'s Plan step done without a plan read has no word; "Plan read" stays', () => {
  const s = load('vamsys-pegasus-start');
  const plan = () => chainProgress(s, '').find((c) => c.id === 'plan');
  assert.deepEqual([plan()?.state, plan()?.tool], ['done', 'Plan read']);
  s.flight!.plan = null;
  assert.deepEqual([plan()?.state, plan()?.tool], ['done', '']);
});

test('N2b.1, X28b: a plan filed as it is says "The same" without a check on its tile; one that differs keeps its mark', () => {
  const tile = (same: boolean) => {
    const s = load('vamsys-submit');
    s.flight!.network!.filing = { ...s.flight!.network!.filing, same, differences: same ? [] : [{ filed: 'XEXA', planned: 'XEXB' }] as never };
    const found = ticketView(s, askQueue(s, null), null).open.values.find((v) => v.key === 'check');
    return found && [found.value!.map((p) => p.text).join(''), found.icon];
  };
  assert.deepEqual(tile(true), ['The same', 'clipboard']);
  assert.deepEqual(tile(false), ['Differs', 'mismatch']);
});
