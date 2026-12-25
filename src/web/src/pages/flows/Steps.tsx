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
}

const texts = (all: readonly string[]) => all.map((text) => <p className="wl-page-flows__text" key={text}>{text}</p>);

export function Steps({ flow, held, open, onOpen, onStep, onApp, onMove, onPress, adds }: StepsProps) {
  const { busy, said } = held, link = (key: string, l: RowPress) => ({ text: l.text, name: l.name, press: l.press, onPress: () => onPress(key, l.press, l.args) });
  /** What was refused stands with the sentences of its row. */
  const notes = (key: string, own: readonly string[]) => (said?.key === key ? [...own, said.text] : own);
  const rows = (all: readonly SettingRow[]) => all.length > 0 && (
    <ul>
      <SettingRows rows={all} busy={busy} said={said} done={held.done} kept={held.kept} words={{ saving: 'Saving', saved: 'Saved' }} onPress={onPress}
        link={(l) => (__TABLET__ ? <Button kind="link" icon="external" press="acct.find" onPress={() => onPress('', 'acct.find', { page: (l as unknown as { page: unknown }).page })}>{l.words}</Button>
          : <a className="wl-button wl-button--link" data-press="acct.find" href={l.url} target="_blank" rel="noreferrer">{l.words}</a>)} />
    </ul>
  );
  const apps = (all: readonly FlowApp[]) => (
    <div data-v="flows.apps">
      <AppRows press="flows.app.on" switchName={(app) => `Start ${app}`} onSwitch={(id, on) => onApp(all.find((a) => a.id === id)!, on)}
        opens={{ press: 'flows.app.open', onOpen: (id, to) => onOpen('app', id, to) }}
        order={{ busy: busy.size > 0, onMove: (id, by) => onMove(id, by < 0), press: { earlier: 'flows.move', later: 'flows.move' }, earlier: (app) => `${app} earlier`, later: (app) => `${app} later` }}
        apps={all.map((a) => {
          const key = appKey(a.id), more = a.says.length + a.rows.length > 0, opened = open.app === a.id;
          return {
            id: a.id, icon: a.id, name: a.name, on: a.on, part: a.part, state: a.state, notes: notes(key, a.notes), way: a.way, busy: busy.has(key), press: a.press, word: a.word, link: a.link && link(key, a.link),
            open: more ? opened : undefined, more: more && opened ? <>{texts(a.says)}{rows(a.rows)}</> : undefined,
          };
        })} />
    </div>
  );
  return (
    <>
      <div data-v="flows.step">
        <StepList press={{ open: 'flows.step.open', on: 'flows.switch' }} controlName={(step) => `Let wayPoint do it: ${step}`} onOpen={(id, to) => onOpen('step', id, to)} onSwitch={(id, on) => onStep(id as FlowStep['id'], on)}
          steps={flow.steps.map((s) => {
            const key = stepKey(s.id);
            return {
              ...s, open: open.step === s.id, busy: busy.has(key), notes: notes(key, s.notes), link: s.link && link(key, s.link),
              children: <div className="wl-page-flows__open" data-v="flows.options">{texts(s.id === 'start' ? [] : s.says)}{s.apps && apps(s.apps)}{s.apps && adds}{s.id === 'start' && texts(s.says)}{rows(s.rows)}</div>,
            };
          })} />
      </div>
      {rows(flow.after)}
    </>
  );
}
