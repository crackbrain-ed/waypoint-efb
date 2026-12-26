// A value as text for a script: what a check hands to the page inside an expression.
const CODES = { '<': '\\u003C', '>': '\\u003E', '/': '\\u002F', '\u2028': '\\u2028', '\u2029': '\\u2029' };

/** The value written as JSON in which no character can end the script or a line of it. Read back, it is the same value. */
export const scriptText = (value) => JSON.stringify(value).replace(/[<>/\u2028\u2029]/g, (one) => CODES[one]);
