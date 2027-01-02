// The Settings page: the list of its sections, from the files in groups/, and the one that is chosen. What the setup and the plugins say is
// read here once for all of them, and every press of a row goes out from here.
import { useContext, useEffect, useRef, useState } from 'react';
import { CHECK_AGAIN } from '../../phrases.ts';
import { ArrivalContext } from '../../places.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { Sections } from '../../ui/shell/Sections.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { groups, LIST, sectionFor, type GroupId } from './group.ts';
import { HistoryQuestion } from './HistoryQuestion.tsx';
import { useHeld } from './useHeld.ts';

export default function SettingsPage(props: PageProps) {
  const { told, lost, nav } = props;
  // The tablet is another screen of this PC. What a phone leaves to the PC, it leaves too.
  const page: PageProps = __TABLET__ ? { ...props, place: 'device' } : props, held = useHeld(page);
  const { problem, view, catalogue, answer, led } = held, plugins = catalogue?.plugins;
  // A section that somebody is led to is there at once, before the plugins are read: they may say that it is the other one.
  const { opening, arrived, onOpened, section } = useContext(ArrivalContext), to = opening?.section || opening?.plugin ? sectionFor(opening, plugins) : null;
  const [at, setAt] = useState<GroupId>(() => to ?? section.current as GroupId | null ?? LIST[0][0]), [open, setOpen] = useState(to !== null), here = useRef(arrived);
  const show = (next: GroupId) => { section.current = next; setAt(next); setOpen(true); };
  useEffect(() => {
    if (to) show(to);
    if (opening?.section) onOpened();
  }, [to]);
  useEffect(() => { if (led) show(led.group); }, [led]);
  // Settings pressed in the bar, with nothing to open: where the list has no room beside the section, the list.
  useEffect(() => {
    if (here.current !== arrived && !opening) setOpen(false);
    here.current = arrived;
  }, [arrived]);
  const again = (what: 'setup' | 'plugins', press: 'set.read' | 'plg.read') => <Button kind="quiet" press={press} onPress={() => held.read(what)}>{CHECK_AGAIN}</Button>;
  return (
    <div className="wl-root">
      <AppShell title="Settings" place={page.place} nav={nav} header={<Head told={told} lost={lost} />} fixed>
        <div className="wl-page-settings">
          <Sections label="Sections" value={at} open={open} press="set.section" onPick={(id) => show(id as GroupId)} back={{ name: 'Back to the list', press: 'set.sections', onPress: () => setOpen(false) }}
            groups={groups.map((some) => some.map(({ draw: Group, ...one }) => ({ ...one, rows: <Group page={page} held={held} /> })))}
            over={<>
              {problem.setup && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={problem.setup}>Your settings were not read.</Sentence>{again('setup', 'set.read')}</div>}
              {problem.plugins && <div className="wl-page-settings__problem"><Sentence tone="failed" icon="failed" second={catalogue ? `${problem.plugins} Until they are read again, it is not known which plugins are on.` : problem.plugins}>The plugins were not read.</Sentence>{again('plugins', 'plg.read')}</div>}
              {(!view || !catalogue) && !problem.setup && !problem.plugins && <div className="wl-page-settings__reading"><Sentence tone={lost ? 'plain' : 'working'} work={!lost}>{lost ? "Your settings are read when wayPoint is back." : 'Reading your settings'}</Sentence></div>}
            </>} />
        </div>
      </AppShell>
      {answer && <HistoryQuestion press="hist.question.change" answer={answer} />}
    </div>
  );
}
