/** A kind of text by section 3 of wording.md: its name there, its pattern in one line with the fixed words between backticks, and the texts it calls good. */
export interface Kind { id: string; name: string; pattern: string; good: string[] }

/** The kinds in the order of the guide. What stands behind "Not:" is no good text. */
export const kindsOf = (guide: string): Kind[] => guide.replaceAll('\r', '').split('## 3.')[1].split('\n## ')[0].split(/\n(?=- \*\*)/).flatMap((block) => {
  const [, name, id, pattern] = /^- \*\*(.+?)\*\* `(\w+)`: (.*)/.exec(block) ?? [], good = /- Good:(.*?)(\*\*Not:\*\*|$)/m.exec(block)?.[1] ?? '';
  return id ? [{ id, name, pattern, good: [...good.matchAll(/"([^"]+)"/g)].map((m) => m[1]) }] : [];
});
