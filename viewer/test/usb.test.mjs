// The line over WebUSB with a make-believe device in place of the browser's: bytes reach the program, reads wait several
// at once, a stalled pipe is told. `node client-web/test/usb.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import { known } from "../core/usb.web.ts";

const VENDOR = 0x1209, PRODUCT = 0x0006, IDS = [{ vendorId: VENDOR, productId: PRODUCT }];

const tick = () => new Promise(r => setTimeout(r, 0));

/** What the line asks of a USBDevice: reads wait until `give` answers the oldest of them. */
function fake() {
    const waiting = [], sent = [], asked = [], halted = [];
    const device = {
        vendorId: VENDOR, productId: PRODUCT, serialNumber: "1", configuration: {},
        open: async () => { }, close: async () => { }, selectConfiguration: async () => { }, claimInterface: async () => { },
        clearHalt: async (direction, endpoint) => { halted.push([direction, endpoint]); },
        controlTransferOut: async setup => { asked.push([setup.request, setup.value, waiting.length]); },
        transferIn: () => new Promise(resolve => waiting.push(resolve)),
        transferOut: async (_, data) => { sent.push([...data]); },
    };
    const give = (bytes, status = "ok") => waiting.shift()({ status, data: new DataView(Uint8Array.from(bytes).buffer) });
    return { device, waiting, sent, asked, halted, give };
}

const stand = fake();
Object.defineProperty(globalThis, "navigator", { value: { usb: { getDevices: async () => [stand.device] } }, configurable: true });

const got = [], failures = [];
const line = await (await known(IDS)).open(bytes => got.push([...bytes]), why => failures.push(why));
await tick();
assert.deepEqual(failures, [], "the line lives after it was opened");
assert.equal(stand.waiting.length, 8, "reads wait several at once");
assert.deepEqual(stand.asked.at(-1), [1, 1, 0], "the session is opened before the first read is asked: a read that waits earlier takes what the last session left");

for (let i = 0; i < 20; i++) { stand.give([i, i + 1, i + 2]); await tick(); }
assert.deepEqual(failures, []);
assert.equal(got.length, 20, "every read reaches the program");
assert.deepEqual(got[19], [19, 20, 21]);
assert.equal(stand.waiting.length, 8, "a read that ended is asked anew");

line.send(Uint8Array.of(7, 8));
await tick();
assert.deepEqual(stand.sent, [[7, 8]]);

stand.give([], "stall");
await tick();
assert.deepEqual(stand.halted, [["in", 1]]);
assert.equal(failures.length, 1, "a stalled pipe is told once");
await line.close();
console.log("passed");
