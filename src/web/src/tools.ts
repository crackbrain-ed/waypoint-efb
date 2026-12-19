// How the tools wayPoint knows are drawn: one table for every screen.
export interface Tool { id: string; name: string; icon: string; tint: string; benefit: string; flows: string }

export const tools: Tool[] = [
  { id: 'msfs2024', name: 'MSFS 2024', icon: 'sim', tint: 'slate', benefit: 'Position, stages and the recording of your flight.', flows: 'Every scenario' },
  { id: 'gsx', name: 'GSX', icon: 'truck', tint: 'sand', benefit: 'Boarding, refuel and pushback progress.', flows: 'SimBrief, VATSIM and vAMSYS scenarios' },
  { id: 'any2gsx', name: 'Any2GSX', icon: 'fuel', tint: 'copper', benefit: 'The loading phase, and which plan it holds.', flows: 'SimBrief, VATSIM and vAMSYS scenarios' },
  { id: 'activeSky', name: 'Active Sky', icon: 'cloud', tint: 'cyan', benefit: 'Started for you before MSFS, so the weather is ready.', flows: 'Every scenario' },
  { id: 'vpilot', name: 'vPilot', icon: 'headset', tint: 'indigo', benefit: 'Started for you after MSFS is ready.', flows: 'SimBrief and VATSIM, vAMSYS online on VATSIM' },
  { id: 'pegasus', name: 'vAMSYS Pegasus', icon: 'pulse', tint: 'rose', benefit: 'Started for you after MSFS is ready.', flows: 'Both vAMSYS scenarios' },
  { id: 'simbrief', name: 'SimBrief', icon: 'route', tint: 'olive', benefit: 'The plan and its waypoints, and the prefilled planning page.', flows: 'Every planned scenario, vAMSYS too' },
  { id: 'vamsys', name: 'vAMSYS', icon: 'ticket', tint: 'plum', benefit: 'Your airline\'s booking page.', flows: 'Both vAMSYS scenarios' },
  { id: 'vatsim', name: 'VATSIM', icon: 'globe', tint: 'teal', benefit: 'Filing check, connect check, ATIS, who is online, your squawk.', flows: 'SimBrief and VATSIM, and the online vAMSYS scenario' },
  { id: 'fr24', name: 'Flightradar24', icon: 'plane', tint: 'azure', benefit: 'The real flight on your route, for the debrief.', flows: 'Every scenario' },
  { id: 'myVatsim', name: 'myVATSIM', icon: 'radio-tower', tint: 'teal', benefit: '', flows: '' },
];

/** The icon of an app that has no drawing of its own, by its group in the core's list of known apps. */
const groups: Record<string, string> = {
  weather: 'cloud', online: 'headset', atc: 'radio-tower', traffic: 'plane', airline: 'briefcase', charts: 'map',
  aircraft: 'hangar', controls: 'keyboard', tracking: 'eye', feel: 'gauge', recording: 'record',
};
export const groupIcon = (group: string): string => groups[group] ?? 'app';

/** The run of starting itself: what "Start the rest" is at. */
const starting: Tool = { id: 'starting', name: 'wayPoint', icon: 'flows', tint: 'slate', benefit: '', flows: '' };

export const toolOf = (id: string): Tool =>
  tools.find((t) => t.id === id) ?? (id === starting.id ? starting : null) ?? { id, name: id, icon: 'unknown', tint: 'slate', benefit: '', flows: '' };

export const toolNames = (ids: string[]) => ids.map((id) => toolOf(id).name).join(', ');
