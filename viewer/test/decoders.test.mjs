// CRSF, NMEA, servo pulses, Wiegand and MDIO against signals made here, with numbers that are known: the readers, what
// a serial line is recognised to carry, and what is told of the lines by themselves: `node test/decoders.test.mjs`
// ( esbuild, as build.mjs takes it ).

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const root = path.dirname(fileURLToPath(import.meta.url));
const entry = `export { PROTOCOLS, carried, crc8d5, crc15, mdioFrames } from "./protocols.ts";
export { detect, tracks } from "./detect.ts";
export { uart } from "./decode.ts";
export { checkLine, settle } from "./line.ts";
export { identify } from "./signal.ts";`;
const built = await esbuild.build({ stdin: { contents: entry, resolveDir: path.join(root, "../page"), loader: "ts" }, bundle: true, format: "esm", write: false, logLevel: "warning" });
const { PROTOCOLS, carried, crc8d5, crc15, detect, tracks, uart, checkLine, settle, identify } = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].contents).toString("base64"));

let seed = 1;
const random = () => (seed = seed * 48271 % 2147483647) / 2147483647;
const msbBits = (v, n) => Array.from({ length: n }, (_, i) => Math.floor(v / 2 ** (n - 1 - i)) & 1);
const lsbBits = (v, n) => Array.from({ length: n }, (_, i) => Math.floor(v / 2 ** i) & 1);
const chars = text => [...text].map(c => c.charCodeAt(0));

/** Lines in time: `level` is all of them at once, a line a bit. */
class Bus {
    level = 0;
    end = 0;
    samples = [];
    constructor(rate, idle = 0) { this.rate = rate; this.level = idle; }
    set(line, v) { this.level = v ? this.level | 1 << line : this.level & ~(1 << line); return this; }
    wait(seconds) { this.end += seconds * this.rate; while (this.samples.length < this.end) this.samples.push(this.level); return this; }
    serial(line, bytes, baud, { parity = "none", invert = false, stops = 1 } = {}) {
        for (const byte of bytes) {
            const bit = v => this.set(line, invert ? !v : v).wait(1 / baud);
            bit(0);
            for (const v of lsbBits(byte, 8)) bit(v);
            if (parity !== "none") bit((lsbBits(byte, 8).reduce((a, b) => a + b) + (parity === "odd" ? 1 : 0)) & 1);
            for (let i = 0; i < stops; i++) bit(1);
        }
        return this;
    }
}

let passed = 0;
function read(id, bus, pins) {
    const p = PROTOCOLS.find(p => p.id === id);
    assert(p, `no protocol ${id}`);
    const got = p.read(Uint8Array.from(bus.samples), bus.rate, [...pins, ...Array(p.wires.length - pins.length).fill(-1)], {});
    for (const w of got.words) assert(w.from >= 0 && w.to >= w.from && w.to <= bus.samples.length + 20, `${id}: a word at ${w.from} .. ${w.to}`);
    passed++;
    return got;
}
function reads(id, bus, pins, want) {
    const got = read(id, bus, pins);
    assert.deepEqual(got.words.map(w => w.text), want, id);
    return got.words;
}

