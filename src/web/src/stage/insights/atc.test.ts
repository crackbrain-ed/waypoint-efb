// Where ATC was online, in words: online is never a contact, and not known is never none seen.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { atcCases, along, caseOf, POSITIONS } from '../../testing/atcViews.ts';
import { close, source } from '../../testing/dom.ts';
import { latest } from '../../testing/homeViews.ts';

after(close);
const { atcDrawn, lanes, positions } = await source('/src/stage/insights/atc.ts') as typeof import('./atc.ts');
const { pageOf } = await source('/src/stage/insights/answers.ts') as typeof import('./answers.ts');
const drawn = ({ insights, given }: ReturnType<typeof caseOf>) => atcDrawn(given.page!, insights);

test('risk 1: online is never said as a contact, and the measure says that it can\'t tell', () => {
  for (const [name, make] of Object.entries(atcCases)) {
    const one = make(), { question, title, how } = pageOf('atc', one.insights);
    assert.doesNotMatch(JSON.stringify([question, title, drawn(one), lanes, positions]), /spoke|speak|talk|contact|called|heard|help|controlled|handled|worked|in touch|with you/i, name);
    assert.match(how.measure.method, /That you were in it is only likely: the airspaces have no heights here\./);
    assert.match(how.measure.method, /Whether you spoke to it, wayPoint can't tell\./);
  }
});

test('E8.2: each flight is one line from take-off to landing, and what is not known stands apart from none seen', () => {
  const view = latest(), page = drawn(caseOf(view, [along(view, 1, [['unknown', 20]]), along(view, 0, [['online', 10], ['noneSeen', 20], ['unknown', 10]])], POSITIONS));
  assert.deepEqual(page.lanes.map((l) => [l.name, l.cells]), [['10 Jan, XEXB to XEXA', ['10 min', '20 min', '10 min']], ['2 Jan, XEXA to XEXC', ['0 min', '0 min', '20 min']]]);
  assert.deepEqual(page.lanes[0].spans, [{ state: 'online', from: 0, to: 0.25 }, { state: 'noneSeen', from: 0.25, to: 0.75 }, { state: 'unknown', from: 0.75, to: 1 }]);
  const none = (parts: Parameters<typeof along>[2]) => drawn(caseOf(view, [along(view, 0, parts)], [])).last!.none;
  assert.deepEqual([none([['noneSeen', 9]]), none([['noneSeen', 9], ['unknown', 1]]), none([['unknown', 9]])], ['None online on this flight.', 'None online in the part of the flight that is known.', 'Not known for this flight.']);
});

test('the positions are those of the newest flight that kept them, by the name of the place and its callsign alone', () => {
  const { last } = drawn(atcCases.atc());
  assert.deepEqual([last!.title, last!.rows.map((r) => [r.name, r.beside])], ['Last flight', [['XEXB Tower', 'XEXB_TWR'], ['XEXB Approach', 'XEXB_APP'], ['Example Control', 'XEXX_CTR'], ['XEXA Approach', 'XEXA_APP'], ['XEXA_TWR', undefined]]]);
  assert.equal(drawn(atcCases['atc none seen']()).last!.title, '2 Jan, XEXA to XEXC');
});
