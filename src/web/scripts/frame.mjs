// The tablet's version in a frame of another address, as the sim has it: lets that address in, and looks and presses in the frame.
import { scriptText } from './scriptText.mjs';
import { sleep } from './edge.mjs';

// One process for both, so that a script can look into the frame. For the page they are two addresses all the same.
// The frame's page comes from the script, so Edge takes it for one from outside this PC and would refuse it the live connection: that check of its own is off.
export const FRAMED = ['--disable-site-isolation-trials', '--disable-features=IsolateOrigins,site-per-process,LocalNetworkAccessChecks,LocalNetworkAccessChecksWebSockets'];

/** `url` is the program's address, `outer` the one of the page around the frame. */
export function framed(page, url, outer) {
  let context;
  page.on(({ method, params }) => {
    if (method === 'Runtime.executionContextCreated' && params.context.origin === url.slice(0, -1)) context = params.context.id;
    if (method === 'Runtime.executionContextDestroyed' && params.executionContextId === context) context = undefined;
    // The policy names the sim's pages alone. Here this one address is let in too, and the rest of the policy stays.
    if (method === 'Fetch.requestPaused') void (async () => {
      const { requestId } = params;
      if (params.responseErrorReason) { await page.send('Fetch.failRequest', { requestId, errorReason: params.responseErrorReason }); return; }
      const { body, base64Encoded } = await page.send('Fetch.getResponseBody', { requestId });
      await page.send('Fetch.fulfillRequest', { requestId, responseCode: params.responseStatusCode,
        responseHeaders: params.responseHeaders.map((h) => (/^content-security-policy$/i.test(h.name) ? { ...h, value: h.value.replace('coui:', `coui: ${outer}`) } : h)),
        body: base64Encoded ? body : Buffer.from(body).toString('base64') });
    })().catch((e) => console.log(`the frame's page: ${e.message}`));
  });
  /** What an expression gives in the frame; undefined while there is none. */
  const inside = async (expression) => {
    if (context === undefined) return undefined;
    const r = await page.send('Runtime.evaluate', { expression, contextId: context, awaitPromise: true, returnByValue: true });
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
    return r.result.value;
  };
  const until = async (expression, what, ms = 15000) => {
    for (let t = 0; t < ms; t += 100) { if (await inside(expression).catch(() => false)) return; await sleep(100); }
    throw new Error(`timed out: ${what}; the frame shows "${await inside('document.body.innerText').catch((e) => e.message)}"`);
  };
  /** A press of the mouse in the middle of what this expression finds. */
  const tap = async (find, what = find) => {
    const at = await inside(`(() => { const e = ${find}; if (!e) return null; e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()`);
    if (!at) throw new Error(`not there: ${what}`);
    const [left, top] = await page.evaluate(`(({ left, top }) => [left, top])(document.querySelector('iframe').getBoundingClientRect())`);
    for (const type of ['mousePressed', 'mouseReleased']) await page.send('Input.dispatchMouseEvent', { type, x: left + at[0], y: top + at[1], button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 });
  };
  /** The same on the button with these words. */
  const press = (words) => tap(`[...document.querySelectorAll('button')].find((e) => (e.textContent.trim() === ${scriptText(words)} || e.getAttribute('aria-label') === ${scriptText(words)}) && !e.disabled)`, `the button ${words}`);
  const letIn = () => page.send('Fetch.enable', { patterns: [`${url}tablet/`, `${url}tablet/\\?*`].map((urlPattern) => ({ urlPattern, requestStage: 'Response' })) });
  return { inside, until, tap, press, letIn };
}
