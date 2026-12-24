import { Bars } from '../../data/Bars.tsx';
import { State } from '../State.tsx';

const head = ['Aircraft', 'Hours'] as const;
export default function Scene() {
  return (
    <div style={{ display: 'grid', gap: 16, maxWidth: 760, padding: 24 }}>
      <State name="hours by aircraft"><div style={{ width: '100%' }}><Bars label="Hours by aircraft" head={head} rows={[{ id: 'a', label: 'Example Twinjet', figure: '61 h', share: 1 }, { id: 'b', label: 'Example Prop', figure: '22 h', share: 0.36 }, { id: 'c', label: 'Example Trijet', figure: '9 h', share: 0.15 }]} /></div></State>
      <State name="none, and not recorded"><div style={{ width: '100%' }}><Bars label="Taxi times" head={['Airport', 'Minutes']} rows={[{ id: 'a', label: 'XEXA', figure: '12 min', share: 0.8 }, { id: 'b', label: 'XEXB', figure: '0 min', share: 0 }, { id: 'c', label: 'XEXC', figure: 'Not recorded', share: null }]} /></div></State>
      <State name="long names"><div style={{ width: '100%' }}><Bars label="Hours by aircraft" head={head} rows={[{ id: 'a', label: 'Example Twinjet with a name that goes on for a while', figure: '1,261 h 40 min', share: 1 }, { id: 'b', label: 'UnbrokenUnbrokenUnbroken', figure: '2 h', share: 0.02 }]} /></div></State>
    </div>
  );
}

export function check(): string[] {
  return [...document.querySelectorAll('.wl-bars')].flatMap((bars) => [...([...bars.querySelectorAll('.wl-bars__bar')].some((b) => b.getBoundingClientRect().width < 60) ? ['the bars have no room'] : []), ...[...bars.querySelectorAll('.wl-bars__row')].filter((r) => r.scrollWidth > r.clientWidth + 1).map((r) => `"${r.textContent}" is wider than its row`)]);
}
