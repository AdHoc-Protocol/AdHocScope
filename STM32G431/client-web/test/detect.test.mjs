// What runs on several lines, told by the lines themselves: signals made here, and lines that have nothing to do with
// each other, of which nothing must be told: `node client-web/test/detect.test.mjs` ( esbuild, as client-web/build.mjs takes it ).

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib", "main.js")).href : "esbuild");
const root = path.dirname(fileURLToPath(import.meta.url));
const built = await esbuild.build({ entryPoints: [path.join(root, "../page/detect.ts")], bundle: true, format: "esm", write: false, logLevel: "warning" });
const { detect, bond, tracks } = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].contents).toString("base64"));

let seed = 1;
const random = () => (seed = seed * 48271 % 2147483647) / 2147483647;
const msbBits = (v, n) => Array.from({ length: n }, (_, i) => v >> n - 1 - i & 1);
const lsbBits = (v, n) => Array.from({ length: n }, (_, i) => Math.floor(v / 2 ** i) & 1);

/** Lines in time: `level` is all of them at once, a line a bit. */
class Bus {
    level = 0;
    end = 0;
    samples = [];
    constructor(rate, idle = 0) { this.rate = rate; this.level = idle; }
    set(line, v) { this.level = v ? this.level | 1 << line : this.level & ~(1 << line); return this; }
    wait(seconds) { this.end += seconds * this.rate; while (this.samples.length < this.end) this.samples.push(this.level); return this; }
    serial(line, byte, baud) {
        for (const v of [0, ...lsbBits(byte, 8), 1]) this.set(line, v).wait(1 / baud);
        return this;
    }
}

// ------------------------------------------------------------------------------------------------ the buses

