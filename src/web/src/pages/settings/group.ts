// A group of the Settings page: a word and its rows. Each registers itself with a file in groups/ and is found by it.
import type { ComponentType } from 'react';
import type { PageProps } from '../registry.ts';
import type { Held } from './useHeld.ts';

/** Every group of the page, in its order. */
export const GROUPS = ['look', 'window', 'notifications', 'accounts', 'plugins', 'phone', 'logbook', 'waypoint'] as const;
export type GroupId = (typeof GROUPS)[number];
/** What every group gets: the page's own props, and the setup and the plugins as they were read last. */
export interface GroupProps { page: PageProps; held: Held }
export interface SettingsGroup { id: GroupId; draw: ComponentType<GroupProps> }

export const groups: readonly SettingsGroup[] = Object.values(import.meta.glob<{ default: SettingsGroup }>('./groups/*.ts', { eager: true })).map((f) => f.default).sort((a, b) => GROUPS.indexOf(a.id) - GROUPS.indexOf(b.id));
