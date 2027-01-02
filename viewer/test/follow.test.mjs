// The screen follows the keys of an instrument: `node viewer/test/follow.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { Follow, channelTo, overlaid, placeOfRange, timeTo, triggerTo } from "../core/follow.ts";

const told = [];
const follow = new Follow(t => told.push(t));
const time = v => follow.has("timeDiv", v, t => timeTo(t, { timeDiv: v }));
const volts = v => follow.has("volts", v, t => channelTo(t, 0, { voltsDiv: v }));
const settled = () => new Promise(done => setTimeout(done, 400));

time(3);                       // before the panel of the page was sent: what the instrument had is not taken
await settled();
assert.deepEqual(told, []);

follow.sent("timeDiv", 13);
follow.sent("volts", 5);
time(13); volts(5);            // the instrument tells what it was sent
await settled();
assert.deepEqual(told, []);

follow.sent("timeDiv", 12);    // two turns of a knob, their reports come in turn: the older one turns nothing back
follow.sent("timeDiv", 11);
time(12); time(11);
await settled();
assert.deepEqual(told, []);

time(10); volts(6);            // the keys of the instrument: one report to the screen, once they have stopped
time(9);
await settled();
assert.deepEqual(told, [{ time: { timeDiv: 9 }, channels: [{ voltsDiv: 6 }] }]);

told.length = 0;
time(9);                       // what was taken is known from now on
await settled();
assert.deepEqual(told, []);

time(8);
follow.sent("timeDiv", 7);     // the knob of the page was turned after the report: the page is the later
await settled();
assert.deepEqual(told, []);

const rangeAt = place => [1, 1, 2, 3, 3, 3][place];
assert.equal(placeOfRange(6, 5, 1, rangeAt), 1);
assert.equal(placeOfRange(6, 4, 3, rangeAt), 4);
assert.equal(placeOfRange(6, 0, 7, rangeAt), undefined);

// the trigger level is a code of the instrument: its volts are of the scale told with it
let unit = 1;
const levels = [];
const panel = new Follow(t => levels.push(t.trigger?.level), (t, code) => triggerTo(t, { level: code * unit }));
const scale = v => panel.has("volts", v, t => { unit = v; channelTo(t, 0, { voltsDiv: v }); });
const level = v => panel.has("level", v, t => triggerTo(t, { level: v * unit }));
panel.sent("volts", 1);
panel.sent("level", 10);
scale(2);                      // the scale alone: the same code means other volts
await settled();
assert.deepEqual(levels, [20]);
levels.length = 0;
level(30); scale(3);           // told level first: it is still counted of the new scale
await settled();
assert.deepEqual(levels, [90]);

const s = { level: 1, digital: true, channel: [{ voltsDiv: 1, offset: 4 }] };
const now = overlaid(s, { trigger: { digital: false }, channels: [{ voltsDiv: 2 }] });
assert.deepEqual(now, { level: 1, digital: false, channel: [{ voltsDiv: 2, offset: 4 }] });
assert.equal(s.channel[0].voltsDiv, 1);

console.log("follow: ok");
