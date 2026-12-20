import type { ReactNode } from 'react';
import type { Screen } from '../flightScreen.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';

export interface Waiting { disabled: boolean; onEnd: () => void; onCopy: (() => void) | null; error: string | null }

/** The one frame of the bar, directly under the header. */
export function BarFrame({ children, quiet }: { children: ReactNode; quiet?: boolean }) {
  return <footer className="wp-app__bar wp-action-bar" role="region" aria-label="Next" data-quiet={quiet ? '' : undefined}>{children}</footer>;
}

/** One thing said and its presses. */
export function NextBar({ icon, title, line, children }: { icon: string; title: string; line: string; children?: ReactNode }) {
  return (
    <BarFrame>
      <section className="wp-ask">
        <span className="wp-icon-tile wp-ask__tile" data-tint="azure"><Icon name={icon} /></span>
        <div className="wp-ask__body">
          <h2 className="wp-ask__title">{title}</h2>
          <p className="wp-ask__line"><span>{line}</span></p>
        </div>
        <div className="wp-ask__actions">{children}</div>
      </section>
    </BarFrame>
  );
}

/** The quiet actions of the bar. Null handlers leave their item out. */
function More({ onRecord, onCancel, onEnd, onLeave, onBack }: {
  onRecord: ((from: HTMLElement) => void) | null; onCancel: (() => void) | null;
  onEnd: (() => void) | null;
  /** Set while the pilot may step away from VATSIM. */
  onLeave?: (() => void) | null;
  /** Set while the pilot stays off VATSIM after the connection ended. */
  onBack?: (() => void) | null;
}) {
  const popups = usePopup();
  const open = popups.open === 'more';
  if (!onRecord && !onCancel && !onEnd) return null;
  return (
    <div className="wp-action-bar__actions">
      {onLeave && <button type="button" className="wp-button wp-button--ghost" onClick={onLeave}>Step away</button>}
      {onBack && <button type="button" className="wp-button wp-button--ghost" onClick={onBack}>Reconnect</button>}
      <div className="wp-anchor">
        <button type="button" className="wp-button wp-button--ghost" aria-haspopup="menu" aria-expanded={open} aria-controls="more"
          onClick={() => popups.toggle('more')}>
          <Icon name="more" />More
        </button>
        <div className="wp-menu" role="menu" id="more" data-align="end" hidden={!open}>
          {onRecord && (
            <button type="button" className="wp-menu__item" role="menuitem"
              onClick={(e) => onRecord(e.currentTarget.closest('.wp-anchor')!.querySelector<HTMLElement>('[aria-controls="more"]')!)}>
              <Icon name="stages" />Flight record
            </button>
          )}
          {onCancel && (
            <button type="button" className="wp-menu__item wp-menu__item--danger" role="menuitem" onClick={onCancel}>
              <Icon name="x" />Cancel this flight
            </button>
          )}
          {onEnd && (
            <button type="button" className="wp-menu__item wp-menu__item--danger" role="menuitem" onClick={onEnd}>
              <Icon name="stopped" />End this flight
            </button>
          )}
        </div>
      </div>
    </div>
  );
}

export function ActionBar({ screen, asks, waiting, interruptedAt, onRecord, onCancel, onEnd = null, onLeave, onBack, said }: {
  screen: Screen; asks: { bar: ReactNode; queue: ReactNode }; waiting: Waiting | null; interruptedAt: string | null; onRecord: (from: HTMLElement) => void;
  /** Set while the flight can be cancelled. */
  onCancel: (() => void) | null;
  /** Set while it is open and can't be cancelled. */
  onEnd?: (() => void) | null;
  onLeave?: (() => void) | null;
  onBack?: (() => void) | null;
  /** A quiet line in place of the stage's own. */
  said?: { icon: string; text: string } | null;
}) {
  if (asks.bar) {
    return <BarFrame>{asks.bar}{asks.queue}<More onRecord={null} onCancel={onCancel} onEnd={onEnd} onBack={onBack} /></BarFrame>;
  }
  if (waiting) {
    return (
      <BarFrame>
        <section className="wp-ask">
          <span className="wp-icon-tile wp-ask__tile" data-tint="azure">
            <Icon name="plane" /><span className="wp-tile-badge" data-status="needs-you"><Icon name="hand" /></span>
          </span>
          <div className="wp-ask__body">
            <h2 className="wp-ask__title">Load your aircraft at the last position</h2>
            <p className="wp-ask__line">
              <span>{waiting.error ?? 'In MSFS, on the world map.'}</span>
              <span className="wp-ask__close"><Icon name="eye" />wayPoint will see it</span>
            </p>
          </div>
          <div className="wp-ask__actions">
            <button type="button" className="wp-button wp-button--lg" disabled={waiting.disabled} onClick={waiting.onEnd}>End as incomplete…</button>
            {waiting.onCopy && (
              <button type="button" className="wp-button wp-button--primary wp-button--lg" onClick={waiting.onCopy}>
                <Icon name="copy" />Copy position
              </button>
            )}
          </div>
        </section>
      </BarFrame>
    );
  }
  const bar = said ?? screen.bar;
  const text = interruptedAt ? `This flight was interrupted at ${interruptedAt}.` : bar.text;
  // Nothing to press and nothing for the pilot (design review 9): one quiet line that gives its height to the content.
  return (
    <BarFrame quiet={!interruptedAt && !asks.queue}>
      <p className="wp-action-bar__next">
        <span className="wp-action-bar__icon"><Icon name={interruptedAt ? 'gap' : bar.icon} /></span>
        <span className="wp-action-bar__text">{text}</span>
      </p>
      {!interruptedAt && <More onRecord={screen.more ? onRecord : null} onCancel={onCancel} onEnd={onEnd} onLeave={onLeave} onBack={onBack} />}
      {asks.queue}
    </BarFrame>
  );
}
