// wayPoint: its version, the report, the resets, and the pages about it.
import { useContext, useState } from 'react';
import { UNCHANGED } from '../../phrases.ts';
import { resetKey, resetSays, resetTitle, updateWaits, VERSION_ROW, waypointRows, type ResetKind } from '../../stage/setWaypoint.ts';
import { ReportContext } from '../../useReport.ts';
import { limitOf, useWait, type Wait } from '../../wait.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import { ResetAsk } from '../../ui/overlay/ResetAsk.tsx';
import type { ArgsOf } from '../../wire/presses/index.ts';
import type { GroupProps } from './group.ts';
import { about } from './legal.ts';
import { SetRows, whereOf } from './SetRows.tsx';
import { useAnswer, withFix } from './useAnswer.ts';

export function Waypoint(group: GroupProps) {
  const { held, page: { actions: { press: send }, lost, told } } = group, where = whereOf(group), { open: report } = useContext(ReportContext);
  const { view, why, read } = useAnswer(where === 'pc' && !lost ? (turn) => send('set.reset.read', { turn }) : null, held.run, undefined, updateWaits(told) ?? '');
  const [early, setEarly] = useState<Wait | null>(null), waits = useWait(early);
  const [asks, setAsks] = useState<ResetKind | null>(null), [copy, setCopy] = useState(false), [word, setWord] = useState(''), [says, setSays] = useState<string | null>(null), [at, setAt] = useState<'asked' | 'sent' | 'restarting'>('asked');

  const update = async (what: ArgsOf<'update.press'>[0]['press']) => {
    const going = send('update.press', { press: what });
    await held.run(VERSION_ROW, going.then((out) => (out.end === 'refused' && out.code === 'too-early' ? { end: 'locked' } : withFix(out))));
    const out = await going;
    if (out.end === 'refused' && out.code === 'too-early') setEarly(limitOf({ limit: out.says, limitSeconds: out.waitSeconds }));
  };
  const press = (key: string, id: string, args: Record<string, unknown>, value?: unknown) => {
    switch (id) {
      case 'set.appVersions': return void held.save(key, ({ view: { version } }) => send(id, { version, on: value === true }));
      case 'update.press': return void update(args.press as ArgsOf<'update.press'>[0]['press']);
      case 'report.open': return report(args.kind as Parameters<typeof report>[0]);
      case 'set.reset.read': return read();
      case 'set.reset.open':
        // What it takes may have changed since the page was opened.
        read();
        setCopy(false);
        setWord('');
        setSays(null);
        setAt('asked');
        return setAsks(args.kind as ResetKind);
    }
  };
  const reset = async (kind: ResetKind) => {
    setAt('sent');
    setSays(null);
    const going = send('set.reset', { kind, word, copy });
    await held.run(resetKey(kind), going.then((out) => (out.end === 'refused' ? { end: 'locked' } : out)));
    const out = withFix(await going);
    if (out.end === 'refused') setSays(out.says);
    if (out.end === 'lost') setSays(UNCHANGED);
    setAt(out.end === 'done' ? 'restarting' : 'asked');
  };
  const erase = asks === 'everything', outline = asks && view?.[asks];
  return (
    <div data-v="set.rows" data-act={at === 'sent' ? 'act.backup' : undefined}>
      <RowGroup title="wayPoint"><SetRows group={group} rows={waypointRows({ s: told, view: held.view, where, reset: view, why, early: waits }, about)} onPress={press} /></RowGroup>
      {asks && view && outline && (
        <ResetAsk title={`${resetTitle(asks)}?`} says={resetSays(asks)} lists={[{ title: 'Goes', lines: outline.goes }, { title: 'Stays', lines: outline.stays }, { title: 'Never touched', lines: outline.untouched }]}
          copy={{ on: copy, label: 'Save a copy first', note: "A zip of wayPoint's data folder, in a place you choose. Window sign-ins and the logbook's backups are left out.", press: 'set.reset.copy', onPress: setCopy }}
          word={erase ? { label: `Type ${view.eraseWord} to confirm`, press: 'set.reset', onType: setWord } : undefined}
          fault={says ?? (view.allowed ? undefined : view.reason ?? undefined)} note={at === 'restarting' ? 'wayPoint restarts and opens its first start.' : undefined} busy={at === 'sent'} over={at === 'restarting'}
          keep={{ text: 'Keep everything', press: 'set.reset.keep', onPress: () => setAsks(null) }}
          go={{ text: resetTitle(asks), press: 'set.reset', disabled: !view.allowed || (erase && word.trim().toLowerCase() !== view.eraseWord), onPress: () => void reset(asks) }} />
      )}
    </div>
  );
}
