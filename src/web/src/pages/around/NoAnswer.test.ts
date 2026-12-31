// A page that never heard of the core, a page that lost it, and the settings that can't be read over the start page.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openLine, shown, tick } from '../../testing/line.ts';
import { at, called } from '../../testing/awayViews.ts';
import { settingsGone, unsaved } from '../../testing/missingViews.ts';
import { load } from '../../testing/snapshots.ts';

after(close);

test('risk 7: without a snapshot and without the core there is the frame and one sentence, and no value and no press; the first answer draws the page', async () => {
  const { page, end } = await openLine(null, { lost: true });
  assert.equal(page.all('.wl-sentence').length, 1);
  assert.equal(page.text('.wl-sentence__words'), "wayPoint isn't answering.");
  assert.equal(page.find('.wl-sentence').dataset.tone, 'caution');
  assert.equal(document.querySelectorAll('[data-press], [data-v], .wl-line, .wl-header').length, 0);
  assert.ok(page.all('button').every((b) => (b as HTMLButtonElement).disabled), 'no place can be opened');
  assert.equal(document.querySelectorAll('.wl-sky-ground__picture').length, 0, 'no picture is behind it');
  const drawn = page.find('.wl-app-shell').outerHTML;
  page.update(load('vatsim-cruise'), false);
  await shown(page);
  assert.equal(page.find('.wl-lead-value').dataset.v, 'air.togo');
  assert.doesNotMatch(document.body.textContent!, /isn't answering/);
  end();

  // The scene of the gallery is this page.
  const { default: Scene } = await source('/src/ui/gallery/scenes/no-answer.tsx'), at = document.body.appendChild(document.createElement('div')), root = createRoot(at);
  act(() => root.render(createElement(Scene, {})));
  const plain = (html: string) => html.replace(/(id="|url\(#)[^")]*/g, '$1');
  assert.equal(plain(at.querySelector('.wl-app-shell')!.outerHTML), plain(drawn));
  act(() => root.unmount());
});

test('before the first answer nothing is said to be lost', async () => {
  const { page, end } = await openLine(null);
  assert.doesNotMatch(document.body.textContent!, /isn't answering/);
  assert.equal(page.all('.wl-sentence').length, 0);
  end();
});

test('risk 3: once the core is lost no press of the flight can be used, nothing turns, and every value is old', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'), { still: false });
  page.update(load('vatsim-cruise'), true);
  await shown(page);
  const buttons = page.all('.wl-button[data-press]') as HTMLButtonElement[];
  assert.ok(buttons.length > 0 && buttons.filter((b) => !['line.more', 'more.open'].includes(b.dataset.press!)).every((b) => b.disabled || b.closest('.wl-header')), buttons.map((b) => b.outerHTML).join('\n'));
  for (const b of buttons) if (b.dataset.press?.startsWith('away.')) page.click(b);
  // The view of the line is the page's own.
  page.click('[data-press="line.whole"][value="leg"]');
  assert.equal(page.find('[data-press="line.whole"][aria-checked="true"]').textContent, 'Leg');
  assert.equal(sent.length, 0);
  assert.ok(page.all('.wl-value[data-v^="air."], .wl-lead-value').every((v) => v.dataset.state === 'stale'));
  assert.equal(page.all('[data-act][data-work="true"]').length, 0);
  end();
});

test('risk 5: a press the other window was first with: the core\'s refusal is the sentence, and it was sent once', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'));
  page.click('[data-press="away.leave"]');
  page.click('[data-press="away.leave"]');
  await tick();
  assert.equal(sent.length, 1);
  await sent[0].answer({ error: { code: 'too-late', message: 'You are away already.' } }, 409);
  assert.equal(page.text('.wl-sentence__words'), 'You are away already.');
  assert.equal(page.find('.wl-sentence').dataset.tone, 'failed');
  assert.equal(sent.length, 1, 'nothing goes out again by itself');
  end();
});

test('E2.10: the start page and the first questions say once that the settings can\'t be read, until they can', async () => {
  for (const stored of [true, false]) {
    const start = () => { const s = load('start-empty'); s.setup = { ...s.setup!, stored }; return s; };
    const { page, end } = await openLine(settingsGone(start()));
    const said = () => page.all('[data-v="set.unread"]').map((e) => e.querySelector('[role="status"]')!.textContent);
    assert.deepEqual(said(), ["Your settings were not read. No service is asked until they are."], stored ? 'start' : 'the first questions');
    page.update(start(), false);
    await tick();
    assert.deepEqual(said(), []);
    end();
  }
});

test('E2.10: a flight on a page of today, and one that was interrupted, say it once over the head, and a stage of its own has it as the sentence alone', async () => {
  for (const [name, inLine] of [['vatsim-on-stand', 0], ['starting-tools', 0], ['interrupted-restart', 1], ['resume-waiting', 1], ['vatsim-cruise', 0]] as const) {
    const { page, end } = await openLine(settingsGone(load(name)));
    assert.equal(page.all('[data-v="set.unread"]').length, inLine, name);
    assert.equal(document.body.textContent!.split("Your settings were not read").length - 1 >= 1, true, name);
    page.update(load(name), false);
    await tick();
    assert.doesNotMatch(document.body.textContent!, /settings were not read/, name);
    end();
  }
});

test('risk 1: in a time away, with the flight not saved, a controller\'s message is on the page as its own question, and Clear is sent once', async () => {
  const s = unsaved(called(at('planWaits'))), { page, sent, end } = await openLine(s), words = page.all('.wl-sentence__words').map((e) => e.textContent!);
  assert.match(words[0], /^wayPoint can't use your flights file\./);
  assert.ok(words.some((w) => /wants to talk to you/.test(w)) && words.some((w) => /^Your flight plan is filed/.test(w)), words.join('\n'));
  page.click('[data-press="atc.clear"]');
  page.click('[data-press="atc.clear"]');
  await tick();
  assert.equal(sent.length, 1);
  end();
});
