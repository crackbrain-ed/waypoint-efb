import { Value } from '../../base/Value.tsx';
import { State } from '../State.tsx';

const more = { press: 'example.more', open: false, onPress: () => {} };
const LONG = 'Example Approach North and Example Control, likely';

export const views = ['states', 'lines', 'focus', 'long'];
export const keys = { focus: ['Tab'] };

export default function Scene({ view }: { view?: string }) {
  if (view === 'focus') return <div className="g-states"><State name="reached by the keyboard"><Value wire="x.ias" label="IAS" figure="280" unit="kt" more={more} /></State></div>;
  if (view === 'long') {
    return (
      <div className="g-states">
        <State name="a long label"><Value wire="x.fuel" label={LONG} figure="5,900" unit="kg" /></State>
        <State name="a long label with a tag"><div style={{ width: 160 }}><Value wire="x.level" label={LONG} tag={{ text: 'QNH 1013', tone: 'caution' }} figure="14,000" unit="ft" /></div></State>
        <State name="a long figure"><Value wire="x.net" label="Network" figure={LONG} more={more} /></State>
        <State name="a long sign"><Value wire="x.fuel" label="Fuel" state="sign" sign={LONG} /></State>
        <State name="a long station"><Value wire="x.here" call label={LONG} icon="atc-control" figure="126.700" next={{ figure: '124.200', icon: 'atc-approach', text: LONG }} /></State>
      </div>
    );
  }
  if (view === 'lines') {
    return (
      <div className="g-states">
        <State name="with a tag: a word, a caution, one not read">
          <div className="g-row">
            <Value wire="x.level" label="Level" tag={{ text: 'STD' }} figure="FL250" />
            <Value wire="x.level" label="Level" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="14,000" unit="ft" />
            <Value wire="x.level" label="Level" tag={{ text: 'not read', muted: true }} figure="FL250" />
          </div>
        </State>
        <State name="a second line; the figures stay in line">
          <div style={{ display: 'flex', alignItems: 'baseline', gap: 24 }}><Value wire="x.level" label="Level" tag={{ text: 'STD' }} figure="FL240" under={{ text: 'plan FL250 here' }} /><Value wire="x.ias" label="IAS" figure="280" unit="kt" /></div>
        </State>
        <State name="the wind from behind, from ahead, from the left"><div className="g-row">{[0, 180, 90].map((to) => <Value key={to} wire="x.wind" label="Wind" figure="30" unit="kt" toDeg={to} />)}</div></State>
        <State name="opens its list, and the same without one"><div className="g-row"><Value wire="x.pax" label="On board" figure="142" more={more} /><Value wire="x.pax" label="On board" figure="142" /><Value wire="x.pax" label="On board" figure="142" more={{ ...more, open: true }} /></div></State>
        <State name="the station to call and the next one"><Value wire="x.here" call label="Example Control, likely" icon="atc-control" figure="126.700" next={{ figure: '124.200', icon: 'atc-approach', text: 'XEXB Approach, 14 min' }} /></State>
      </div>
    );
  }
  return (
    <div className="g-states">
      <State name="a figure, a time, a code"><div className="g-row"><Value wire="x.ias" label="IAS" figure="280" unit="kt, M .70" /><Value wire="x.eta" label="Landing" figure="about 10:39" unit="Z" /><Value wire="x.type" label="Aircraft" figure="XX-AAA" /></div></State>
      <State name="old: muted with its age, it does not roll"><div className="g-row"><Value wire="x.gs" label="Ground speed" figure="442" unit="kt" old="2 min old" /><Value wire="x.wind" label="Wind" figure="30" unit="kt" toDeg={0} old="4 min old" /></div></State>
      <State name="no reading: its short sign"><Value wire="x.fuel" label="Fuel" state="sign" sign="no reading" /></State>
    </div>
  );
}

/** A list does not change the height; what is long stays in its place; the last visible part is the last child. */
export function check(view?: string): string[] {
  const wrong: string[] = [], all = [...document.querySelectorAll<HTMLElement>('.wl-value')];
  if (view === 'lines') {
    const heights = all.filter((v) => v.dataset.v === 'x.pax').map((v) => v.getBoundingClientRect().height);
    if (new Set(heights).size !== 1) wrong.push(`the same value is ${heights.join(', ')} px high with a list and without`);
    // The figure stays where it is without the arrow down.
    const places = all.filter((v) => v.dataset.v === 'x.pax').map((v) => {
      const at = v.getBoundingClientRect(), figure = v.querySelector('.wl-digits')!.getBoundingClientRect();
      return [figure.left - at.left, figure.top - at.top].map(Math.round).join(', ');
    });
    if (new Set(places).size !== 1) wrong.push(`the figure stands at ${places.join(' and at ')} with a list and without`);
  }
  for (const value of all) {
    const at = value.getBoundingClientRect(), last = value.lastElementChild!.getBoundingClientRect();
    const label = value.querySelector('.wl-value__label'), tag = value.querySelector('.wl-value__label .wl-tag');
    if (label && tag && tag.getBoundingClientRect().right > label.getBoundingClientRect().right + 1) wrong.push(`the tag of ${value.dataset.v} leaves its label`);
    // The arrow down stands right after the label or its tag, on their line.
    const arrow = value.querySelector('.wl-value__opens'), before = arrow?.previousElementSibling;
    if (arrow && before) {
      const a = arrow.getBoundingClientRect(), b = before.getBoundingClientRect();
      if (a.left - b.right > 4 || Math.abs((a.top + a.bottom - b.top - b.bottom) / 2) > 2) wrong.push(`the arrow of ${value.dataset.v} stands ${Math.round(a.left - b.right)} px beside its label`);
    }
    if (at.right > innerWidth) wrong.push(`${value.dataset.v} ends at ${Math.round(at.right)} px`);
    if (Math.abs(at.bottom - last.bottom) > 1) wrong.push(`${value.dataset.v} is ${Math.round(at.bottom - last.bottom)} px higher than its last line`);
  }
  if (view === 'focus' && getComputedStyle(all[0]).outlineStyle !== 'solid') wrong.push('no ring for the keyboard');
  return wrong;
}