/** I²C on `scl`, `sda`: messages of bytes, the address first. */
function i2c(b, scl, sda, speed, messages) {
    const h = 1 / speed / 2;
    b.set(scl, 1).set(sda, 1).wait(4 * h);
    for (const bytes of messages) {
        b.set(sda, 0).wait(h).set(scl, 0).wait(h / 2);
        for (const v of bytes)
            for (const bit of [...msbBits(v, 8), 0]) b.set(sda, bit).wait(h / 2).set(scl, 1).wait(h).set(scl, 0).wait(h / 2);
        b.set(sda, 0).wait(h).set(scl, 1).wait(h).set(sda, 1).wait(6 * h);
    }
    return b;
}
/** SPI on [ clk, mosi, miso, cs ], -1: no such wire; `bytes`: pairs out and in. */
function spi(b, [clk, mosi, miso, cs], speed, mode, bytes, pause = 4) {
    const h = 1 / speed / 2, idle = mode >> 1, late = mode & 1;
    b.set(clk, idle);
    if (cs >= 0) b.set(cs, 1);
    b.wait(6 * h);
    if (cs >= 0) b.set(cs, 0).wait(2 * h);
    for (const [out, back] of bytes) {
        for (let k = 7; k >= 0; k--) {
            if (late) b.set(clk, 1 - idle);
            b.set(mosi, out >> k & 1);
            if (miso >= 0) b.set(miso, back >> k & 1);
            b.wait(h).set(clk, late ? idle : 1 - idle).wait(h);
            if (!late) b.set(clk, idle);
        }
        b.wait(pause * h);
    }
    if (cs >= 0) b.set(cs, 1);
    return b.wait(8 * h);
}
function i2s(b, [sck, ws, sd], speed, width, samples) {
    const h = 1 / speed / 2, bits = samples.flatMap((v, n) => msbBits(v & 2 ** width - 1, width).map(x => [n & 1, x]));
    bits.forEach(([, v], i) => b.set(sck, 0).set(ws, bits[i + 1]?.[0] ?? 0).set(sd, v).wait(h).set(sck, 1).wait(h));
    return b;
}
function swd(b, clk, io, speed, transfers) {
    const h = 1 / speed / 2;
    const put = bits => { for (const v of bits) b.set(clk, 0).set(io, v).wait(h).set(clk, 1).wait(h); };
    const parity = v => lsbBits(v, 32).reduce((s, x) => s ^ x);
    put([...Array(56).fill(1), 0, 0]);
    for (const [ap, rnw, a, value] of transfers) {
        const head = [ap, rnw, a & 1, a >> 1];
        put([1, ...head, head.reduce((s, x) => s ^ x), 0, 1, 0, 1, 0, 0]);
        put([...rnw ? [] : [0], ...lsbBits(value, 32), parity(value), ...rnw ? [0] : [], 0, 0, 0]);
    }
    return b.set(clk, 0).wait(20 * h);
}
function ps2(b, clk, data, bytes) {
    b.set(clk, 1).set(data, 1);
    for (const v of bytes) {
        b.wait(300e-6);
        const parity = lsbBits(v, 8).reduce((s, x) => s ^ x, 1);
        for (const x of [0, ...lsbBits(v, 8), parity, 1]) b.set(data, x).wait(20e-6).set(clk, 0).wait(40e-6).set(clk, 1).wait(20e-6);
    }
    return b.wait(300e-6);
}
function crc5(value, bits) {
    let c = 0x1F;
    for (let i = 0; i < bits; i++) { const top = (c ^ value >> i) & 1; c >>>= 1; if (top) c ^= 0x14; }
    return c ^ 0x1F;
}
function crc16(bytes) {
    let c = 0xFFFF;
    for (const v of bytes) { c ^= v; for (let i = 0; i < 8; i++) c = c & 1 ? c >>> 1 ^ 0xA001 : c >>> 1; }
    return c ^ 0xFFFF;
}
/** USB at low speed on `dp`, `dm`. */
function usb(b, dp, dm, packets) {
    const bit = 1 / 1.5e6, state = s => b.set(dp, s === "K").set(dm, s === "J");
    state("J"); b.wait(8 * bit);
    for (const bytes of packets) {
        let level = "J", ones = 0;
        for (const v of [...lsbBits(0x80, 8), ...bytes.flatMap(x => lsbBits(x, 8))]) {
            if (!v) level = level === "J" ? "K" : "J";
            state(level); b.wait(bit);
            ones = v ? ones + 1 : 0;
            if (ones === 6) { level = level === "J" ? "K" : "J"; state(level); b.wait(bit); ones = 0; }
        }
        state("0"); b.wait(2 * bit); state("J"); b.wait(10 * bit);
    }
    return b;
}
const token = (pid, addr, ep) => { const v = addr | ep << 7, sum = v | crc5(v, 11) << 11; return [pid, sum & 0xFF, sum >> 8]; };
const data = (pid, bytes) => { const c = crc16(bytes); return [pid, ...bytes, c & 0xFF, c >> 8]; };

// ------------------------------------------------------------------------------------------------ told

let passed = 0;
function tells(name, bus, want) {
    const x = Uint8Array.from(bus.samples), got = detect(tracks(x, 8), x.length, bus.rate);
    assert.deepEqual(got.map(f => [f.id, ...f.pins]), want, name);
    passed++;
    return got;
}
/** The same bus on any of the lines. */
const lines = () => { const free = [0, 1, 2, 3, 4, 5, 6, 7]; return () => free.splice(random() * free.length | 0, 1)[0]; };

