// The gallery's scenes of what stands around a page, and of an interrupted flight, are what the page draws.
//   UPDATE_SCENES=1 node --test src/pages/around/standingScenes.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import { after, test } from 'node:test';
import { hold, load, openLine, shownNow, tick, type Shown } from '../../testing/aroundViews.ts';
import { act, close, document, source } from '../../testing/dom.ts';
import { openStanding, standing } from '../../testing/standing.ts';
import { interruptedOf } from '../../stage/interrupted.ts';
import { headOf } from '../../stage/head.ts';

after(close);
const { valueProps } = await source('/src/pages/stageParts.tsx') as typeof import('../stageParts.tsx');
const { VERSION } = await source('/src/version.ts') as typeof import('../../version.ts');

/** The first line as its component takes it, read from what is drawn. */
function bannerNow() {
  const at = document.querySelector<HTMLElement>('.wl-page-around__also .wl-banner, .wl-banner');
  const banner = [...document.querySelectorAll<HTMLElement>('.wl-banner')].find((b) => !b.closest('.wl-popover')) ?? at;
  if (!banner) return null;
  return {
    tone: banner.dataset.tone, icon: banner.querySelector('use')!.getAttribute('href')!.replace('#wl-i-', ''), text: banner.querySelector('[role="status"]')!.textContent!.replace(VERSION, '1.1.0'),
    count: banner.querySelector('.wl-banner__count')?.textContent ?? undefined, work: banner.querySelector('.wl-working-ring') ? true : undefined,
    // Where a link leads is no matter for a picture, and no address stands in the design's files.
    actions: [...banner.querySelectorAll<HTMLElement>('.wl-banner__actions > *')].map((a) => ({ text: a.textContent!, press: a.dataset.press!, href: a.tagName === 'A' ? '#' : undefined, opens: a.hasAttribute('aria-expanded') || undefined })),
  };
}

test('the lines and the clock: the scenes are what the page draws', async (t) => {
  const zone = process.env.TZ, now: Record<string, unknown> = {};
  process.env.TZ = 'Europe/Amsterdam';
  t.after(() => { if (zone === undefined) delete process.env.TZ; else process.env.TZ = zone; });
  for (const [name, view] of Object.entries(standing)) {
    const open = await openStanding(view), banner = bannerNow(), clock = document.querySelector('.wl-header__clock')!.firstChild!.textContent;
    let panel: Shown | undefined;
    if (view.opens) { await open.press(view.opens); panel = JSON.parse(JSON.stringify(shownNow()).replaceAll(VERSION, '1.1.0')); }
    now[name] = { banner, clock, old: view.lost, opens: view.opens, panel };
    open.end();
  }
  hold('standing', now as never);
});

test('an interrupted flight: the scenes are what the page draws', async () => {
  const now: Record<string, unknown> = {};
  for (const [name, snapshot, lost, press] of [['interrupted', 'interrupted-sim-closed', false], ['restart', 'interrupted-restart', false], ['known', 'interrupted-sim-closed', false, 'more.value'], ['end', 'interrupted-restart', false, 'int.ask'], ['waiting', 'resume-waiting', false], ['silent', 'interrupted-sim-closed', true]] as const) {
    const s = load(snapshot), d = interruptedOf(s, { lost })!, { callsign, from, to, free, meta, clock } = headOf(s), { page, end } = await openLine(s, { lost });
    let panel: Shown | undefined;
    if (press) { act(() => page.find(`[data-press="${press}"]`).click()); await tick(); panel = shownNow(); }
    now[name] = {
      title: d.list.title, header: { callsign, from, to, free, meta, clock, old: lost }, sentence: { ...d.sentence, words: d.sentence.text, text: undefined },
      values: d.values.map((v) => ({ ...valueProps(v, s.now, lost), word: v.wire === 'int.position' || undefined, more: v.more.rows.length ? { press: 'more.value', open: false } : undefined })),
      buttons: (['filled', 'quiet'] as const).flatMap((kind) => { const b = d.buttons[kind]; return b ? [{ kind, icon: b.icon ?? undefined, label: b.label, press: b.press, disabled: b.disabled }] : []; }),
      line: d.picture.model, label: d.picture.label, list: d.picture.list, opens: press, panel,
    };
    end();
  }
  hold('resume', now as never);
});
