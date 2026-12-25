// The lines about wayPoint itself, over the head of every new page. One shows at a time; the others are one press behind it, with their own
// presses. They only send what the pilot presses: when something is closed, put in or asked is the core's rule.
import { useContext, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import type { PageId } from '../../page.ts';
import { lineText, linesOf, type AroundLine, type LinePress } from '../../stage/around.ts';
import { useTools } from '../../tools.ts';
import { ReportContext } from '../../useReport.ts';
import { ToastContext } from '../../useToast.ts';
import { MoreList } from '../../ui/base/MoreList.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import { Banner, type BannerAction } from '../../ui/shell/Banner.tsx';
import type { Actions, Refusal } from '../../wire/actions.ts';
import type { Place } from '../../wire/place.ts';
import type { SentId } from '../../wire/presses/index.ts';
import type { Told } from '../registry.ts';

/** The countdowns' own presses: one that came too late is refused after its line is gone. */
const COUNTDOWNS: readonly SentId[] = ['close.keep', 'deb.leave', 'dis.stop'];
/** The line as it reads after a press the core did not take: its words stand in the place of the second sentence. */
const refusedAt = (line: AroundLine, r: Refusal): AroundLine => ({ ...line, tone: 'caution', icon: 'needs-you', body: [r.says, r.fix].filter(Boolean).join(' ') });

const drawn = ({ tone, icon, count, wire, act, work, ...line }: AroundLine) => ({ tone, icon, count, wire, act, ...(work && { work: true }), text: lineText(line) });

/** That the settings can't be read, over a page of today: that page does not say it. */
export function SettingsLine({ told, lost, place, page }: Omit<LinesProps, 'actions'>) {
  const line = linesOf(told, { lost, place, page, today: true }).find((l) => l.id === 'settings');
  return line ? <Banner {...drawn(line)} actions={[]} /> : null;
}

/** A newer wayPoint alone, over a page of today whose own head does not show: the other lines are that page's. */
export function Newer({ told, lost, place, page }: Omit<LinesProps, 'actions'>) {
  const line = __TABLET__ ? undefined : linesOf(told, { lost, place, page }).find((l) => l.id === 'update');
  return line ? <Banner {...drawn(line)} actions={[]} /> : null;
}

export interface LinesProps { told: Told; lost: boolean; place: Place; page: PageId; actions: Actions }

export function Lines({ told, lost, place, page, actions }: LinesProps) {
  // The names in them come with the catalogue.
  useTools();
  const running = useSyncExternalStore(actions.subscribe, actions.running), show = useContext(ToastContext), report = useContext(ReportContext);
  useSyncExternalStore(actions.subscribe, () => COUNTDOWNS.map((id) => actions.refusal(id)?.says ?? '').join('\n'));
  const [answered, setAnswered] = useState(false), [open, setOpen] = useState<'lines' | 'apps' | null>(null), opener = useRef<HTMLElement>(null), close = () => setOpen(null);
  // The tablet updates nothing, as today.
  const asks = linesOf(told, { lost, place, page }).filter((l) => !(__TABLET__ && l.id === 'update')), crashed = asks.some((l) => l.id === 'crash');
  // A page stays open over wayPoint's next start, and that one may follow a crash again.
  useEffect(() => { if (!crashed) setAnswered(false); }, [crashed]);

  const shown = asks.filter((l) => l.id !== 'crash' || !answered).map((line) => {
    const said = [...line.actions.map((a) => a.press as SentId), ...(line.id === 'closing' ? COUNTDOWNS.slice(0, 1) : [])].map((id) => actions.refusal(id)).find((r) => r !== null);
    return said ? refusedAt(line, said) : line;
  });
  const there = new Set(shown.flatMap((l) => (l.id === 'closing' ? ['close.keep'] : l.actions.map((a) => a.press))));
  // At a flight the other two stand at their steps, and are refused there.
  const late = lost ? [] : (page === 'flight' ? COUNTDOWNS.slice(0, 1) : COUNTDOWNS).filter((id) => !there.has(id)).flatMap((id) => { const r = actions.refusal(id); return r ? [r] : []; });
  const lines: AroundLine[] = [...late.map((r): AroundLine => ({ id: 'count', tone: 'caution', icon: 'needs-you', title: r.says, body: r.fix ?? undefined, actions: [] })), ...shown];
  const [first, ...rest] = lines, gone = open === 'apps' ? !first?.apps : open === 'lines' && rest.length === 0;
  useEffect(() => { if (gone) close(); }, [gone]);
  if (!first) return null;

  // The model names a press of the maps with what it is sent with.
  const send = actions.press as (id: SentId, args?: unknown) => Promise<{ end: string }>;
  const go = async ({ press, args, href, done }: LinePress) => {
    if (href) return;
    if (press === 'report.crash' || press === 'report.crashSeen') {
      setAnswered(true);
      if (press === 'report.crash') report.open('problem', true);
      // Not heard: it is asked again.
      if ((await send('report.crashSeen')).end !== 'done') setAnswered(false);
      return;
    }
    if ((await send(press as SentId, args)).end === 'done' && done) show({ ...done, icon: 'logbook' });
  };
  const pressed = (line: AroundLine): BannerAction[] => line.actions.map((a) => ({ text: a.label, press: a.press, href: a.href, busy: running.some((r) => r.id === a.press), onPress: () => void go(a) }));
  const opens = (what: 'lines' | 'apps', text: string, press: string): BannerAction => ({ text, press, opens: open === what, onPress: (from) => { opener.current = from; setOpen(what); } });
  const apps = (line: AroundLine) => line.apps && <div data-act="act.closing"><MoreList names rows={line.apps.map((a) => ({ wire: 'close.count', ...a }))} /></div>;
  return (
    <>
      <Banner {...drawn(first)} actions={[...pressed(first), ...(first.apps ? [opens('apps', 'Which apps', 'line.apps')] : []), ...(rest.length ? [opens('lines', `${rest.length} more`, 'line.more')] : [])]} />
      <Popover anchor={opener} open={open === 'apps' && !gone} onClose={close} title="Your apps" heading close="Close">{apps(first)}</Popover>
      <Popover anchor={opener} open={open === 'lines' && !gone} onClose={close} title="Also about wayPoint" heading close="Close">
        {rest.map((line) => <div className="wl-page-around__also" key={line.id + line.title}><Banner inPanel {...drawn(line)} actions={pressed(line)} />{apps(line)}</div>)}
      </Popover>
    </>
  );
}
