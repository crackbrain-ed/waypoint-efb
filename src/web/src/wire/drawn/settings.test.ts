import { after } from 'node:test';
import { close } from '../../testing/dom.ts';
import { part } from '../../testing/drawnPart.ts';

after(close);
await part('settings', ['settings', 'settingsAll']);
