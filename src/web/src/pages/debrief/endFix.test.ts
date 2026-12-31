// "This is not right" on how a flight ended: what is sent, for which flight, and that it stays away while the end is asked.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, document, media, window } from '../../testing/dom.ts';
import { openDebrief } from '../../testing/debrief.ts';
import { debriefViews } from '../../testing/debriefViews.ts';
import { flightViews } from '../../testing/flightViews.ts';
import { tick } from '../../testing/line.ts';
import { openFlight } from '../../testing/openBook.ts';

after(close);
const at = (id: string) => document.querySelectorAll<HTMLElement>(`[data-press="${id}"]`), chosen = (id: string, value: string) => [...at(id)].find((e) => (e as HTMLButtonElement).value === value)!;
const type = (field: HTMLElement, text: string) => act(() => { Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, text); field.dispatchEvent(new window.Event('input', { bubbles: true })); });

test('what was chosen goes out once with its flight, and what was not touched stays as it was seen', async () => {
  const { page, sent, end } = await openDebrief(debriefViews.elsewhere());
  page.click(at('fix.open')[0]);
  page.click(chosen('fix.report', 'none'));
  page.click(at('fix.save')[0]);
  page.click(at('fix.save')[0]);
  await tick();
  const [{ url, body }, ...more] = sent, id = debriefViews.elsewhere().told.flight!.id;
  assert.deepEqual([url, body, more.length], [`/api/flights/${id}/end-correction`, { report: 'none' }, 0]);
  await sent[0].answer({ error: { message: 'Answer the question about this flight first.', code: 'answer-first' } }, 409);
  assert.match(document.querySelector('.wl-dialog')!.textContent!, /Answer the question about this flight first\./);
  end();
});

test('what the pilot had said of the report before is not told as seen', async () => {
  const { page, end } = await openDebrief(debriefViews.corrected());
  assert.match(page.find('[data-v="deb.end"]').textContent!, /Arrived at XEXB wayPoint saw "Diverted to XEXC"\.Report sent Before, you said "No report"\.You said so on 10 Jan, 10:55Z\./);
  end();
});

test('a diversion never starts with the airport of another end', async () => {
  const { page, end } = await openDebrief({ ...debriefViews.done(), own: false });
  page.click(at('fix.open')[0]);
  page.click(chosen('fix.end', 'stopped'));
  assert.equal((at('fix.airport')[0] as HTMLInputElement).value, 'XEXB');
  page.click(chosen('fix.end', 'diverted'));
  assert.equal((at('fix.airport')[0] as HTMLInputElement).value, '');
  end();
});

test('the flight that has just ended says its arrival and its report once, and an open report by its own state', async () => {
  const arrived = await openDebrief(debriefViews.done());
  assert.doesNotMatch(arrived.page.find('[data-v="deb.end"]').textContent!, /Arrived|eport/);
  arrived.end();
  const { end: was } = debriefViews.corrected().debrief, done = debriefViews.done(), reported = await openDebrief({ ...done, debrief: { ...done.debrief, end: { ...was!, seen: { ...was!.seen, kind: 'arrived', airport: 'XEXB' }, said: { ...was!.said!, kind: null, airport: null } } } });
  assert.match(reported.page.find('.wl-app-shell__values').textContent!, /you said so/);
  assert.doesNotMatch(reported.page.find('[data-v="deb.end"]').textContent!, /You said so/);
  reported.end();
  const { told, debrief, own } = debriefViews['your turn'](), corrected = debriefViews.corrected().debrief.end!, again = await openDebrief({ told, own, debrief: { ...debrief, end: { ...corrected, reportToo: false, said: { ...corrected.said!, kind: null, airport: null } } } });
  assert.match(again.page.find('.wl-app-shell__values').textContent!, /Not sent yet/);
  assert.doesNotMatch(again.page.find('[data-v="deb.end"]').textContent!, /You said so|eport/);
  again.end();
});

test('an earlier correction is there to change, with its airport, and can be taken back', async () => {
  const { page, sent, end } = await openDebrief({ ...debriefViews.done(), debrief: debriefViews.corrected().debrief });
  assert.match(page.find('.wl-app-shell__values').textContent!, /you said so/);
  assert.match(page.find('[data-v="deb.end"]').textContent!, /Arrived at XEXB wayPoint saw "Diverted to XEXC"\.You said so on 10 Jan, 10:55Z\./);
  page.click(at('fix.open')[0]);
  assert.equal(at('fix.airport').length, 0);
  page.click(at('fix.undo')[0]);
  await tick();
  assert.match(sent[0].url, /\/end-correction\/undo$/);
  end();
});

test('while the question at its end is open there is no other way to say it', async () => {
  for (const name of ['asked', 'folded', 'submit'] as const) {
    const { end } = await openDebrief(debriefViews[name]());
    assert.equal(at('fix.open').length, 0, name);
    end();
  }
});

test('the page of a flight has it too, on the PC and on a phone', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const view = Object.values(flightViews)[0](), { page, sent, end } = await openFlight({ ...view, debrief: { ...view.debrief!, end: debriefViews.elsewhere().debrief.end } });
    page.click(at('fix.open')[0]);
    type(at('fix.airport')[0], 'xexd');
    page.click(at('fix.save')[0]);
    await tick();
    assert.deepEqual([sent[0].url, sent[0].body], [`/api/flights/${view.id}/end-correction`, { end: 'diverted', airport: 'XEXD' }]);
    end();
  }
  media.phone = false;
});
