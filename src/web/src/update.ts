// What the prompt, the header and Settings › About say about a newer wayPoint.
import type { UpdateView } from './state.ts';
import { BUILD, REPO, VERSION } from './version.ts';

/** Never taken from what was read. */
export const DOWNLOAD = `${REPO}/releases/latest`;

const bySetup = 'Run Setup.exe from the download page. If it says wayPoint is already installed, choose Repair. Your settings and flights stay.';

export function updateWords(u: UpdateView): { title: string; body: string } {
  return {
    title: u.newBuild ? `A newer build of wayPoint ${u.version} is out: build ${u.build}` : `wayPoint ${u.version} is out`,
    body: [u.failed && 'It could not be put in from here.', `You have ${u.newBuild ? `build ${BUILD}` : VERSION}.`, !u.inApp && bySetup].filter(Boolean).join(' '),
  };
}

/** What the header's place line adds; null when there is nothing to say or Later was pressed. */
export const updateLine = (u: UpdateView | undefined) =>
  u?.state === 'ready' ? `Version ${u.version} is ready`
    : u?.state === 'newer' && u.prompt ? u.newBuild ? `Build ${u.build} is out` : `wayPoint ${u.version} is out` : null;
