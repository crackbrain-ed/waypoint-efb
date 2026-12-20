// The last line of the dispatch ticket, drawn by itself: no example flight ends its run with the ticket still open.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { askQueue } from './asks.ts';
import { act, close, createElement, createRoot, document, source } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';

after(close);

test('the ticket says every step is done only while Pegasus is not said to be behind', async () => {
  const { DispatchRun } = await source('/src/components/DispatchRun.tsx');
  const said = "Pegasus hasn't started the flight. wayPoint needs you: press Continue in Pegasus.";
  for (const words of [undefined, said]) {
    const snapshot = load('vamsys-pegasus-start');
    snapshot.flight!.pegasusNotStarted = words;
    const nothing = () => {};
    document.body.innerHTML = '';
    const host = document.body.appendChild(document.createElement('div'));
    const root = createRoot(host);
    await act(async () => root.render(createElement(DispatchRun, {
      snapshot, busy: false, lost: false, queue: { ...askQueue(snapshot, null), current: null }, front: null, onFront: nothing, post: nothing,
      onCopy: nothing, onStop: null, onRecord: nothing, onFlows: nothing, onDismissSim: nothing, loadEvents: () => new Promise(() => {}),
    })));
    assert.equal(host.querySelector('.fx-step[data-row="all"] .fx-step__say')?.textContent, words ?? 'Every step is done.');
    act(() => root.unmount());
  }
});
