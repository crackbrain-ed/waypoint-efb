import { Header, type Out } from '../../shell/Header.tsx';
import { NetState } from '../../shell/NetState.tsx';
import { clockInHead, moreInHead } from '../more.tsx';

const press = { press: 'example', onPress: () => {} };
const route = (from = 'XEXA', to = 'XEXB') => <><b>{from}</b> to <b>{to}</b></>;
const net = {
  notYet: <NetState state="notYet" text="Not online yet" short="Not online" {...press} />,
  online: <NetState state="online" text="On XNETWK" {...press} />,
  lost: <NetState state="lost" text="XNETWK lost" {...press} />,
};
const outs: Out[] = [{ text: 'Charts', press: 'charts', outside: 'opens another window', href: 'https://example.test/' }, { text: 'Radar', press: 'radar', outside: 'opens another window', onPress: () => {} }];
const LONG = 'Example Air Express and Regional Services of the Northern Islands and the Southern Coast, XTWN';

export const views = ['states', 'long'];
export const sizes: [number, number][] = [[1920, 1080]];

export default function Scene({ view }: { view?: string }) {
  if (view === 'long') {
    return (
      <div>
        <Header clockMore={clockInHead} more={moreInHead} callsign="WWW88WW" route={route('WMKK', 'WSSS')} net={net.notYet} meta={LONG} clock="09:50Z" />
        <Header clockMore={clockInHead} more={moreInHead} callsign="WWW88WW" route={route('WMKK', 'WSSS')} net={net.lost} meta={LONG} outs={outs} clock="09:50Z" />
        <Header clockMore={clockInHead} more={moreInHead} callsign="WWWWWWWWWWWW" route={route('WMMM', 'WMMW')} net={net.lost} meta={LONG} outs={outs} clock="09:50Z" />
      </div>
    );
  }
  return (
    <div>
      <Header clockMore={clockInHead} more={moreInHead} net={net.notYet} clock="09:50Z" />
      <Header clockMore={clockInHead} more={moreInHead} callsign="XAMPLE1" route={route()} net={net.notYet} meta="Example Air, XTWN" clock="09:50Z" />
      <Header clockMore={clockInHead} more={moreInHead} callsign="XAMPLE1" route={route()} net={net.online} meta="Example Air, XTWN" outs={outs} clock="10:20Z" />
      <Header clockMore={clockInHead} more={moreInHead} callsign="XAMPLE1" route={route()} net={net.lost} meta="Example Air, XTWN" outs={outs.slice(0, 1)} clock="10:24Z" />
      <Header clockMore={clockInHead} more={moreInHead} callsign="XAMPLE1" route="Free flight" meta="Example Air, XTWN" clock="10:24Z" old />
    </div>
  );
}

/** The clock is whole and stays inside the window, nothing lies on something else, and the ways out are gone in a narrow window. */
export function check(view?: string): string[] {
  const wrong: string[] = [];
  document.querySelectorAll<HTMLElement>('.wl-header').forEach((header, row) => {
    const say = (what: string) => wrong.push(`header ${row + 1}: ${what}`), clock = header.querySelector<HTMLElement>('.wl-header__clock')!, at = clock.getBoundingClientRect();
    if (at.right > innerWidth - 4 + 0.5 || clock.scrollWidth > Math.ceil(at.width)) say(`the clock ends at ${at.right.toFixed(1)}`);
    if (view !== 'long' && Math.abs(at.right - (innerWidth - parseFloat(getComputedStyle(header).paddingLeft))) > 0.5) say('the clock is not in line with the page');
    const parts = [...header.children].map((part) => part.getBoundingClientRect()).filter((box) => box.width);
    parts.forEach((box, i) => { if (i && box.left < parts[i - 1].right) say(`part ${i + 1} lies on the one before`); });
  });
  // Two of the heads here have ways out.
  if ([...document.querySelectorAll('.wl-header__outs')].filter((outs) => outs.checkVisibility()).length !== (innerWidth > 1000 ? 2 : 0)) wrong.push('the ways out');
  return wrong;
}
