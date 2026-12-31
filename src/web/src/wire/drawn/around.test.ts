import { after } from 'node:test';
import { close } from '../../testing/dom.ts';
import { part } from '../../testing/drawnPart.ts';

after(close);
await part('around', ['around', 'missing', 'starting', 'first', 'before', 'carried', 'away', 'going', 'ending']);
