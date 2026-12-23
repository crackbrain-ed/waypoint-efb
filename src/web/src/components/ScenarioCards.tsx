import { useSyncExternalStore, type ReactNode } from 'react';
import { isOnline, kindNames, networkOf, scenarioFor, switchesOf, type FlightKind, type ScenarioId } from '../viewModel.ts';
import { Icon } from './Icon.tsx';

const cards: { kind: FlightKind; icon: string; line: string }[] = [
  { kind: 'airline', icon: 'building', line: 'Your airline’s flights' },
  { kind: 'simbrief', icon: 'route', line: 'Your own route' },
  { kind: 'free', icon: 'plane', line: 'No plan, just fly' },
];

const media = (query: string) => {
  const list = typeof window !== 'undefined' && typeof window.matchMedia === 'function' ? window.matchMedia(query) : null;
  return () => useSyncExternalStore(
    (told) => { list?.addEventListener('change', told); return () => list?.removeEventListener('change', told); },
    () => list?.matches ?? false,
  );
};
/** A phone: three tiles, and the chosen one's line and switch under them. */
export const usePhone = media('(max-width: 600px)');
/** Under this width the pass is below what is picked, and Dispatch stays at the foot of the screen. */
export const useNarrow = media('(max-width: 900px)');

function Network({ kind, online, pick, fill }: { kind: FlightKind; online: boolean; pick: (scenario: ScenarioId) => void; fill?: boolean }) {
  return (
    <div className={fill ? 'wp-segmented wp-segmented--fill' : 'wp-segmented'} role="radiogroup" aria-label={`Network for ${kindNames[kind]}`}>
      {([[true, networkOf(scenarioFor(kind, true))], [false, 'Offline']] as const).map(([value, words]) => (
        <button type="button" className="wp-segmented__item" role="radio" aria-checked={online === value} key={words}
          onClick={() => pick(scenarioFor(kind, value))}>{words}</button>
      ))}
    </div>
  );
}

/**
 * How you fly: one card for each kind of flight, with its own network switch. A press on the switch chooses its card too.
 * While Dispatch runs the cards are locked and only say what was chosen.
 */
export function ScenarioCards({ scenario, netOf, lacking, pick, locked, hint, children }: {
  scenario: ScenarioId; hint?: string | null; locked?: boolean;
  netOf?: (kind: FlightKind) => boolean;
  /** The account this kind of flight is made with is not set up. */
  lacking?: (kind: FlightKind) => boolean;
  pick?: (scenario: ScenarioId) => void;
  /** At the end of the head. */
  children?: ReactNode;
}) {
  const phone = usePhone();
  const now = switchesOf(scenario).kind;
  const net = (kind: FlightKind) => (kind === now ? isOnline(scenario) : netOf?.(kind) ?? false);
  const side = (kind: FlightKind, fill?: boolean) => {
    if (kind === 'free') return <span className="fx-tag">No network</span>;
    if (locked) return kind === now ? <span className="fx-tag"><Icon name="lock" />{net(kind) ? networkOf(scenario) : 'Offline'}</span> : null;
    if (lacking?.(kind)) return <span className="fx-tag fx-card__lacks"><Icon name="plug" />Not connected</span>;
    return <Network kind={kind} online={net(kind)} pick={pick!} fill={fill} />;
  };
  return (
    <section className="fx-how" data-locked={locked || undefined}>
      <div className="fx-how__head">
        <h2 className="fx-cap">How you fly</h2>
        {hint && <p className="fx-how__hint">{hint}</p>}
        {children}
      </div>
      <div className="fx-cards" role="radiogroup" aria-label="Kind of flight">
        {cards.map(({ kind, icon, line }) => (
          <div className="fx-card" data-chosen={kind === now || undefined} key={kind}>
            <button type="button" className="fx-card__pick" role="radio" aria-checked={kind === now} aria-label={kindNames[kind]} disabled={locked}
              onClick={() => pick!(scenarioFor(kind, net(kind)))}>
              {phone ? <span className="wp-icon-tile"><Icon name={icon} /></span> : <span className="fx-card__radio"><Icon name="check" /></span>}
              <span className="fx-card__name">{kindNames[kind]}{!phone && <small>{line}</small>}</span>
            </button>
            {!phone && side(kind)}
          </div>
        ))}
      </div>
      {phone && <div className="fx-how__panel"><p>{cards.find((c) => c.kind === now)!.line}</p>{side(now, true)}</div>}
    </section>
  );
}