{ // CAN with few samples a bit, and not a whole number of them: the edges keep the time, stuffed bits are left out
    const can = PROTOCOLS.find(p => p.id === "can"), hex = (v, n) => v.toString(16).toUpperCase().padStart(n, "0");
    const wire = (id, data) => {
        const body = [0, ...msbBits(id, 11), 0, 0, 0, ...msbBits(data.length, 4), ...data.flatMap(v => msbBits(v, 8))];
        const out = [];
        let same = 0, last = -1;
        for (const v of [...body, ...msbBits(crc15(body), 15)]) {
            out.push(v);
            same = v === last ? same + 1 : 1;
            last = v;
            if (same === 5) { out.push(1 - v); last = 1 - v; same = 1; }
        }
        return [...out, 1, 0, 1, ...Array(10).fill(1)];
    };
    for (const spb of [4, 5.5, 6.4, 6.67, 7.5, 9.3, 20])
        for (let capture = 0; capture < 40; capture++) {
            const bits = Array(12).fill(1), want = [];
            for (let frame = 0; frame < 3; frame++) {
                const id = random() * 2048 | 0, data = Array.from({ length: 1 + (random() * 8 | 0) }, () => random() < 0.3 ? 0 : random() < 0.3 ? 255 : random() * 256 | 0);
                bits.push(...wire(id, data));
                want.push(`ID ${hex(id, 3)}`, `DLC ${data.length}`, ...data.map(v => hex(v, 2)), "CRC", "ACK");
            }
            const phase = random(), x = Uint8Array.from({ length: Math.floor(bits.length * spb) }, (_, i) => bits[Math.min(bits.length - 1, Math.floor((i + phase) / spb))]);
            assert.deepEqual(can.read(x, 1e6, [0], {}).words.map(w => w.text), want, `CAN at ${spb} samples a bit`);
        }
    passed++;
}

/** What the lines of a bus are told to be. */
const told = (bus, count) => detect(tracks(Uint8Array.from(bus.samples), count), bus.samples.length, bus.rate).map(f => ({ id: f.id, pins: f.pins }));

/** A line as a capture of it, read the way the screen reads one: what it is, and what its bytes carry. */
function heard(bus, line = 0) {
    const v = Float32Array.from(bus.samples, x => x >> line & 1 ? 3.3 : 0), dt = 1 / bus.rate;
    const report = checkLine(v, dt, { ac: false, clipped: false }), setting = settle(v, dt, undefined, report.setting);
    const id = identify(v, dt, report, setting);
    return { kind: id.kind, over: id.kind === "uart" ? carried(uart(v, dt, setting).words, setting) : undefined };
}

// ------------------------------------------------------------------------------------------------ CRSF

assert.equal(crc8d5(chars("123456789")), 0xBC, "CRC-8/DVB-S2");

const frame = (sync, type, data) => [sync, data.length + 2, type, ...data, crc8d5([type, ...data])];
const channels = Array.from({ length: 16 }, (_, i) => [172, 992, 1811, 1000][i % 4] + i);
const packed = (() => {
    const bits = channels.flatMap(v => lsbBits(v, 11));
    return Array.from({ length: 22 }, (_, i) => bits.slice(8 * i, 8 * i + 8).reduce((s, x, k) => s | x << k, 0));
})();
const be = (v, n) => Array.from({ length: n }, (_, i) => v >> 8 * (n - 1 - i) & 0xFF);
const rc = frame(0xC8, 0x16, packed);
const link = frame(0xEA, 0x14, [52, 60, 100, 10, 1, 4, 2, 48, 99, 0xFB]);
const battery = frame(0xC8, 0x08, [...be(168, 2), ...be(123, 2), ...be(1500, 3), 77]);
const gps = frame(0xC8, 0x02, [...be(481173000, 4), ...be(-115166667, 4), ...be(360, 2), ...be(27000, 2), ...be(1545, 2), 9]);
const rcWords = ["channels", ...channels.map((v, i) => `ch${i + 1} ${v}`), "CRC"];
const linkWords = ["link", "RSSI -52 / -60 dBm", "LQ 100 % SNR 10 dB", "antenna 2 mode 4 25 mW", "down RSSI -48 dBm LQ 99 % SNR -5 dB", "CRC"];
const batteryWords = ["battery", "16.8 V", "12.3 A", "1500 mAh", "77 %", "CRC"];
const gpsWords = ["GPS", "lat 48.1173000°", "lon -11.5166667°", "36.0 km/h", "heading 270.00°", "alt 545 m", "9 satellites", "CRC"];

