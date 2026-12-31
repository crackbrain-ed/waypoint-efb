// What each value of the page tells, by one key, so that nothing stands there twice: what the top shows of an airport is left out of its foot.
// The Zulu time is the one that may stand in both, as the owner asked for it.
import type { End } from './runway.ts';
import type { StageValue } from './values.ts';

/** What the foot can tell of an airport. `across`: the wind's part across the runway. */
export type Kind = 'wind' | 'across' | 'visibility' | 'cloud' | 'runway' | 'qnh' | 'atis';
export type AirportFact = `${'dep' | 'arr'}.${Kind}`;
/** Of the flight and the aircraft itself. The setting of its altimeter and the wind around it are not those of a report. */
type OwnFact = `own.${'near' | 'nearRunway' | 'nearWind' | 'route' | 'toGo' | 'level' | 'altimeter' | 'airspeed' | 'groundSpeed' | 'wind' | 'vertical' | 'fuel' | 'cargo' | 'passengers' | 'squawk' | 'offBlocks' | 'takeOff' | 'onBlocks' | 'touchdown' | 'step' | 'apps' | 'type' | 'network' | 'radio' | 'backBy' | 'descent' | 'nextAtc' | 'away' | 'airTime' | 'blockTime' | 'report'}`;
export type Fact = AirportFact | OwnFact | 'zulu';

export const factAt = (end: End, kind: Kind): AirportFact => `${end === 'from' ? 'dep' : 'arr'}.${kind}`;

/** By the id of the value in the maps. */
const FACTS: Partial<Record<string, readonly Fact[]>> = {
  'dis.step': ['own.step'], 'dis.dep': ['own.offBlocks'], 'dis.type': ['own.type'], 'dis.net': ['own.network'], 'dis.apps': ['own.apps'],
  'sim.route': ['own.route'], 'std.off': ['own.offBlocks'], 'std.pax': ['own.passengers'], 'std.fuel': ['own.fuel'], 'std.cargo': ['own.cargo'], 'std.rwy': ['dep.runway'],
  // On the ground the wind at the aircraft is the wind at the airport.
  'txo.gs': ['own.groundSpeed'], 'txo.wind': ['dep.wind'], 'txo.alt': ['own.altimeter'], 'txo.squawk': ['own.squawk'], 'txo.toff': ['own.takeOff'],
  'air.togo': ['own.toGo'], 'air.run': ['arr.runway', 'own.toGo'], 'air.level': ['own.level', 'own.altimeter'], 'air.ias': ['own.airspeed'], 'air.gs': ['own.groundSpeed'], 'air.wind': ['own.wind'], 'air.vs': ['own.vertical'],
  'air.fuel': ['own.fuel'], 'air.eta': ['zulu'],
  'atc.calls': ['own.radio'], 'atc.here': ['own.radio'], 'atc.next': ['own.radio'], 'atc.none': ['own.radio'], 'atc.lost': ['own.radio'], 'txi.freq': ['own.radio'],
  'away.need': ['own.backBy'], 'air.tod': ['own.descent'], 'away.natc': ['own.nextAtc'], 'away.gone': ['own.away'], 'away.squawk': ['own.squawk'],
  'emg.near': ['own.near'], 'emg.runway': ['own.nearRunway'], 'emg.wind': ['own.nearWind'],
  'txi.onb': ['own.onBlocks'], 'txi.land': ['own.touchdown'], 'deb.land': ['own.touchdown'], 'deb.air': ['own.airTime'], 'deb.block': ['own.blockTime'], 'deb.report': ['own.report'], 'txi.fuel': ['own.fuel'],
};
/** What a value of the page tells; empty for one that has no key yet, which the test refuses. */
export function factsOf(v: StageValue): readonly Fact[] {
  const facts = FACTS[v.wire] ?? [];
  // The runway at the stand has the wind across it beside its name, where that is known.
  return v.wire === 'std.rwy' && v.unit ? [...facts, 'dep.across'] : facts;
}
export const factsOfAll = (values: readonly StageValue[]): Set<Fact> => new Set(values.flatMap(factsOf));
