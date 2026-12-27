// What the core answers to the other groups of Settings: the phone, the PIN, the backups, the sim's tablet, the reset. All of it is invented.
import type { BackupView, NotifySim, PhoneView, PinSettings, ResetOutline, ResetView, TabletView } from '../answer.ts';

export interface Others { phone: PhoneView; pin: PinSettings; backup: BackupView; tablet: TabletView; reset: ResetView; notify: NotifySim }

export const phoneOff: PhoneView = {
  on: false, listening: false, pinSet: false, here: 'pc', port: 48800, addresses: [{ address: '192.168.0.20', name: 'Wi-Fi', preferred: true }], address: null, url: null, firewall: null, fix: null, devices: 0, problem: null, cantTell: false,
};
export const phoneOn = (more: Partial<PhoneView> = {}): PhoneView => ({ ...phoneOff, on: true, listening: true, pinSet: true, address: '192.168.0.20', url: 'http://192.168.0.20:48800', firewall: 'open', devices: 2, ...more });
export const FIX = 'netsh advfirewall firewall add rule name="wayPoint" dir=in action=allow protocol=TCP localport=48800';
const outline = (kind: ResetOutline['kind']): ResetOutline => ({
  kind, goes: ['Your settings, the app list, flows and switches'], stays: kind === 'settings' ? ['The logbook and its backups, recorded flights and debriefs'] : [], untouched: ['Bookings and flight plans: nothing is cancelled'],
});
export const resetNow = (allowed = true): ResetView => ({
  allowed, reason: allowed ? null : 'Reset is off during a flight. Finish it, or end it on Fly, under More.', settings: outline('settings'), everything: outline('everything'), eraseWord: 'erase',
});
export const backupNow = (more: Partial<BackupView> = {}): BackupView => ({ on: true, state: 'idle', last: '2026-01-02T10:00:00Z', kept: 5, upgrade: false, notice: null, ...more });
export const others = (more: Partial<Others> = {}): Others => ({ phone: phoneOff, pin: { pinSet: false, lockAfterMinutes: 15 }, backup: backupNow(), tablet: { state: 'off', wanted: false, unsure: false }, reset: resetNow(), notify: { state: 'add' }, ...more });
