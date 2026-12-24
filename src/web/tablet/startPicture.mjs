/** index.html without the start picture: its two tags in the head and its markup, each between its two comments. */
export function withoutStartPicture(html) {
  const left = html.replace(/[ \t]*<!-- start picture -->[^]*?<!-- \/start picture -->\r?\n/g, '');
  if (/start[ -]picture|start\.(?:css|js)|id="start"/.test(left) || left === html) throw new Error('index.html: the start picture no longer stands between its comments');
  return left;
}
