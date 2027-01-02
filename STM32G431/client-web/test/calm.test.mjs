// Live numbers made readable: `node client-web/test/calm.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { Calm } from "../page/calm.ts";

let passed = 0;
const test = (name, f) => { f(); passed++; console.log("ok  " + name); };

const calm = () => new Calm((_, v) => Math.abs(v) * 0.005);

test("the mean of what came, and noise does not change it", () => {
    const c = calm();
    for (const v of [0.394, 0.398, 0.396]) c.add([v, undefined]);
    const [first, none] = c.take();
    assert.ok(Math.abs(first - 0.396) < 1e-9);
    assert.equal(none, undefined);
    c.add([0.3971]);
    assert.equal(c.take()[0], first); // 0.3 % off: the same number stands
    c.add([0.402]);
    assert.equal(c.take()[0], 0.402);
});

test("a jump is not mixed with what came before it", () => {
    const c = calm();
    c.add([1000]);
    c.add([1001]);
    c.add([5000]);
    c.add([5002]);
    assert.equal(c.take()[0], 5001);
});

test("a number missed now and then stays, one that stops coming goes", () => {
    const c = calm();
    c.add([50]);
    c.add([undefined]);
    assert.equal(c.take()[0], 50);
    c.add([undefined]);
    assert.equal(c.take()[0], undefined);
});

console.log(`${passed} passed`);
