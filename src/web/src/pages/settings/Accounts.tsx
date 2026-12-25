// Accounts: who the pilot is at each service.
import { accountRows } from '../../stage/accounts.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import type { GroupProps } from './group.ts';
import { useRows } from './useRows.tsx';

export function Accounts(props: GroupProps) {
  const { told, draw, asked } = useRows(props, 'accounts');
  if (!told) return null;
  return <div data-v="acct.rows"><RowGroup title="Accounts">{draw(accountRows(told))}</RowGroup>{asked}</div>;
}
