// A group of the Settings page: a word and its rows. Each registers itself with a file in groups/ and is found by it.
import type { ComponentType } from 'react';
import type { PageProps } from '../registry.ts';
import type { Held } from './useHeld.ts';

/** What every group gets: the page's own props, and the setup and the plugins as they were read last. */
export interface GroupProps { page: PageProps; held: Held }
/** `order`: its place on the page. Look 10, Window 20, Notifications 30, Accounts 40, Plugins 50, Phone and tablet 60, wayPoint 70. */
export interface SettingsGroup { id: string; order: number; draw: ComponentType<GroupProps> }

export const groups: readonly SettingsGroup[] = Object.values(import.meta.glob<{ default: SettingsGroup }>('./groups/*.ts', { eager: true })).map((f) => f.default).sort((a, b) => a.order - b.order);
/** The other groups are not built yet: then the page leads to today's as well. */
export const whole = groups.length >= 7;
