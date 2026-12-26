import type { CSSProperties } from 'react';
import { Button } from '../../base/Button.tsx';
import { AppRows, type ListedApp } from '../../data/AppRows.tsx';
import { PinField } from '../../form/PinField.tsx';
import { Row } from '../../form/Row.tsx';
import { RowName } from '../../form/rowName.ts';
import { SettingRows, type Setting } from '../../form/SettingRows.tsx';
import { Switch } from '../../form/Switch.tsx';
import { TextField } from '../../form/TextField.tsx';
import { atEdge } from '../../lib/letters.ts';
import { evenly } from '../../line/geometry.ts';
import { LineNode } from '../../line/LineNode.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header, type HeaderProps } from '../../shell/Header.tsx';
import { NavRail, type Place } from '../../shell/NavRail.tsx';
import { clockInHead } from '../more.tsx';
import first from '../../../../../../design-system/line/scenes/first.json';

/**
 * The first start, from data that was worked out once: `apps` as it opens, `app` with one of them open, `none` with none found, then each
 * question, and `device` on a phone. pages/first/firstScene.test.ts holds the data to the page.
 */
type App = Omit<ListedApp, 'link' | 'more' | 'open'> & { says: string[]; rows: Setting[] };
interface Drawn {
  places: Place[]; place: 'pc' | 'device'; header: HeaderProps; line: string;
  stops: { id: string; icon: string; name: string; state: 'done' | 'at' | 'ahead' | 'skipped'; note?: string; back?: string }[];
  asked: { title: string; says?: string; hint?: string; under: string[] };
  rows: Setting[]; press: string; skip?: string;
  apps?: App[]; app?: string; ways?: { id: string; name: string; who: string; needs: string; on: boolean }[]; notes?: string[];
  field?: { press: string; value: string; number?: boolean; note?: string }; book?: { label: string; note: string; on: boolean }; pins?: boolean;
}
const all = first as unknown as Record<string, Drawn>, none = () => {}, AT = 22;
export const views = ['apps', 'app', 'none', 'name', 'ways', 'airline', 'planner', 'network', 'pin', 'device'];
const keys = { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' };
const texts = (list: string[]) => list.map((text) => <p className="wl-page-first__text" key={text}>{text}</p>);
const settings = (list: Setting[], kind = '') => list.length > 0 && <ul className={kind || undefined}><SettingRows rows={list} words={{ saving: 'Saving', saved: 'Saved' }} onPress={none} link={(l) => <a className="wl-button wl-button--link" href={`https://${l.url}`}>{l.words}</a>} /></ul>;

export default function Scene({ view = 'apps' }: { view?: string }) {
  const { places, place, header, line, stops, asked, rows, press, skip, apps, app, ways, notes, field, book, pins } = all[view];
  const spot = (i: number) => evenly(i, stops.length), x = (i: number) => `${spot(i).share * 100}%`, at = stops.findIndex((s) => s.state === 'at'), half = Math.ceil((apps?.length ?? 0) / 2);
  const side = (list: App[]) => (
    <AppRows press="flows.app.on" switchName={(name) => `Start ${name}`} onSwitch={none} opens={{ press: 'flows.app.open', onOpen: none }}
      apps={list.map(({ says, rows: own, ...a }) => { const more = says.length + own.length > 0, open = app === a.id; return { ...a, icon: a.id, open: more ? open : undefined, more: more && open ? <>{says.map((text) => <p className="wl-page-flows__text" key={text}>{text}</p>)}{settings(own)}</> : undefined }; })} />
  );
  return (
    <div className="wl-root">
      <AppShell title="First start" place={place} nav={<NavRail places={places} value="fly" press="nav.place" label="Places" mark="wayPoint" />} header={<Header {...header} clockMore={clockInHead} />}>
        <div className="wl-page-first">
          <div className="wl-page-first__stops" data-v="first.steps">
            <svg className="wl-line" role="img" aria-label={line} style={{ '--wl-line-in': '0%', '--wl-line-out': '0%' } as CSSProperties}>
              {at > 0 && <line className="wl-line__path wl-line__path--flown" x1="2%" x2={x(at)} y1={AT} y2={AT} />}
              {at < stops.length - 1 && <line className="wl-line__path wl-line__path--unknown" x1={x(at)} x2="98%" y1={AT} y2={AT} />}
              {stops.map((s, i) => <svg className="wl-page-first__stop" key={s.id} x={x(i)}><LineNode stop={{ id: s.id, at: i, icon: s.icon, label: s.name, state: s.state }} last={s.note ?? ''} x={spot(i).by} y={AT} look="full" wordsX={i % (stops.length - 1) ? spot(i).by : 0} words={i === 0 ? 'start' : i === stops.length - 1 ? 'end' : undefined} wordY={AT + 34} timeY={AT + 52} /></svg>)}
            </svg>
            {stops.map((s, i) => s.back && <button key={s.id} type="button" className="wl-line__press" data-press="first.stop" aria-label={s.back} style={{ left: `calc(${x(i)} + ${spot(i).by}px)`, top: AT }} />)}
          </div>
          <div className="wl-page-first__question">
            <div>
              <h2 className="wl-page-first__title" id="title" tabIndex={-1} style={{ ...atEdge(asked.title), marginRight: atEdge(asked.title).left }}>{asked.title}</h2>
              {asked.says && <p className="wl-page-first__says" id="says">{asked.says}</p>}
            </div>
            {apps && (
              <div data-v="first.found">
                {apps.length > 0 && <div className="wl-page-first__apps">{side(apps.slice(0, half))}{side(apps.slice(half))}</div>}
                {place === 'pc' && <div className="wl-page-flows__adds"><Button kind="quiet" press="flows.add.open" onPress={none}>Add an app</Button><Button kind="link" press="flows.scan" onPress={none}>Look again</Button></div>}
              </div>
            )}
            {ways && <ul>{ways.map((w) => <Row key={w.id} label={w.name} note={w.who} consequence={w.needs}><Switch on={w.on} press="first.way" onPress={none} /></Row>)}</ul>}
            {field && <RowName value={{ label: 'title', notes: 'says' }}><TextField large kind={field.number ? 'number' : 'text'} value={field.value} hint={asked.hint} most={view === 'name' ? 20 : undefined} press={field.press} note={field.note} /></RowName>}
            {book && <ul><Row label={book.label} note={book.note}><Switch on={book.on} press="first.save.book" onPress={none} /></Row></ul>}
            {pins && <div className="wl-page-first__pins">{['New PIN', 'Repeat the PIN'].map((label, i) => <PinField key={label} label={label} help={i ? undefined : '4 to 8 digits'} digits={8} press="set.pin.set" keep start keys={keys} onDone={none} />)}</div>}
            <div className="wl-page-first__go">
              <div className="wl-page-first__next"><Button press={press} wide onPress={none}>{view === 'pin' ? 'Done' : 'Next'}</Button></div>
              {skip && <Button kind="link" start press={skip} onPress={none}>Skip</Button>}
              <div className="wl-page-first__later"><Button kind="link" press="first.done" onPress={none}>Finish later</Button></div>
            </div>
            {settings(rows)}
            {(notes ?? asked.under).length > 0 && <div>{texts(notes ?? asked.under)}</div>}
          </div>
        </div>
      </AppShell>
    </div>
  );
}

/** Every control has its own 44 px and none lies on another one; the line stands in the middle; the page is not wider than its place. */
export function check(): string[] {
  const wrong: string[] = [], page = document.querySelector<HTMLElement>('.wl-page-first')!;
  const boxes = [...page.querySelectorAll<HTMLElement>('button, a, input')].map((c) => ({ name: c.getAttribute('aria-label') ?? c.textContent ?? '', b: c.getBoundingClientRect() })).filter(({ b }) => b.width);
  for (const { name, b } of boxes) if (b.height < 43.5) wrong.push(`"${name}" is ${Math.round(b.height)} px high`);
  for (const [i, x] of boxes.entries()) for (const y of boxes.slice(i + 1)) if (x.b.left < y.b.right - 1 && y.b.left < x.b.right - 1 && x.b.top < y.b.bottom - 1 && y.b.top < x.b.bottom - 1) wrong.push(`"${x.name}" and "${y.name}" lie on each other`);
  if (page.scrollWidth > page.clientWidth + 1) wrong.push('the page is wider than its place');
  const words = [...page.querySelectorAll('.wl-line-node__word')].map((w) => w.getBoundingClientRect());
  for (const [i, w] of words.entries()) if (words[i + 1] && w.right > words[i + 1].left - 2) wrong.push(`the names of the stops ${i + 1} and ${i + 2} touch`);
  return wrong;
}
