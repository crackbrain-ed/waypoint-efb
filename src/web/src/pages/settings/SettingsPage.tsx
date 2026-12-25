// The Settings page: its groups one under the other, from the files in groups/. What the setup and the plugins say is read here once for
// all of them, and every press of a row goes out from here.
import { useContext, useEffect, useRef, useState } from 'react';
import { ArrivalContext } from '../../components/NavRail.tsx';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { say } from '../../wire/names.ts';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { groups, whole } from './group.ts';
import { useHeld } from './useHeld.ts';

export default function SettingsPage(props: PageProps) {
  const { told, lost, nav, today } = props;
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  const page: PageProps = __TABLET__ ? { ...props, place: 'device' } : props, held = useHeld(page);
  const [old, setOld] = useState(false), { problem, view, catalogue, answer } = held;
  const arrival = useContext(ArrivalContext), came = useRef(arrival.opening);
  // A link to a plugin opens the new rows, also from today's page.
  useEffect(() => { if (arrival.opening && arrival.opening !== came.current) setOld(false); came.current = arrival.opening; }, [arrival.opening]);
  if (old) return today;
  const again = (what: 'setup' | 'plugins', press: 'set.read' | 'plg.read') => <Button kind="quiet" press={press} onPress={() => held.read(what)}>Read again</Button>;
  return (
    <div className="wl-root">
      <AppShell title="Settings" place={page.place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-settings">
          {problem.setup && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={problem.setup}>Your settings could not be read.</Sentence>{again('setup', 'set.read')}</div>}
          {problem.plugins && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={catalogue ? `${problem.plugins} Until they are read again their rows can't tell what is on.` : problem.plugins}>The plugins could not be read.</Sentence>{again('plugins', 'plg.read')}</div>}
          {(!view || !catalogue) && !problem.setup && !problem.plugins && <Sentence tone={lost ? 'plain' : 'working'} work={!lost}>{lost ? "wayPoint isn't answering. Your settings are read when it is back." : 'Reading your settings'}</Sentence>}
          {groups.map(({ id, draw: Group }) => <Group key={id} page={page} held={held} />)}
          {!whole && <p className="wl-page-settings__today"><Button kind="link" press="set.today" onPress={() => setOld(true)}>The other settings, as today</Button></p>}
        </div>
      </AppShell>
      {answer && (
        <Dialog title={say('You have imported {network} history')} onClose={() => answer(null)} actions={[
          { text: "Don't change the ID", press: 'hist.question.leave', onPress: () => answer(null) },
          { text: 'Remove the imported history', press: 'hist.question.change', danger: true, onPress: () => answer('remove') },
          { text: 'Keep it', press: 'hist.question.change', main: true, onPress: () => answer('keep') },
        ]}>{say('It was read for the {network} ID you had. Keep it in your figures, or remove it. Your recorded flights stay either way.')}</Dialog>
      )}
    </div>
  );
}
