import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close } from '../../testing/dom.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { logbookViews } from '../../testing/logbookViews.ts';
after(close);
for (const [name, view] of Object.entries(logbookViews)) test(name, async () => {
  const { page, main, end } = await openLogbook(view());
  console.log(name, main().slice(0, 1500));
  end();
});
