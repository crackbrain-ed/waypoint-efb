// What no picture of the website may show, by the words on the page: a name in the greeting, or a path of this PC. The greeting without a name is "Hi, where".
export function saidWrong(text) {
  const wrong = [];
  if (/\bHi [^,\n]+,/.test(text)) wrong.push('a name in the greeting');
  if (/\b[a-z]:[\\/]|\\\\\w|[\\/](Users|home)[\\/]/i.test(text)) wrong.push('a path of this PC');
  return wrong;
}
