// The viewer's port takes the link the first byte names. `node common/typescript/test/port.test.mjs` ( Node 23 or newer ).
import assert from "node:assert/strict";
import { port } from "../core/port.ts";

class A { id = 1; got = []; }
class B { id = 2; got = []; }

let link, unknown = [];
const run = () => port([A, B], found => { link = found; return bytes => found.got.push([...bytes]); }, id => unknown.push(id));

let take = run();
take(Uint8Array.of());                                       // an empty packet names nothing
assert.equal(link, undefined);
take(Uint8Array.of(2));
assert.ok(link instanceof B);
assert.deepEqual(link.got, []);
take(Uint8Array.of(2, 5));                                   // the byte of the link only once
assert.deepEqual(link.got, [[2, 5]]);

take = run();                                                // a new session, packs right behind the byte
take(Uint8Array.of(1, 9, 8));
assert.ok(link instanceof A);
assert.deepEqual(link.got, [[9, 8]]);

link = undefined;
take = run();
take(Uint8Array.of(7, 1));                                   // an instrument the viewer has no link for
take(Uint8Array.of(1));
assert.equal(link, undefined);
assert.deepEqual(unknown, [7]);
console.log("passed");
