// The Settings page: its groups one under the other, from the files in groups/. What the setup and the plugins say is read here once for
// all of them, and every press of a row goes out from here.
import { useContext, useEffect, useRef, useState } from 'react';
import { ArrivalContext } from '../../components/NavRail.tsx';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Row } from '../../ui/form/Row.tsx';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { say } from '../../wire/names.ts';
import { BackContext, Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { groups, isWhole } from './group.ts';
import { useHeld } from './useHeld.ts';

export default function SettingsPage(props: PageProps) {
  const { told, lost, nav, today } = props;
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  const page: PageProps = __TABLET__ ? { ...props, place: 'device' } : props, held = useHeld(page);
  const { problem, view, catalogue, answer, read } = held, { arrived } = useContext(ArrivalContext);
  // Today's page stands until Back, or until a press goes to a place: Settings in the rail and a link to a plugin open the new rows.
  const [oldAt, setOldAt] = useState<number | null>(null), old = oldAt === arrived, was = useRef(old), back = useRef(false);
  useEffect(() => {
    if (was.current === old) return;
    was.current = old;
    if (old || back.current) document.querySelector<HTMLElement>(`[data-press="${old ? 'set.back' : 'set.today'}"]`)?.focus();
    back.current = false;
    if (old) return;
    // It may have been changed there.
    read('setup');
    read('plugins');
  });
  if (old) return <BackContext.Provider value={<Button kind="quiet" press="set.back" onPress={() => { back.current = true; setOldAt(null); }}>Back to the new Settings</Button>}>{today}</BackContext.Provider>;
  const again = (what: 'setup' | 'plugins', press: 'set.read' | 'plg.read') => <Button kind="quiet" press={press} onPress={() => held.read(what)}>Read again</Button>;
  return (
    <div className="wl-root">
      <AppShell title="Settings" place={page.place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-settings">
          {problem.setup && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={problem.setup}>Your settings could not be read.</Sentence>{again('setup', 'set.read')}</div>}
          {problem.plugins && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={catalogue ? `${problem.plugins} Until they are read again their rows can't tell what is on.` : problem.plugins}>The plugins could not be read.</Sentence>{again('plugins', 'plg.read')}</div>}
          {(!view || !catalogue) && !problem.setup && !problem.plugins && <Sentence tone={lost ? 'plain' : 'working'} work={!lost}>{lost ? "wayPoint isn't answering. Your settings are read when it is back." : 'Reading your settings'}</Sentence>}
          {/* The one group that is still to come. Its place is here, and today's page has its settings until then. */}
          {!isWhole(groups) && (
            <RowGroup title="Look">
              <Row label="Wallpaper, tips and movement" note="Also the colours over the wallpaper, and the Charts button."><Button kind="link" press="set.today" onPress={() => setOldAt(arrived)}>The other settings, as today</Button></Row>
            </RowGroup>
          )}
          {groups.map(({ id, draw: Group }) => <Group key={id} page={page} held={held} />)}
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
