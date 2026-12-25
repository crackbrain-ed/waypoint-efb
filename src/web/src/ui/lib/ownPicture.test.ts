import assert from 'node:assert/strict';
import { test } from 'node:test';
import { ownPicture } from './ownPicture.ts';

test('risk 4: a picture comes from wayPoint, or is held by the page already', () => {
  const held = '3f2504e0-4f89-41d3-9a0c-0305e82c3301';
  for (const src of ['/assets/dusk-city-Ab12.svg', '/api/wallpapers/a1/thumb', `blob:http://127.0.0.1:48800/${held}`, 'data:image/jpeg;base64,/9j/4AAQ==', "data:image/svg+xml,%3csvg%20xmlns='x'%3e", 'data:image/svg+xml;charset=utf-8,%3Csvg%3E'])
    assert.equal(ownPicture(src), true, src);
  for (const src of ['https://example.test/a.png', 'http://example.test/a.png', '//example.test/a.png', '/\\example.test/a.png', '/\t/example.test/a.png', '\\\\example.test\\a.png', 'javascript:alert(1)', 'file:///C:/a.jpg', 'C:\\a.jpg', 'a.jpg', ' /a.jpg',
    'blob:http://example.test/1', `blob:https://example.test/x/${held}`, `blob:null/${held}`, 'data:text/html,<b>', 'data:image/png;base64,AA', 'data:image/svg+xml,<svg>', 'data:image/svg+xml', '', null, undefined, 7, ['/a']])
    assert.equal(ownPicture(src), false, String(src));
});