const crsfBus = (rate, baud, frames) => {
    const b = new Bus(rate, 1);
    for (const f of frames) b.wait(1e-3).serial(0, f, baud);
    return b.wait(1e-3);
};
for (const [rate, baud] of [[4e6, 420_000], [6e6, 416_666], [2e6, 400_000], [8e6, 921_600]])
    reads("crsf", crsfBus(rate, baud, [rc, link, battery, gps]), [0], [...rcWords, ...linkWords, ...batteryWords, ...gpsWords]);
reads("crsf", crsfBus(4e6, 420_000, [frame(0xC8, 0x1E, [...be(1745, 2), ...be(-3491, 2), ...be(31416, 2)]), frame(0xC8, 0x21, chars("ACRO\0"))]), [0],
    ["attitude", "pitch 10.0°", "roll -20.0°", "yaw 180.0°", "CRC", "flight mode", "ACRO", "CRC"]);
{ // a damaged frame of channels is told, and does not hide the next one
    const bad = [...rc];
    bad[10] ^= 4;
    const got = read("crsf", crsfBus(4e6, 420_000, [bad, battery]), [0]).words;
    assert.equal(got.filter(w => w.text === "CRC error" && w.bad).length, 1, "one bad sum");
    assert.deepEqual(got.slice(-batteryWords.length).map(w => w.text), batteryWords);
}
assert.equal(read("crsf", crsfBus(1e6, 420_000, [rc]), [0]).note, "coarse");
{
    const got = heard(crsfBus(4e6, 420_000, [rc, link]));
    assert.equal(got.kind, "uart");
    assert.equal(got.over?.id, "crsf");
    assert.deepEqual(got.over.words.map(w => w.text), [...rcWords, ...linkWords]);
    passed++;
}

// ------------------------------------------------------------------------------------------------ NMEA

const sentence = body => `$${body}*${chars(body).reduce((s, c) => s ^ c, 0).toString(16).toUpperCase().padStart(2, "0")}\r\n`;
const GGA = "$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*47\r\n"; // the textbook sentence
assert.equal(sentence(GGA.slice(1, -5)), GGA);
const ggaWords = ["$GPGGA", "123519", "4807.038 N = 48.117300°", "01131.000 E = 11.516667°", "1", "08", "0.9", "545.4", "M", "46.9", "M", "checksum ok"];
const nmeaBus = (baud, text, rate = baud * 10) => new Bus(rate, 1).wait(5e-3).serial(0, chars(text), baud).wait(5e-3);
for (const baud of [4800, 9600, 38400, 115200]) reads("nmea", nmeaBus(baud, GGA), [0], ggaWords);
reads("nmea", nmeaBus(9600, sentence("GPGLL,3345.5,S,15112.0,W") + "noise $ and text\r\n"), [0], ["$GPGLL", "3345.5 S = -33.758333°", "15112.0 W = -151.200000°", "checksum ok"]);
{
    const got = reads("nmea", nmeaBus(9600, GGA.replace("*47", "*48") + "$GPTXT,hello\r\n"), [0],
        [...ggaWords.slice(0, -1), "checksum error, 47 computed", "$GPTXT", "hello", "no checksum"]);
    assert(got.find(w => w.text.startsWith("checksum error")).bad && got.at(-1).bad);
}
{
    const got = heard(nmeaBus(9600, GGA + sentence("GPVTG,054.7,T,034.4,M,005.5,N,010.2,K")));
    assert.equal(got.over?.id, "nmea", `recognised: ${got.kind}`);
    assert.equal(got.over.words.filter(w => w.text === "checksum ok").length, 2);
    passed++;
}
// text that only looks like it, and random bytes, are not named
for (const text of ["$ ls -l\r\nprice: $5*10\r\n", GGA.replace("*47", "*00"), "hello world, this is a log line\r\n"]) assert.equal(heard(nmeaBus(9600, text)).over, undefined, text);
for (let i = 0; i < 40; i++) {
    const bytes = Array.from({ length: 80 }, () => random() * 256 | 0);
    const words = bytes.map((byte, k) => ({ from: k * 100, to: k * 100 + 100, byte, text: "" }));
    for (const baud of [9600, 420_000]) assert.equal(carried(words, { baud, parity: "none", invert: false }), undefined, `random ${i}`);
}
{ // SBUS: its own speed, parity and polarity, and a frame from 0F to 00
    const b = new Bus(2e6), values = Array.from({ length: 16 }, (_, i) => 172 + i * 100), bits = values.flatMap(v => lsbBits(v, 11));
    const bytes = [0x0F, ...Array.from({ length: 22 }, (_, i) => bits.slice(8 * i, 8 * i + 8).reduce((s, x, k) => s | x << k, 0)), 0, 0];
    b.wait(1e-3).serial(0, bytes, 100e3, { parity: "even", invert: true, stops: 2 }).wait(3e-3);
    const got = heard(b);
    assert.equal(got.over?.id, "sbus", `recognised: ${got.kind}`);
    assert.deepEqual(got.over.words.map(w => w.text), [...values.map((v, i) => `ch${i + 1} ${v}`), "flags 00"]);
    passed++;
}