for (let n = 0; n < 40; n++) { // I²C: any lines, any speed the rate allows, one message and several
    const take = lines(), scl = take(), sda = take(), speed = [100e3, 400e3, 50e3][n % 3], rate = [4e6, 6e6, 2e6][n / 3 % 3 | 0];
    const messages = Array.from({ length: 1 + n % 3 }, () => [0x78, ...Array.from({ length: 1 + (random() * 4 | 0) }, () => random() * 256 | 0)]);
    tells(`I²C ${n}`, i2c(new Bus(rate), scl, sda, speed, messages), [["i2c", scl, sda]]);
}
{ // I²C: an address alone, repeated start, a message that goes on past the capture
    tells("I²C address", i2c(new Bus(4e6), 0, 1, 100e3, [[0x78]]), [["i2c", 0, 1]]);
    const long = i2c(new Bus(4e6), 3, 5, 400e3, [[0x78, ...Array.from({ length: 40 }, (_, i) => i * 37 & 255)]]);
    long.samples.length = long.samples.length * 0.6 | 0;
    tells("I²C long", long, [["i2c", 3, 5]]);
}
for (let n = 0; n < 48; n++) { // SPI: the four modes, with and without select and MISO
    const take = lines(), mode = n & 3, withCs = !(n & 4), withMiso = !(n & 8);
    const clk = take(), mosi = take(), miso = withMiso ? take() : -1, cs = withCs ? take() : -1;
    const bytes = Array.from({ length: 3 + n % 4 }, () => [random() * 256 | 0, random() * 256 | 0]);
    const data = withMiso && miso < mosi ? [miso, mosi] : [mosi, miso];
    const got = tells(`SPI ${n} mode ${mode}`, spi(new Bus(4e6), [clk, mosi, miso, cs], [125e3, 500e3, 1e6][n % 3], mode, bytes), [["spi", clk, ...data, cs]]);
    assert.equal(got[0].options.mode, mode, `SPI ${n}`);
}
tells("SPI without a pause between the bytes", spi(new Bus(4e6), [2, 3, 4, 5], 500e3, 0, [[0x9F, 0], [0, 0xEF], [0, 0x40], [0, 0x18]], 0), [["spi", 2, 3, 4, 5]]);
for (const width of [16, 24, 32]) { // I²S
    const b = i2s(new Bus(6e6), [1, 4, 6], 1e6, width, Array.from({ length: 6 }, () => random() * 2 ** width | 0));
    tells(`I²S ${width}`, b, [["i2s", 1, 4, 6]]);
}
tells("SWD", swd(new Bus(4e6), 6, 2, 1e6, [[0, 1, 0, 0x2BA01477], [0, 0, 1, 0x50000000], [0, 1, 1, 0xF0000040]]), [["swd", 6, 2]]);
tells("PS/2", ps2(new Bus(1e6), 4, 0, [0x1C, 0xF0, 0x1C]), [["ps2", 4, 0]]);
tells("USB LS", usb(new Bus(6e6), 7, 2, [token(0x2D, 5, 0), data(0xC3, [0x80, 6, 0, 1, 0, 0, 18, 0]), token(0x69, 5, 0)]), [["usb", 7, 2]]);
{ // two buses at once: each on its own lines
    const a = i2c(new Bus(4e6), 0, 1, 100e3, [[0x78, 0x00, 0xAF]]), b = spi(new Bus(4e6), [4, 5, 6, 7], 500e3, 0, [[0x9F, 0], [0, 0xEF], [0, 0x40]]);
    const x = new Bus(4e6);
    x.samples = Array.from({ length: Math.max(a.samples.length, b.samples.length) }, (_, i) => (a.samples[i] ?? a.samples.at(-1)) | (b.samples[i] ?? b.samples.at(-1)));
    tells("I²C and SPI", x, [["i2c", 0, 1], ["spi", 4, 5, 6, 7]]);
}

{ // SPI beside a serial line and a square wave: their turns that fall into its bytes by chance are not its data
    const own = spi(new Bus(4e6), [4, 5, 6, 7], 125e3, 0, [[0x9F, 0], [0, 0xEF], [0, 0x40], [0, 0x18]]).samples;
    for (let n = 0; n < 300; n++) {
        const x = new Bus(4e6);
        x.samples = Array.from({ length: 16_000 }, (_, i) => {
            const k = (i + n * 97) % 4096, bus = k < own.length ? own[k] : own[0];
            return bus | (Math.floor((i + n * 13) / 417) * 7919 % 5 < 2 ? 1 : 0) | (Math.floor((i + n * 31) / 2000) % 2) << 1;
        });
        tells(`SPI beside others ${n}`, x, [["spi", 4, 5, 6, 7]]);
    }
}

// ------------------------------------------------------------------------------------------------ sixteen lines

