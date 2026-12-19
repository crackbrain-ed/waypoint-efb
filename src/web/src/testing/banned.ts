// The frames' example data. It lives in the frames and nowhere else: the sources, the fixtures and the rendered
// page are all checked against this one list.
export const banned = new RegExp([
  String.raw`\bDNV ?\d*\b`, 'LBSF', 'EDDF', 'EDDK', 'LOWW', 'LGAV', 'XA-?DNA',
  'Danube', 'Vasil Levski', 'Sofia', 'Frankfurt', 'Cologne', 'Athens', 'Vienna',
  String.raw`\bA320\b`, 'Fenix', 'INIT REQUEST',
  'NISVA', 'ARSIN', 'KEROP', 'VAGEN', 'EMPAX', 'SPESA', 'REDGO',
  String.raw`[Rr]unway (27|09|25[LCR])\b`, String.raw`\bFL3[68]0 `,
  String.raw`(19:4[02]|19:5[25]|20:1[46]|21:3[56]|22:0[1-5]|22:1[13]|19:1[23])Z`,
  '8,400', '66,240', '1,742', '96 of 162', String.raw`\b1021\b`, '1234567',
].join('|'));
