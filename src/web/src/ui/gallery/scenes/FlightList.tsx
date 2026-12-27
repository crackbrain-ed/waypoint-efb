import { FlightList, type FlightInColumns, type ListedFlight } from '../../data/FlightList.tsx';

const flight = (id: string, route: string, date: string, aircraft: string, figure: string, rate: string, more: Partial<ListedFlight> = {}): ListedFlight => ({ id, route, date, aircraft, figure, rate, recorded: true, opens: true, ...more });
const ROWS = [flight('1', 'XEXB to XEXA', '10 Jan', 'Example Twinjet', '1.24 G', '150 ft/min, good'), flight('2', 'XEXA to XEXB', '2 Jan', 'Example Twinjet', '1.62 G', '390 ft/min, firm'), flight('3', 'XEXD to XEXA', '27 Dec', 'Example Prop', 'Not recorded', '', { recorded: false })];
const under = (date: string, aircraft: string, figure: string) => ({ date, aircraft, figure });
const WHOLE = [
  flight('1', 'XEXB to XEXA', '10 Jan', 'Example Twinjet', '1.24 G', '150 ft/min, good', { names: 'Sampleville to Exampleton', under: under('0:52 h', 'XX-AAA, XAMPLE1', 'Score 88') }), flight('2', 'XEXA to XEXC', '2 Jan', 'Type not told', '390 ft/min', '', { under: under('1:10 h', 'XAMPLE2', 'Parts scored, no total') }),
  flight('3', 'XEXC to XEXF', '14 Dec 2025', '', '', '', { names: 'Testford to XEXF', recorded: false, opens: false, mark: 'Imported from the network' }), flight('4', 'XEXD to XEXA', '27 Dec 2025', 'Example Prop', 'Not recorded', '', { recorded: false, under: under('0:36 h', 'XX-AAB, XAMPLE1', 'No score') }),
  flight('5', 'XEXA to XEXB, by way of XEXC', '30 September 2026', 'Example Twinjet with a name that goes on', '1.21 G', '1,150 ft/min, hard', { names: 'Exampleton to Testford upon Example · Northern Example Regional and Intercontinental Airport', under: under('12:36 h', 'UnbrokenUnbrokenUnbroken', 'Score 100') }),
];
const told = (id: string, route: string, date: string, aircraft: string, stood: string, block: string, figure: string, rate: string, score: string, more: Partial<FlightInColumns> = {}): FlightInColumns => ({ ...flight(id, route, date, aircraft, figure, rate), stood, block, score, scored: true, ...more });
const COLUMNS = { flight: 'Flight', stood: 'What stood out', block: 'Block', landing: 'Touchdown', score: 'Landing score' };
const IN_COLUMNS = [
  told('1', 'XEXB to XEXA', '10 Jan, XAMPLE1', 'XX-AAA, Example Twinjet', '6 min late into the descent', '52 min', '1.24 G', 'good, 150 ft/min', '88', { names: 'Sampleville to Exampleton' }),
  told('2', 'XEXA to XEXC', '2 Jan, XAMPLE2', 'Type not told', '1.62 G, a firm landing', '1 h 10 min', '390 ft/min', '', 'Parts scored, no total', { scored: false, mark: 'Planned to XEXB' }),
  told('3', 'XEXD to XEXA', '27 Dec 2025, XAMPLE1', 'XX-AAB, Example Prop', 'Not worked out yet', 'Block time not recorded', 'Not recorded', '', 'No score', { recorded: false, scored: false }),
  told('4', 'XEXA to XEXB, by way of XEXC', '30 September 2026, UnbrokenUnbrokenUnbroken', 'XX-AAA, Example Twinjet with a name that goes on', '26 kt above your touchdown speed at 1,000 ft', '12 h 36 min', '1.21 G', 'hard, 1,150 ft/min', '100', { names: 'Exampleton to Testford upon Example · Northern Example Regional and Intercontinental Airport' }),
];
export const views = ['plain', 'whole', 'columns'];

export default function Scene({ view = 'plain' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: 24 }}>{view === 'columns' ? <FlightList rows={IN_COLUMNS} columns={COLUMNS} press="example" onOpen={() => {}} /> : <FlightList rows={view === 'whole' ? WHOLE : ROWS} press="example" onOpen={() => {}} />}</div>;
}

/** Nothing leaves its row, no two parts of a row cover each other, and only a row that opens has the sign for it. */
export function check(): string[] {
  const wrong: string[] = [];
  for (const row of document.querySelectorAll('.wl-flight-list li > .wl-flight-list__row')) {
    const cells = [...row.children].map((c) => ({ text: c.textContent, at: c.getBoundingClientRect() })).filter((c) => c.text);
    if (row.scrollWidth > row.clientWidth + 1) wrong.push(`"${row.textContent}" is wider than the list`);
    for (const [i, a] of cells.entries()) for (const b of cells.slice(i + 1)) if (Math.min(a.at.right, b.at.right) - Math.max(a.at.left, b.at.left) > 1 && Math.min(a.at.bottom, b.at.bottom) - Math.max(a.at.top, b.at.top) > 1) wrong.push(`"${a.text}" and "${b.text}" cover each other`);
    if (row.querySelector('.wl-flight-list__aircraft, .wl-flight-list__stood')!.getBoundingClientRect().width < 100) wrong.push(`the aircraft or what stood out of "${row.textContent}" has no room`);
    if (row.matches('button') !== Boolean(row.querySelector('svg'))) wrong.push(`"${row.textContent}" says something else than it does`);
  }
  return wrong;
}