/** The lines of the port: sixteen of them, any may hold any wire. */
const port = () => { const free = Array.from({ length: 16 }, (_, i) => i); return () => free.splice(random() * free.length | 0, 1)[0]; };
function tells16(name, samples, rate, want) {
    const x = Uint16Array.from(samples), got = detect(tracks(x, 16), x.length, rate);
    assert.deepEqual(got.map(f => [f.id, ...f.pins]).sort(), [...want].sort(), name);
    passed++;
}
for (let n = 0; n < 40; n++) {
    const take = port(), scl = take(), sda = take(), b = i2c(new Bus(4e6), scl, sda, 100e3, [[0x78, 0x00, random() * 256 | 0]]);
    tells16(`I²C on 16 lines ${n}`, b.samples, b.rate, [["i2c", scl, sda]]);
    const t2 = port(), clk = t2(), mosi = t2(), miso = t2(), cs = t2(), s = spi(new Bus(4e6), [clk, mosi, miso, cs], 500e3, n & 3, [[0x9F, 0], [0, 0xEF], [0, 0x40]]);
    tells16(`SPI on 16 lines ${n}`, s.samples, s.rate, [["spi", clk, Math.min(mosi, miso), Math.max(mosi, miso), cs]]);
}
{ // four buses at once on the sixteen lines
    const parts = [
        i2c(new Bus(4e6), 15, 8, 100e3, [[0x78, 0x00, 0xAF]]), spi(new Bus(4e6), [12, 3, 4, 9], 500e3, 0, [[0x9F, 0], [0, 0xEF], [0, 0x40]]),
        swd(new Bus(4e6), 14, 1, 1e6, [[0, 1, 0, 0x2BA01477], [0, 0, 1, 0x50000000], [0, 1, 1, 0xF0000040]]), i2s(new Bus(4e6), [2, 7, 11], 1e6, 16, [0x1234, 0x8765, 0x0F0F, 0x7001, 0x2222, 0xC3C3]),
    ];
    const length = Math.max(...parts.map(p => p.samples.length));
    const x = Array.from({ length }, (_, i) => parts.reduce((v, p) => v | (p.samples[i] ?? p.samples.at(-1)), 0));
    tells16("four buses", x, 4e6, [["i2c", 15, 8], ["spi", 12, 3, 4, 9], ["swd", 14, 1], ["i2s", 2, 7, 11]]);
}

// ------------------------------------------------------------------------------------------------ silence

/** Lines that have nothing to do with each other. */
function unrelated(kinds, length, rate) {
    const x = new Uint8Array(length);
    kinds.forEach((kind, line) => {
        const bus = new Bus(rate, kind === "uart" ? 1 : 0), seconds = length / rate;
        bus.wait(random() * 50 / rate);
        while (bus.samples.length < length) {
            if (kind === "uart") {
                bus.wait(random() * seconds / 8);
                for (let k = random() * 6 | 0; k >= 0; k--) bus.serial(0, random() * 256 | 0, rate / 17.4);
            } else if (kind === "square") bus.set(0, bus.level ^ 1).wait((19 + line * 6) / rate);
            else if (kind === "slow") bus.set(0, bus.level ^ 1).wait(seconds / (3 + line));
            else if (kind === "burst") { bus.set(0, 0).wait(200 / rate); for (let k = 0; k < 32; k++) bus.set(0, bus.level ^ 1).wait(8 / rate); }
            else if (kind === "noise") bus.set(0, bus.level ^ 1).wait((1 + random() * 60) / rate);
            else bus.wait(seconds);
        }
        for (let i = 0; i < length; i++) if (bus.samples[i] & 1) x[i] |= 1 << line;
    });
    return x;
}
const KINDS = ["uart", "square", "slow", "burst", "noise", "quiet"];
let quiet = 0;
const wrong = [];
for (let n = 0; n < 3000; n++) {
    const kinds = Array.from({ length: 2 + (random() * 7 | 0) }, () => KINDS[random() * KINDS.length | 0]);
    const x = unrelated(kinds, 6000, [1e6, 4e6, 6e6][n % 3]), got = detect(tracks(x, 8), x.length, [1e6, 4e6, 6e6][n % 3]);
    if (got.length) wrong.push(`${n}: ${kinds.join(" ")} -> ${got.map(f => f.id + " " + f.pins)}`);
    else quiet++;
}
assert.deepEqual(wrong.slice(0, 10), [], `${wrong.length} of 3000 sets of unrelated lines were given a name`);
for (let n = 0; n < 1000; n++) { // as many lines as the port has
    const kinds = Array.from({ length: 9 + (random() * 8 | 0) }, () => KINDS[random() * KINDS.length | 0]), rate = [1e6, 4e6, 6e6][n % 3];
    const x = new Uint16Array(6000);
    for (let half = 0; half < 2; half++) unrelated(kinds.slice(8 * half, 8 * half + 8), 6000, rate).forEach((v, i) => x[i] |= v << 8 * half);
    const got = detect(tracks(x, 16), x.length, rate);
    if (got.length) wrong.push(`${n} of 16 lines: ${kinds.join(" ")} -> ${got.map(f => f.id + " " + f.pins)}`);
    else quiet++;
}
assert.deepEqual(wrong.slice(0, 10), [], `${wrong.length} sets of up to 16 unrelated lines were given a name`);
{ // a counter: every line divides the one before, as the data of a parallel bus
    const x = Uint8Array.from({ length: 12_000 }, (_, i) => i >> 3);
    assert.deepEqual(detect(tracks(x, 8), x.length, 4e6), [], "a counter");
}
for (let k = 0; k < 500; k++) { // a counter beside a wave in step with it: their turns read as starts and stops of I²C
    const x = Uint16Array.from({ length: 8000 }, (_, i) => {
        const at = k * 0.01373 + i / 2e6;
        return (at * 1000 % 1 < 0.5 ? 1 : 0) << 1 | (Math.floor(at * 20000) & 0x3FFF) << 2;
    });
    assert.deepEqual(detect(tracks(x, 16), x.length, 2e6), [], `a counter and a wave ${k}`);
}
{ // buses cut so that nothing whole is left, and a clock alone
    assert.deepEqual(detect(tracks(Uint8Array.from(spi(new Bus(4e6), [0, 1, -1, -1], 500e3, 0, [[0, 0], [0, 0]]).samples), 2), 1000, 4e6), [], "a clock with data that never turn");
}