// ------------------------------------------------------------------------------------------------ servo pulses

{
    const b = new Bus(1e6);
    b.wait(1e-3);
    for (const [us, frameMs] of [[1000, 20], [1500, 20], [2000, 4], [3200, 20]]) b.set(0, 1).wait(us * 1e-6).set(0, 0).wait(frameMs * 1e-3 - us * 1e-6);
    const got = reads("servo", b, [0], ["1000 µs 50 Hz", "1500 µs 50 Hz", "2000 µs 250 Hz", "3200 µs out of range"]);
    assert(got[3].bad && !got[0].bad);
}
{ // on an input sampled slowly the width is not exact: said so
    const b = new Bus(50e3);
    b.wait(1e-3).set(0, 1).wait(1.5e-3).set(0, 0).wait(5e-3);
    assert.equal(read("servo", b, [0]).note, "coarse");
}

// ------------------------------------------------------------------------------------------------ Wiegand

const wiegandBits = (facility, card, wide) => {
    const body = [...msbBits(facility, wide ? 16 : 8), ...msbBits(card, 16)], half = body.length / 2;
    const sum = bits => bits.reduce((a, b) => a + b, 0);
    return [sum(body.slice(0, half)) & 1, ...body, 1 - (sum(body.slice(half)) & 1)];
};
/** Frames on D0 = `d0`, D1 = `d1`: a low of 50 µs a bit, `gap` seconds apart. */
function wiegand(frames, { rate = 200e3, gap = 2e-3, d0 = 0, d1 = 1 } = {}) {
    const b = new Bus(rate, 3);
    b.wait(30e-3);
    for (const bits of frames) {
        for (const v of bits) b.set(v ? d1 : d0, 0).wait(50e-6).set(v ? d1 : d0, 1).wait(gap - 50e-6);
        b.wait(50e-3);
    }
    return b;
}
const card26 = ["26 bits", "facility 18", "card 4660", "parity ok"], card34 = ["34 bits", "facility 1234", "card 56789", "parity ok"];
reads("wiegand", wiegand([wiegandBits(18, 4660), wiegandBits(1234, 56789, true), msbBits(5, 4), [...msbBits(~11 & 15, 4), ...msbBits(11, 4)]]), [0, 1],
    [...card26, ...card34, "key 5", "key #"]);
{
    const bad = wiegandBits(18, 4660);
    bad[5] ^= 1;
    const got = read("wiegand", wiegand([bad, msbBits(0x1ABCD, 17)]), [0, 1]).words;
    assert(got[3].text === "parity error" && got[3].bad);
    assert.equal(got[4].text, "17 bits 1ABCD");
}
{
    const b = wiegand([wiegandBits(18, 4660), wiegandBits(200, 1)]);
    assert.deepEqual(told(b, 2), [{ id: "wiegand", pins: [0, 1] }]);
    passed++;
}
// the lines the other way round are told the other way round: the parities allow only one
assert.deepEqual(told(wiegand([wiegandBits(18, 4660)], { d0: 1, d1: 0 }), 2), [{ id: "wiegand", pins: [1, 0] }]);
assert.deepEqual(told(wiegand([wiegandBits(1234, 56789, true)]), 2), [{ id: "wiegand", pins: [0, 1] }]);
{ // short pulses on two lines that are no frame of 26 or 34 bits are not told
    for (const n of [25, 27, 40]) assert.deepEqual(told(wiegand([Array.from({ length: n }, () => random() > 0.5 ? 1 : 0)]), 2), [], `${n} bits`);
    passed++;
}

