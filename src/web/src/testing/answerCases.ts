// The views of a question's page, for its tests, its scene and the run against the program.
import { answer, type AnswerCase } from './answerViews.ts';
import { askedOf, group, jumping, twoTypes, yes } from './choiceViews.ts';
import { latest, odd } from './homeViews.ts';

const type = 'XTWN';
const airports = () => ([['XEXA', 73, 49], ['XEXD', 28, 17], ['XEXB', 17, 14], ['XEXE', 14, 13], ['XEXC', 11, 9], [null, 36, 28]] as const).map(([id, of, stable]) => group(id, of, yes(stable, of), { type, by: 'to', range: 'all', stable: true }));
const winds = () => { const at = { type, by: 'wind' as const, range: '50' as const }; return [group('0', 29, jumping(29, 1.08, 1.41), at), group('1', 12, jumping(11, 1.12, 1.62), at), group('2', 7, jumping(7, 1.15, 1.48), at)]; };
/** More airframes than stand there at first, some with one flight, one still to come. */
const airframes = () => Array.from({ length: 12 }, (_, i) => { const n = [31, 1, 12, 2, 24, 8, 1, 17, 3, 5, 9, 1][i]; return group(`XX-AA${'ABCDEFGHIJKL'[i]}`, n, jumping(i === 7 ? n - 4 : n, -6, 14), { type, by: 'reg', range: 'all', toGo: i === 7 ? 4 : 0 }); });

export const answerCases = {
  answer: () => ({ insights: latest(), id: 'landing', page: 'there' }),
  long: () => ({ insights: odd(), id: 'plan', page: 'there' }),
  /** Every approach by the airport, as many as there are, with a second type to choose. */
  split: () => ({
    insights: twoTypes(latest()), id: 'stable', page: 'there', sub: { range: 'all', split: 'to' }, asked: askedOf('stable', type, 179, 'all', 'to', airports()),
    answer: answer('stable', { type, count: 179, of: 179, values: { stable: 130, out: [], notAt500: 19, known500: 179, goneAround: 11, knownGoAround: 179 } }),
  }),
  ticks: () => ({ insights: latest(), id: 'landing', page: 'there', sub: { range: '50', split: 'wind' }, asked: askedOf('landing', type, 179, '50', 'wind', winds(), {}, { cantTell: 1, toCome: 1 }), answer: answer('landing', { type, count: 49, of: 50, values: { g: 1.25, word: null } }) }),
  airframes: () => ({ insights: latest(), id: 'descent', page: 'there', sub: { range: 'all', split: 'reg' }, asked: askedOf('descent', type, 114, 'all', 'reg', airframes()), answer: answer('descent', { type, count: 114, of: 114, values: { minutes: null, within: 51, late: 40, early: 23, level: { value: 5, count: 114, of: 114, toGo: 0 } } }) }),
  unknown: () => ({ insights: latest(), id: 'landing', page: 'unknown', sub: { range: '51' } }),
  reading: () => ({ insights: latest(), id: 'landing', page: 'reading' }),
  unread: () => ({ insights: latest(), id: 'landing', page: { refused: "wayPoint can't read your flights file." } }),
} satisfies Record<string, () => AnswerCase>;
