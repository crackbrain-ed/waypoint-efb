import { gateRows, type Gate } from '../flightBand.ts';
import { usePopup } from '../usePopups.ts';
import { formatTime } from '../viewModel.ts';

/** A folded gate of the flight: its name, its time and where that time comes from. A press tells plan, actual and difference. */
export function GateChip({ gate, fresh, alignEnd }: { gate: Gate; fresh?: boolean; alignEnd?: boolean }) {
  const popups = usePopup();
  const id = `gate-${gate.id}`;
  const open = popups.open === id;
  const next = gate.state === 'next';
  const say = next ? null : gate.note;
  return (
    <span className={next ? 'ol-gate ol-gate--next' : 'ol-gate'}>
      <button type="button" className={next ? 'ol-chip ol-chip--next' : 'ol-chip'} data-state={gate.state} data-new={fresh ? '' : undefined}
        aria-expanded={open} aria-controls={id} title="Plan, actual and the difference" onClick={() => popups.toggle(id)}>
        <span className="ol-chip__name">{gate.name}</span>
        {!next && gate.at && <time className="ol-chip__time" dateTime={gate.at}>{formatTime(gate.at)}</time>}
        {say && <span className="ol-chip__note" data-late={gate.late ? '' : undefined}>{say}</span>}
      </button>
      <span className="wp-popover ol-gate__told" role="dialog" aria-label={gate.name} id={id} data-align={alignEnd ? 'end' : undefined} hidden={!open}>
        <span className="wp-popover__title">{gate.name}</span>
        <dl className="wp-measure__rows">
          {gateRows(gate).map((r) => <div key={r.label}><dt>{r.label}</dt><dd>{r.at ? formatTime(r.at) : r.words}</dd></div>)}
        </dl>
      </span>
    </span>
  );
}
