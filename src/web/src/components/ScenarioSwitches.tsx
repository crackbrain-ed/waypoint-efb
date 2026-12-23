import { kindNames, networkOf, switchesOf, scenarioFor, type FlightKind, type ScenarioId } from '../viewModel.ts';

const kinds = Object.entries(kindNames) as [FlightKind, string][];

/** The scenario as two choices: what kind of flight, and whether it is flown on VATSIM. Fly and Flows share it. */
export function ScenarioSwitches({ scenario, online, pick }: {
  scenario: ScenarioId;
  /** The second choice as last made, which a free flight hides. */
  online?: boolean;
  pick: (scenario: ScenarioId, online: boolean) => void;
}) {
  const now = switchesOf(scenario);
  const net = now.kind === 'free' ? online ?? false : now.online;
  return (
    <div className="wp-switches">
      <div className="wp-segmented" role="radiogroup" aria-label="Kind of flight">
        {kinds.map(([kind, words]) => (
          <button type="button" className="wp-segmented__item" role="radio" aria-checked={now.kind === kind} key={kind}
            onClick={() => pick(scenarioFor(kind, net), net)}>{words}</button>
        ))}
      </div>
      {now.kind !== 'free' && (
        <div className="wp-segmented" role="radiogroup" aria-label="Network">
          {([[true, networkOf(scenarioFor(now.kind, true))], [false, 'Offline']] as const).map(([value, words]) => (
            <button type="button" className="wp-segmented__item" role="radio" aria-checked={net === value} key={words}
              onClick={() => pick(scenarioFor(now.kind, value), value)}>{words}</button>
          ))}
        </div>
      )}
    </div>
  );
}
