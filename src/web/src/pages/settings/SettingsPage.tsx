// The Settings page: its groups one under the other, from the files in groups/. What the setup and the plugins say is read here once for
// all of them, and every press of a row goes out from here.
import { placeLine } from '../../stage/placeLine.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { groups } from './group.ts';
import { HistoryQuestion } from './HistoryQuestion.tsx';
import { useHeld } from './useHeld.ts';

export default function SettingsPage(props: PageProps) {
  const { told, lost, nav } = props;
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  const page: PageProps = __TABLET__ ? { ...props, place: 'device' } : props, held = useHeld(page);
  const { problem, view, catalogue, answer } = held;
  const again = (what: 'setup' | 'plugins', press: 'set.read' | 'plg.read') => <Button kind="quiet" press={press} onPress={() => held.read(what)}>Read again</Button>;
  return (
    <div className="wl-root">
      <AppShell title="Settings" about={placeLine(told, 'settings')} place={page.place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-settings">
          {problem.setup && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={problem.setup}>Your settings could not be read.</Sentence>{again('setup', 'set.read')}</div>}
          {problem.plugins && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={catalogue ? `${problem.plugins} Until they are read again their rows can't tell what is on.` : problem.plugins}>The plugins could not be read.</Sentence>{again('plugins', 'plg.read')}</div>}
          {(!view || !catalogue) && !problem.setup && !problem.plugins && <Sentence tone={lost ? 'plain' : 'working'} work={!lost}>{lost ? "Your settings are read when wayPoint is back." : 'Reading your settings'}</Sentence>}
          {groups.map(({ id, draw: Group }) => <Group key={id} page={page} held={held} />)}
        </div>
      </AppShell>
      {answer && <HistoryQuestion press="hist.question.change" answer={answer} />}
    </div>
  );
}