// ------------------------------------------------------------------------------------------------ clocked, whatever it is

{ // the clock of I²C is not a serial line of its own, even when the messages cannot be told: the start is cut off
    const b = i2c(new Bus(4e6), 0, 1, 100e3, [[0x78, 0x00, 0xAF, 0x55, 0x12]]), x = Uint8Array.from(b.samples.slice(200, b.samples.length - 300));
    const t = tracks(x, 8);
    assert.deepEqual(detect(t, x.length, b.rate), [], "I²C without start and stop");
    assert.deepEqual(bond(t, 0, x.length), [0, 1], "SCL is read");
    assert.deepEqual(bond(t, 1, x.length), [0, 1], "SDA is read");
    assert.equal(bond(t, 2, x.length), undefined, "a quiet line");
}
{ // a wave that happens to be in step with the clock is not its data
    const own = Uint8Array.from(i2c(new Bus(4e6), 0, 1, 100e3, [[0x78, 0x00, 0xAF, 0x55, 0x12]]).samples);
    const x = own.map((v, i) => v | (Math.floor(i / 360) & 1) << 2);
    assert.deepEqual(bond(tracks(x, 8), 0, x.length), [0, 1], "SCL beside a slow wave");
}
{ // a clock and a select around it
    const x = Uint8Array.from(spi(new Bus(4e6), [0, 1, -1, 3], 500e3, 0, [[0, 0], [0, 0], [0, 0]]).samples);
    assert.deepEqual(bond(tracks(x, 8), 0, x.length), [0, 3], "SCK with its select");
}
{ // serial lines that have nothing to do with the others stay their own
    let bound = 0;
    for (let n = 0; n < 1000; n++) {
        const kinds = ["uart", ...Array.from({ length: 1 + (random() * 6 | 0) }, () => KINDS[random() * KINDS.length | 0])];
        const x = unrelated(kinds, 6000, 4e6);
        if (bond(tracks(x, 8), 0, x.length)) bound++;
    }
    assert(bound <= 10, `${bound} of 1000 unrelated serial lines were taken for a part of a bus`);
    console.log(`serial lines taken for a part of a bus: ${bound} of 1000`);
}
console.log(`passed: ${passed} buses told, ${quiet} sets of unrelated lines left without a name`);
