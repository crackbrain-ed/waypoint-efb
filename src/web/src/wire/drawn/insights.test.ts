import { after } from 'node:test';
import { close } from '../../testing/dom.ts';
import { part } from '../../testing/drawnPart.ts';

after(close);
await part('insights', ['logbook.aircraft', 'logbook.airports', 'logbook.approach', 'logbook.evenings', 'logbook.form', 'logbook.passport', 'logbook.answers']);
