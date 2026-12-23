// The one place of the new pages that gives a product's name. It asks nothing: it reads the catalogue the page holds (tools.ts). Until
// that is there, and for a role nobody fills, a sentence has the plain word for the job, never an id and never an empty place.
import { calledOf as called, knownTool, roleOf, withRole, type Role } from '../tools.ts';

/** The word for the job. It stands inside a sentence, so it begins small. */
export const plain: Record<Role, string> = {
  airline: "your airline's site", planner: 'the planner', network: 'the network', client: "the network's client", tracker: 'the tracker',
  handling: 'the ground handling', loading: 'the loading app', weather: 'the weather app', realFlights: 'the real flights',
};

/** For one the catalogue does not know: its job where that is told, else an app. */
const unknown = (id: string): string => plain[roleOf(id)!] ?? 'an app';

/** The name of a plugin or a tool, by its id. */
export const nameOf = (id: string): string => knownTool(id)?.name ?? unknown(id);

/** What a sentence calls it: shorter than its name where the catalogue says so. */
export const calledOf = (id: string): string => (knownTool(id) ? called(id) : unknown(id));

/** What a sentence calls the one with this job. */
export function calledFor(role: Role): string {
  const id = withRole(role);
  return roleOf(id) === role && knownTool(id) ? called(id) : plain[role];
}

/** Fills the jobs of a sentence with their names: "Signed out of {airline}." A sentence begins with a capital, a name stays as it is. */
export function say(sentence: string): string {
  const filled = sentence.replace(/\{(\w+)\}/g, (whole, role: string) => (Object.hasOwn(plain, role) ? calledFor(role as Role) : whole));
  return sentence.startsWith('{') && Object.values(plain).some((word) => filled.startsWith(word)) ? filled[0].toUpperCase() + filled.slice(1) : filled;
}
