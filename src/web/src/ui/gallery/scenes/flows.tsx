import { useLayoutEffect } from 'react';
import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { ValueGrid } from '../../base/ValueGrid.tsx';
import { AppRows, type ListedApp } from '../../data/AppRows.tsx';
import { StepList, type ListedStep } from '../../data/StepList.tsx';
import { Choice, type Option } from '../../form/Choice.tsx';
import { SelectBox, type SelectOption } from '../../form/SelectBox.tsx';
import { tabId, Tabs } from '../../form/Tabs.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { SettingRows, type Setting, type SettingPress } from '../../form/SettingRows.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header, type HeaderProps } from '../../shell/Header.tsx';
import { NavRail, type Place } from '../../shell/NavRail.tsx';
import { clockInHead, moreInBar, moreInHead } from '../more.tsx';
import flows from '../../../../../../design-system/line/scenes/flows.json';

/**
 * The Flows page, from data that was worked out once: `line` as it opens, `booking` with the pilot's own booking, `apps` with the found apps,
 * `app` with one of them open, `add` with "Add an app", `report`, `off` with three plugins off, `marks` with what is not set up or not found, `free` without a
 * network, `device` on a phone, `version` with newer versions of the apps and one of them open, `versionOn` with one the pilot switched on, `project` with the project of an added app, `projectOdd` with a long one that can't be compared, `versionDevice` on a phone. pages/flows/flowsScene.test.ts holds the data to the page.
 */
type App = Omit<ListedApp, 'link' | 'more' | 'open'> & { says: string[]; rows: Setting[]; link?: SettingPress };
type Step = Omit<ListedStep, 'link' | 'open' | 'children'> & { says: string[]; rows: Setting[]; apps?: App[]; link?: SettingPress; fix?: SettingPress };
interface Drawn {
  title: string; about?: string; places: Place[]; place: 'pc' | 'device'; header: HeaderProps;
  head: { ways: SelectOption[]; way: string; nets: [Option, Option] | null; net: string };
  flow: { does: string; of: string; yours: string; flown?: string; steps: Step[]; after: Setting[] };
  step?: string; app?: string; found?: { id: string; name: string }[];
}
const all = flows as unknown as Record<string, Drawn>, none = () => {};
export const views = ['line', 'booking', 'apps', 'app', 'add', 'report', 'off', 'connect', 'connectOff', 'marks', 'free', 'device', 'version', 'versionOn', 'project', 'projectOdd', 'versionDevice'];
/** On a phone the change stands below the edge: its picture would be that of `line`. */
export const kept: Record<string, [number, number][]> = { report: [[1280, 800], [1024, 768], [1392, 814], [800, 1280]], versionDevice: [[390, 844], [800, 1280]] };

const texts = (list: string[]) => list.map((text) => <p className="wl-page-flows__text" key={text}>{text}</p>);
const rows = (list: Setting[]) => list.length > 0 && <ul><SettingRows rows={list} words={{ saving: 'Saving', saved: 'Saved' }} onPress={none} link={(l) => <a className="wl-button wl-button--link" data-press={l.press ?? 'acct.find'} href={`https://${l.url}`} target="_blank" rel="noreferrer">{l.words}</a>} /></ul>;
const link = (l?: SettingPress) => l && { text: l.text, name: l.name, press: l.press, onPress: none };

