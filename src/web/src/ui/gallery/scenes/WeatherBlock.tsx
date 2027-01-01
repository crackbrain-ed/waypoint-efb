import { Block, DRY, other, RAIN, wordsCut } from '../weather.tsx';
import { State } from '../State.tsx';

const FOG = other(DRY, {}, 'fog', 'weather-fog', '600 m', 'overcast, 200 ft'), LONG = 'XAMPLE1 XEXA 100950Z AUTO 29012G22KT 250V320 6000 1200SW R34/P2000N -SHRA BR FEW008 SCT012CB BKN018 OVC040 07/05 Q1012 TEMPO 3000 TSRA BKN010CB';
export const views = ['brief', 'states', 'more', 'both'];

export default function Scene({ view = 'brief' }: { view?: string }) {
  if (view === 'both') return (
    <div className="g-states">
      <State name="Without a report"><Block of={DRY} word={null} icon={undefined} metar={null} none="No weather report" cells={DRY.block.cells.filter((c) => /runway/.test(c.key))} /></State>
      <State name="A long weather, and another to come"><Block of={RAIN} word="thunderstorm with heavy rain" icon="weather-storm" forecast="then thunderstorms possible" /></State>
      <State name="What the top of the page says is left out, a new ATIS"><Block of={RAIN} cells={RAIN.block.cells.filter((c) => !/runway/.test(c.key)).map((c) => (/atis/.test(c.key) ? { ...c, text: 'ATIS L', mark: 'new' } : c))} /></State>
    </div>
  );
  if (view === 'more') return (
    <div className="g-states">
      <State name="Opens a list, and the sim differs"><Block of={RAIN} more={{ press: 'example', open: false, onPress: () => {} }} rows={['wind', 'visibility', 'qnh']} differs="The sim differs: 230° 6 kt, QNH 1009" /></State>
      <State name="Wind shear, as it was sent"><Block of={RAIN} mode="metar" caution="Wind shear reported: runway 34" /></State>
      <State name="Only an ATIS"><Block of={DRY} word={null} icon={undefined} metar={null} none="No weather report" atis="EXAMPLE CITY INFORMATION C, RUNWAY 07 IN USE" mode="metar" /></State>
      <State name="An old report as it was sent"><Block of={RAIN} mode="metar" age="08:50Z" ageSaid="Old report of" /></State>
    </div>
  );
  if (view === 'brief') return (
    <div className="g-states">
      <State name="Dry"><Block of={DRY} /></State>
      <State name="Rain, with a forecast"><Block of={RAIN} forecast="then thunderstorms possible" /></State>
      <State name="A value that is not known keeps its place"><Block of={FOG} cells={FOG.block.cells.map((c) => (/visibility|runway/.test(c.key) ? { ...c, text: null } : c))} /></State>
      <State name="Calm, without a local time"><Block of={DRY} times={{ zulu: '09:50Z', note: 'now', said: '09:50 UTC, now' }} cells={DRY.block.cells.map((c) => (/wind/.test(c.key) ? { ...c, icon: 'wind', text: 'calm' } : c))} /></State>
    </div>
  );
  return (
    <div className="g-states">
      <State name="A long name that opens a list"><Block of={RAIN} name="XEXB Example City International" more={{ press: 'example', open: false, onPress: () => {} }} /></State>
      <State name="As it was sent, a long one"><Block of={RAIN} mode="metar" metar={LONG} /></State>
      <State name="An old report"><Block of={RAIN} age="08:50Z" ageSaid="Old report of" source="Report of the sim" cells={RAIN.block.cells.filter((c) => !/atis/.test(c.key)).map((c) => ({ ...c, muted: undefined }))} /></State>
    </div>
  );
}

export function check(): string[] {
  const wrong = wordsCut();
  for (const e of document.querySelectorAll('.wl-weather-block__words, .wl-weather-block__now, .wl-weather-block__title, .wl-weather-block__clocks')) {
    const box = e.getBoundingClientRect(), room = e.closest('.wl-weather-block')!.getBoundingClientRect();
    if (box.right > room.right + 1) wrong.push(`"${e.textContent}" is ${Math.ceil(box.right - room.right)} px wider than its block`);
  }
  for (const row of document.querySelectorAll('.wl-weather-block__row:has(.wl-weather-block__cell)')) {
    const words = [...row.children].map((c) => c.getBoundingClientRect()), inner = [...row.children].map((c) => c.lastElementChild?.getBoundingClientRect());
    inner.forEach((b, i) => { const next = words[i + 1]; if (b && next && b.bottom > next.top && b.right > next.left + 0.5) wrong.push(`"${row.children[i].textContent}" runs into the next value`); });
  }
  return wrong;
}