// ------------------------------------------------------------------------------------------------ MDIO

/** Frames on MDC = 0, MDIO = 1: the data change as the clock is low. `head`: st, op; `ta`: the two bits of turnaround. */
function mdio(frames, { rate = 8e6, speed = 1e6, preamble = 32, gap = 0 } = {}) {
    const b = new Bus(rate, 2), h = 1 / speed / 2;
    b.wait(4 * h);
    const put = v => b.set(0, 0).wait(h / 2).set(1, v).wait(h / 2).set(0, 1).wait(h);
    for (const { st = 1, op, phy, reg, data, ta } of frames) {
        for (let i = 0; i < preamble; i++) put(1);
        const read = st ? op === 2 : op >= 2;
        for (const v of [...msbBits(st, 2), ...msbBits(op, 2), ...msbBits(phy, 5), ...msbBits(reg, 5), ...ta ?? (read ? [1, 0] : [1, 0]), ...msbBits(data, 16)]) put(v);
        b.set(0, 0).wait(h).set(1, 1).wait(gap + h);
    }
    return b.wait(4 * h);
}
const reading = { op: 2, phy: 1, reg: 1, data: 0x796D }, writing = { op: 1, phy: 31, reg: 0, data: 0x1200 };
const readingWords = ["read", "PHY 1", "reg 1 BMSR", "0x796D"], writingWords = ["write", "PHY 31", "reg 0 BMCR", "0x1200"];
reads("mdio", mdio([reading, writing]), [0, 1], [...readingWords, ...writingWords]);
reads("mdio", mdio([{ st: 0, op: 0, phy: 2, reg: 3, data: 0x0007 }, { st: 0, op: 3, phy: 2, reg: 3, data: 0xBEEF }]), [0, 1],
    ["C45 address", "PHY 2", "dev 3", "0x0007", "C45 read", "PHY 2", "dev 3", "0xBEEF"]);
{ // no PHY at the address: the line stays high
    const got = reads("mdio", mdio([reading, { op: 2, phy: 7, reg: 2, data: 0xFFFF, ta: [1, 1] }]), [0, 1], [...readingWords, "read", "PHY 7", "reg 2 PHYID1", "no answer"]);
    assert(got.at(-1).bad);
}
assert.deepEqual(told(mdio([reading, writing, reading]), 2), [{ id: "mdio", pins: [0, 1] }]);
assert.deepEqual(told(mdio([reading]), 2), [{ id: "mdio", pins: [0, 1] }]);
passed += 2;
{ // a clock with random data is not MDIO, with runs of ones either
    for (let t = 0; t < 30; t++) {
        const b = new Bus(8e6, 2);
        let ones = 0;
        for (let i = 0; i < 600; i++) {
            if (!ones && random() < 0.03) ones = 40;
            const v = ones ? 1 : random() > 0.5 ? 1 : 0;
            if (ones) ones--;
            b.set(0, 0).wait(0.25e-6).set(1, v).wait(0.25e-6).set(0, 1).wait(0.5e-6);
        }
        assert(!told(b, 2).some(f => f.id === "mdio"), `random data ${t}`);
    }
    passed++;
}

console.log(`passed: ${passed} checks of CRSF, NMEA, SBUS, servo pulses, Wiegand and MDIO`);