export default function Scene({ view = 'line' }: { view?: string }) {
  const { title, about, places, place, header, head, flow, step, app, found } = all[view], way = head.ways.find((w) => w.id === head.way)!;
  // The open step is in view, as the pilot has it who has just opened it.
  useLayoutEffect(() => {
    const at = document.querySelector(app ? `[data-opens="${app}"]` : `[data-step="${step}"]`), page = document.querySelector('.wl-app-shell__page');
    const show = () => { if (at && page) page.scrollTop += at.getBoundingClientRect().top - page.getBoundingClientRect().top - 24; };
    show();
    // The row of the disconnect is the last of its step: on a phone only a page that is scrolled there shows it.
    if (step !== 'connect') return;
    window.addEventListener('resize', show);
    return () => window.removeEventListener('resize', show);
  }, [step, app]);
  const apps = (list: App[]) => (
    <div data-v="flows.apps">
      <AppRows press="flows.app.on" switchName={(name) => `Start ${name}`} onSwitch={none} opens={{ press: 'flows.app.open', onOpen: none }}
        order={{ onMove: none, press: { earlier: 'flows.move', later: 'flows.move' }, earlier: (name) => `${name} earlier`, later: (name) => `${name} later` }}
        apps={list.map(({ says, rows: own, link: to, ...a }) => { const more = says.length + own.length > 0, open = app === a.id; return { ...a, icon: a.id, link: link(to), open: more ? open : undefined, more: more && open ? <>{texts(says)}{rows(own)}</> : undefined }; })} />
    </div>
  );
  const add = <Button kind="quiet" press="flows.add.open" onPress={none}>Add an app</Button>;
  return (
    <div className="wl-root">
      <AppShell title={title} about={about} place={place} nav={<NavRail places={places} value="flows" onPick={none} press="nav.place" label="Places" mark="wayPoint" more={moreInBar} />} header={<Header {...header} clockMore={clockInHead} more={moreInHead} />}>
        <div className="wl-page-flows">
          <div className="wl-page-flows__head">
            <ValueGrid lead={<LeadValue wire="flows.count" label="wayPoint does" figure={flow.does} unit={flow.of} />} />
            <div className="wl-page-flows__yours" data-v="flows.yours"><Sentence second={flow.flown}>{flow.yours}</Sentence></div>
            <div className="wl-page-flows__pick">
              <SelectBox label="Fly with" press="flows.kind" value={{ id: way.id, text: way.text }} icon={way.icon} placeholder="Choose" options={head.ways} words={{ close: 'Close', reading: 'Reading', none: 'None fits', most: '', count: String }} onPick={none} />
              {head.nets && <div className="wl-page-flows__net"><Choice boxed label="Network" press="flows.network" options={head.nets} value={head.net} onPick={none} /></div>}
            </div>
          </div>
          <div data-v="flows.step">
            <StepList press={{ open: 'flows.step.open', on: 'flows.switch' }} controlName={(name) => `Let wayPoint do it: ${name}`} onOpen={none} onSwitch={none}
              steps={flow.steps.map(({ says, rows: own, apps: list, link: to, fix, ...s }) => ({
                ...s, open: step === s.id, link: link(to), shut: fix ? <Button kind="link" start press={fix.press} name={fix.name} onPress={none}>{fix.text}</Button> : list && place === 'pc' && <div className="wl-page-flows__adds wl-page-flows__adds--shut">{add}</div>,
                children: (
                  <div className="wl-page-flows__open" data-v="flows.options">
                    {texts(list ? [] : says)}{list && apps(list)}
                    {list && place === 'pc' && <div className="wl-page-flows__adds">{add}<Button kind="link" press="flows.scan" onPress={none}>Look again</Button></div>}
                    {list && texts(says)}{rows(own)}
                  </div>
                ),
              }))} />
          </div>
          {rows(flow.after)}
        </div>
      </AppShell>
      {found && (
        <Dialog title="Add an app" onClose={none} actions={[{ text: 'Cancel', press: 'flows.add.close', onPress: none }]}>
          <Tabs tabs={[{ id: 'installed', text: 'Installed' }, { id: 'running', text: 'Running now' }, { id: 'browse', text: 'Browse' }]} value="installed" label="Where to look" panel="found" press="flows.add.tab" onPick={none} />
          <div className="wl-page-flows__found" id="found" role="tabpanel" aria-labelledby={tabId('found', 'installed')}>
            <div className="wl-page-flows__apps"><AppRows press="flows.app.on" switchName={(name) => name} onSwitch={none} apps={found.map((a) => ({ ...a, icon: a.id, on: false, link: { text: 'Add', name: `Add ${a.name}`, press: 'flows.app.on', onPress: none } }))} /></div>
          </div>
        </Dialog>
      )}
    </div>
  );
}

/** Every control has its own 44 px and none lies on another one; each has a name of its own; the network has its word. */
export function check(view = 'line'): string[] {
  const wrong: string[] = [], page = document.querySelector<HTMLElement>('.wl-page-flows')!, controls = [...page.querySelectorAll<HTMLElement>('button, a, input')];
  const boxes = controls.map((c) => ({ c, name: c.getAttribute('aria-label') ?? (c.getAttribute('aria-labelledby') ?? '').split(' ').map((id) => document.getElementById(id)?.textContent ?? '').join(' ') + (c.getAttribute('aria-labelledby') ? '' : c.textContent), b: c.getBoundingClientRect() })).filter(({ b }) => b.width);
  for (const { name, b, c } of boxes) if (b.height < 43.5 && !c.matches('.wl-choice__option')) wrong.push(`"${name}" is ${Math.round(b.height)} px high`);
  for (const [i, x] of boxes.entries()) for (const y of boxes.slice(i + 1)) if (x.b.left < y.b.right - 1 && y.b.left < x.b.right - 1 && x.b.top < y.b.bottom - 1 && y.b.top < x.b.bottom - 1) wrong.push(`"${x.name}" and "${y.name}" lie on each other`);
  const names = boxes.map((x) => x.name), twice = names.filter((n, i) => !n.trim() || names.indexOf(n) !== i);
  if (twice.length) wrong.push(`controls without a name of their own: ${twice.join(', ')}`);
  // The count begins as far under the head as every page does.
  const under = page.getBoundingClientRect().top + document.querySelector('.wl-app-shell__page')!.scrollTop - document.querySelector('.wl-header')!.getBoundingClientRect().bottom;
  if (under < (innerWidth <= 700 ? 15.5 : 23.5)) wrong.push(`the page begins ${Math.round(under)} px under the head`);
  if (page.scrollWidth > page.clientWidth + 1) wrong.push('the page is wider than its place');
  if (view !== 'free' && !page.querySelector('.wl-choice__label')?.getBoundingClientRect().height) wrong.push('the network has no word');
  if (innerWidth <= 700 && Math.abs(page.querySelector('.wl-select-box')!.getBoundingClientRect().width - page.clientWidth) > 1) wrong.push('"Fly with" does not take the whole width');
  return wrong;
}
