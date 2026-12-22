import { airlineSays } from '../flyModel.ts';
import type { AirlineIdentity } from '../state.ts';
import { Select } from './Select.tsx';

/** The airline belongs to the pilot's vAMSYS account, not to one window: said wherever a switch is offered. */
export const SWITCH_NOTE = 'Switching changes the airline in every vAMSYS window you have open.';

/**
 * The pick list of the pilot's airlines, "Example Air · XEXA", the active one chosen. Only with two or more airlines read whole;
 * while a switch or a reading runs nothing can be picked. Picking the active one again does nothing.
 */
export function AirlinePicker({ id, labelId, identity, busy, pick, bare }: {
  /** In a field: as wide as it, and without the note, which the field says itself. */
  bare?: boolean; id: string; labelId: string; identity: AirlineIdentity | null | undefined; busy: boolean; pick: (id: string, name: string) => void;
}) {
  const { list, working } = airlineSays(identity);
  if (!list) return null;
  const current = list.find((c) => c.current) ?? null;
  return (
    <>
      <Select id={id} labelId={labelId} choices={list.map((c) => ({ value: c.id, label: `${c.name} · ${c.prefix}` }))} value={current?.id ?? null}
        placeholder="Can't tell which" fill={bare} disabled={working || busy}
        onPick={(value) => {
          const card = list.find((c) => c.id === value);
          if (card && card !== current) pick(card.id, card.name);
        }} />
      {!bare && <small id={`${id}-note`}>{SWITCH_NOTE}</small>}
    </>
  );
}
