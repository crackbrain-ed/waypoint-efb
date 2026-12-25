import { LeadValue } from '../../../base/LeadValue.tsx';
import { Sentence } from '../../../base/Sentence.tsx';
import { Value } from '../../../base/Value.tsx';
import { ValueGrid } from '../../../base/ValueGrid.tsx';
import { call, ground, light } from '../../air.tsx';
import { STAGES } from '../../flight.ts';
import { InPage } from '../../line.tsx';
import { checkStage, keptOf, Page, timeOf, TIMES } from '../../page.tsx';
import { DRY } from '../../weather.tsx';

/** At the stand, while the passengers board. The aircraft is at its first stop, and nothing is asked. */
export const views: string[] = TIMES;
export const kept = keptOf();
const { model } = STAGES.stand, STAND = { ...model, nodes: model.nodes.map((n) => (n.id === 'off' ? { ...n, state: 'at' as const } : n)) };

export default function Scene({ view }: { view?: string }) {
  const time = timeOf(view);
  return (
    <Page time={time} clock="09:50Z" net={['online', 'Online']} outs stage={() => ({
      values: (
        <ValueGrid lead={<LeadValue wire="off" label="Off blocks in" figure="13" unit="min" />}>
          <Value wire="pax" icon="passengers" label="On board" figure="102" unit="of 150" /><Value wire="fuel" icon="fuel-truck" label="Fuel" figure="3,180" unit="of 5,900 kg" />
          <Value wire="cargo" icon="briefcase" label="Cargo" figure="920" unit="of 2,000 kg" /><Value wire="runway" label="Runway" figure="07" unit="wind 3 kt from the right" />
        </ValueGrid>
      ),
      sentence: <Sentence tone="working" icon="passengers" share={102 / 150}>Boarding. Nothing for you now.</Sentence>,
      ...call('tower', 'XEXA Ground', '121.900', { figure: '118.100', icon: 'tower', text: 'XEXA Tower, next' }),
      line: <InPage model={STAND}>{light(time)}</InPage>, foot: ground(DRY, 'left', 'runway'),
    })} />
  );
}
export const check = checkStage;
