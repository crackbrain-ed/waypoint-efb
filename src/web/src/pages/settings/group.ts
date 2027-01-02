// A section of the Settings page: its name, its sign and its rows. Each registers itself with a file in groups/ and is found by it.
import type { ComponentType } from 'react';
import type { OpenOnArrival } from '../../places.ts';
import { hasAccount } from '../../stage/accounts.ts';
import type { Plugin } from '../../state.ts';
import type { PageProps } from '../registry.ts';
import type { Held } from './useHeld.ts';

/** Every section of the page, in its order and in its group of the list: how wayPoint looks and speaks, what it works with, and what it keeps and is. */
export const LIST = [['look', 'window', 'notifications'], ['accounts', 'plugins', 'phone'], ['logbook', 'waypoint']] as const;
export type GroupId = (typeof LIST)[number][number];
/** What every group gets: the page's own props, and the setup and the plugins as they were read last. */
export interface GroupProps { page: PageProps; held: Held }
export interface SettingsGroup { id: GroupId; name: string; icon: string; draw: ComponentType<GroupProps> }

const files = Object.values(import.meta.glob<{ default: SettingsGroup }>('./groups/*.ts', { eager: true })).map((f) => f.default);
export const groups: readonly (readonly SettingsGroup[])[] = LIST.map((ids) => ids.map((id) => files.find((f) => f.id === id)!));

/** The section somebody is led to for a plugin: its account where it has one, else its row in Plugins. Until the plugins are read it is the one that is likely. */
export const sectionFor = ({ section, plugin, switched }: OpenOnArrival, plugins: readonly Plugin[] | undefined): GroupId => {
  if (section) return section as GroupId;
  const at = plugins?.find((p) => p.id === plugin);
  return !switched && (plugins === undefined || (at && hasAccount(at))) ? 'accounts' : 'plugins';
};
