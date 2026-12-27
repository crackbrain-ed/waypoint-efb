// The steps of a flow and what opens under them, drawn from what stage/flows.ts says.
import type { ReactNode } from 'react';
import type { Flow, FlowApp, FlowStep } from '../../stage/flows.ts';
import type { RowPress, SettingRow } from '../../stage/settings.ts';
import { AppRows } from '../../ui/data/AppRows.tsx';
import { StepList } from '../../ui/data/StepList.tsx';
import { Button } from '../../ui/base/Button.tsx';
import { SettingRows } from '../../ui/form/SettingRows.tsx';
import type { Held } from '../settings/useHeld.ts';

export const stepKey = (id: string) => `flow-${id}`;
export const appKey = (id: string) => `app-${id}`;

export interface StepsProps {
  flow: Flow;
  held: Pick<Held, 'busy' | 'said' | 'done' | 'kept'>;
  open: { step: string | null; app: string | null };
  onOpen: (what: 'step' | 'app', id: string, open: boolean) => void;
  onStep: (id: FlowStep['id'], on: boolean) => void;
  onApp: (app: FlowApp, on: boolean) => void;
  onMove: (id: string, up: boolean) => void;
  onPress: (key: string, press: string, args: Record<string, unknown>, value?: string | number | boolean) => void;
  /** Under the list of the apps: add one, look again. */
  adds: ReactNode;
  /** At the step of the apps while it is shut: add one. */
  shut: ReactNode;
}

const texts = (all: readonly string[]) => all.map((text) => <p className="wl-page-flows__text" key={text}>{text}</p>);

type Press = StepsProps['onPress'];
type Saved = StepsProps['held'];
const linkOf = (key: string, l: RowPress, onPress: Press) => ({ text: l.text, name: l.name, press: l.press, onPress: () => onPress(key, l.press, l.args) });
/** What was refused stands with the sentences of its row. */
const notesOf = (key: string, own: readonly string[], { said }: Saved) => (said?.key === key ? [...own, said.text] : own);

export const Rows = ({ rows, held: { busy, said, done, kept }, onPress }: { rows: readonly SettingRow[]; held: Saved; onPress: Press }) => rows.length > 0 && (
  <ul>
    <SettingRows rows={rows} busy={busy} said={said} done={done} kept={kept} words={{ saving: 'Saving', saved: 'Saved' }} onPress={onPress}
      link={(l) => (__TABLET__ ? l.press === undefined && <Button kind="link" icon="external" press="acct.find" onPress={() => onPress('', 'acct.find', { page: (l as unknown as { page: unknown }).page })}>{l.words}</Button>
        : <a className="wl-button wl-button--link" data-press={l.press ?? 'acct.find'} href={l.url} target="_blank" rel="noreferrer">{l.words}</a>)} />
  </ul>
);

export interface AppsProps extends Pick<StepsProps, 'held' | 'onApp' | 'onPress'> {
  apps: readonly FlowApp[];
  /** The app whose rows are open. */
  open: string | null;
  onOpen: (id: string, open: boolean) => void;
  /** Without it the apps have no order here. */
  onMove?: StepsProps['onMove'];
}
/** The apps, each with its switch and its rows. */
export const Apps = ({ apps, held, open, onOpen, onApp, onMove, onPress }: AppsProps) => (
  <AppRows press="flows.app.on" switchName={(app) => `Start ${app}`} onSwitch={(id, on) => onApp(apps.find((a) => a.id === id)!, on)}
    opens={{ press: 'flows.app.open', onOpen }}
    order={onMove && { busy: held.busy.size > 0, onMove: (id, by) => onMove(id, by < 0), press: { earlier: 'flows.move', later: 'flows.move' }, earlier: (app) => `${app} earlier`, later: (app) => `${app} later` }}
    apps={apps.map((a) => {
      const key = appKey(a.id), more = a.says.length + a.rows.length > 0, opened = open === a.id;
      return {
        id: a.id, icon: a.id, name: a.name, on: a.on, part: a.part, state: a.state, notes: notesOf(key, a.notes, held), way: a.way, busy: held.busy.has(key), press: a.press, switchName: a.switchName, word: a.word, link: a.link && linkOf(key, a.link, onPress),
        open: more ? opened : undefined, more: more && opened ? <>{texts(a.says)}<Rows rows={a.rows} held={held} onPress={onPress} /></> : undefined,
      };
    })} />
);

export function Steps({ flow, held, open, onOpen, onStep, onApp, onMove, onPress, adds, shut }: StepsProps) {
  const rows = (all: readonly SettingRow[]) => <Rows rows={all} held={held} onPress={onPress} />;
  return (
    <>
      <div data-v="flows.step">
        <StepList press={{ open: 'flows.step.open', on: 'flows.switch' }} controlName={(step) => `Let wayPoint do it: ${step}`} onOpen={(id, to) => onOpen('step', id, to)} onSwitch={(id, on) => onStep(id as FlowStep['id'], on)}
          steps={flow.steps.map((s) => {
            const key = stepKey(s.id);
            return {
              ...s, open: open.step === s.id, busy: held.busy.has(key), notes: notesOf(key, s.notes, held), link: s.link && linkOf(key, s.link, onPress), shut: s.fix ? <Button kind="link" start press={s.fix.press} name={s.fix.name} onPress={linkOf(key, s.fix, onPress).onPress}>{s.fix.text}</Button> : s.apps && shut,
              children: <div className="wl-page-flows__open" data-v="flows.options">{texts(s.id === 'start' ? [] : s.says)}{s.apps && <div data-v="flows.apps"><Apps apps={s.apps} held={held} open={open.app} onOpen={(id, to) => onOpen('app', id, to)} onApp={onApp} onMove={onMove} onPress={onPress} /></div>}{s.apps && adds}{s.id === 'start' && texts(s.says)}{rows(s.rows)}</div>,
            };
          })} />
      </div>
      {rows(flow.after)}
    </>
  );
}
