// The structure comparison can't see a line that depends on the data, so what each render draws is checked here
// against what its view model and snapshot hold.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { flightScreen } from './flightScreen.ts';
import { openLeg } from './openLeg.ts';
import { ticketShown } from './ticket.ts';
import { close, render, type Page } from './testing/dom.ts';
import { load, names } from './testing/snapshots.ts';
import { stageRail } from './viewModel.ts';

after(close);

const words = (element: Element | null | undefined) => element?.textContent!.replace(/\s+/g, ' ').trim() || null;

function boards(check: (page: Page, screen: ReturnType<typeof flightScreen>, name: string, leg: ReturnType<typeof openLeg> | null) => void) {
  for (const name of names) {
    const snapshot = load(name);
    const page = render(snapshot);
    // While Dispatch runs the ticket is the page.
    check(page, flightScreen(snapshot), name, ticketShown(snapshot) ? null : openLeg(snapshot, false));
    page.unmount();
  }
}

test('every vital is drawn with its state, value, flag, lines and how it was measured', () => {
  boards((page, _screen, name, leg) => {
    if (!leg) return;
    const drawn = page.all('.ol-band .wp-vital').map((e) => {
      const value = e.querySelector('.wp-vital__value')?.cloneNode(true) as Element | undefined;
      value?.querySelector('.wp-vital__flag')?.remove();
      return {
        label: words(e.querySelector('.wp-vital__label')),
        state: e.getAttribute('data-state'),
        value: words(value),
        flag: words(e.querySelector('.wp-vital__flag')),
        also: words(e.querySelector('.wp-vital__also')),
        plan: words(e.querySelector('.wp-vital__plan')),
        measure: [...e.querySelectorAll('.wp-measure__rows > div')].map((row) => [words(row.querySelector('dt')), words(row.querySelector('dd'))]),
        footer: words(e.querySelector('.wp-popover__footer')),
      };
    });
    const held = leg.values.map((v) => ({
      label: v.label,
      state: v.state === 'ok' ? null : v.state,
      value: v.value?.map((p) => `${p.text}${p.unit ?? ''}`).join('') || null,
      flag: v.state === 'plan' ? v.flag ?? 'plan' : v.flag ?? null,
      also: v.also ?? null,
      plan: v.plan ?? null,
      measure: [['Source', v.measure.source], ...(v.measure.age ? [['Age', v.measure.age]] : []), ['Method', v.measure.method]],
      footer: v.measure.footer ?? null,
    }));
    assert.deepEqual(drawn, held, name);
  });
});

test('every also row is drawn with its value and note', () => {
  boards((page, screen, name, leg) => {
    // A brief in words takes their place: brief.test.ts.
    if (!leg || screen.stage === 'resume' || load(name).flight?.brief) return;
    const drawn = page.all('ul[aria-label="Also"] > li').map((e) => words(e)!);
    assert.equal(drawn.length, leg.also.length, name);
    for (const [i, row] of leg.also.entries()) {
      for (const part of [row.label, row.value, row.note]) if (part) assert.ok(drawn[i].includes(part), `${name}: ${part} in ${drawn[i]}`);
    }
  });
});

test('the record draws the time of every stage', () => {
  boards((page, screen, name) => {
    const snapshot = load(name);
    const current = snapshot.flight?.interruption || screen.stage === 'unknown' || screen.stage === 'resume' ? null : screen.stage;
    const facts = stageRail(snapshot, current).flatMap((e) => (e.fact ? [e.fact] : []));
    const drawn = page.all('.wp-stage-rail__list > li > .wp-stage__row .wp-stage__fact').map(words);
    assert.deepEqual(drawn, facts, name);
  });
});

test('one landing rate on every screen that shows it', () => {
  const shown = (name: 'taxi-in' | 'on-stand') => {
    const page = render(load(name));
    const rate = words(page.all('.wp-vital__value').find((e) => e.textContent!.includes('ft/min')));
    page.unmount();
    return rate;
  };
  assert.equal(shown('taxi-in'), '150ft/min');
  assert.equal(shown('on-stand'), '150ft/min');
});

test('the header names Free flight only for a started flight, and says the flight is offline', () => {
  for (const name of names) {
    const snapshot = load(name);
    if (ticketShown(snapshot)) continue;
    const page = render(snapshot);
    assert.equal(page.text('.wp-flight-header__id').includes('Free flight'), !!snapshot.flight?.start, name);
    assert.equal(page.text('.wp-flight-header__network'), 'Offline flight', name);
    page.unmount();
  }
});

test('a connected sim before its first sample is not reported as silent', () => {
  const page = render(load('connected-no-sample'));
  assert.equal(page.all('.wp-app__banner .wp-banner').length, 0);
  assert.doesNotMatch(page.text(), /isn't sending data|No data|stale/i);
  assert.match(page.text('.wp-nav-rail__foot'), /Waiting for a flight/);
  assert.match(page.text('.wp-tool-strip'), /waiting for a flight/);
  page.unmount();
});

test('a flight that began by itself says so in an info banner', () => {
  const page = render(load('climb-by-itself'));
  assert.equal(page.find('.wp-banner').getAttribute('data-tone'), 'info');
  assert.match(page.text('.wp-banner'), /wayPoint started tracking by itself ?at 10:00Z, with no flight open\. Nothing else was started\./);
  page.unmount();
  const started = render(load('climb'));
  assert.equal(started.all('.wp-banner').length, 0);
  started.unmount();
});

test('the record names the Start and lists only what was flown after Prepare', () => {
  const prepare = render(load('prepare'));
  assert.equal(prepare.text('.wp-sheet__sub'), 'Free flight, from XEXA');
  assert.match(prepare.text('.wp-sheet'), /Since Start, 10:00Z/);
  assert.equal(prepare.all('.wp-stage-rail__list > li').length, 9);
  prepare.unmount();
  const cruise = render(load('cruise'));
  assert.equal(cruise.text('.wp-sheet__sub'), 'Free flight · in order');
  assert.doesNotMatch(cruise.text('.wp-sheet'), /Debrief/);
  cruise.unmount();
});

test('the resume board draws what was last seen', () => {
  const page = render(load('resume-waiting'));
  assert.match(page.text('.wp-now-band'), /Last position.*Ground speed was 420 kt.*Level.*FL250.*Heading.*090°/);
  page.unmount();
});
