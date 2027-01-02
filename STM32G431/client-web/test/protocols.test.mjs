// The protocols of the logic analyzer against signals made here, and the sums against their published check values:
// `node client-web/test/protocols.test.mjs` ( esbuild, as client-web/build.mjs takes it ).

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const root = path.dirname(fileURLToPath(import.meta.url));
const built = await esbuild.build({ entryPoints: [path.join(root, "../page/protocols.ts")], bundle: true, format: "esm", write: false, logLevel: "warning" });
const { PROTOCOLS, crc5, crc15, crc16 } = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].contents).toString("base64"));

/** Lines in time: `level` is all of them at once, a line a bit. */
class Bus {
    level = 0;
    end = 0;
    samples = [];
    constructor(rate, idle = 0) { this.rate = rate; this.level = idle; }
    set(line, v) { this.level = v ? this.level | 1 << line : this.level & ~(1 << line); return this; }
    wait(seconds) { this.end += seconds * this.rate; while (this.samples.length < this.end) this.samples.push(this.level); return this; }
    /** An asynchronous byte on a line. */
    serial(line, byte, baud, { parity = "none", invert = false, stops = 1 } = {}) {
        const bit = v => this.set(line, invert ? !v : v).wait(1 / baud);
        let ones = 0;
        bit(0);
        for (let i = 0; i < 8; i++) { const v = byte >> i & 1; ones += v; bit(v); }
        if (parity !== "none") bit((ones + (parity === "odd" ? 1 : 0)) & 1);
        for (let i = 0; i < stops; i++) bit(1);
        return this;
    }
}
let passed = 0;
function reads(id, bus, pins, want, options = {}) {
    const p = PROTOCOLS.find(p => p.id === id), all = [...pins, ...Array(p.wires.length - pins.length).fill(-1)];
    const got = p.read(Uint8Array.from(bus.samples), bus.rate, all, options);
    assert.deepEqual(got.words.map(w => w.text), want, id);
    for (const w of got.words) assert(w.from >= 0 && w.to >= w.from && w.to <= bus.samples.length + 20, `${id}: a word at ${w.from} .. ${w.to}`);
    passed++;
    return got.words;
}
const msbBits = (v, n) => Array.from({ length: n }, (_, i) => v >> n - 1 - i & 1);
const lsbBits = (v, n) => Array.from({ length: n }, (_, i) => Math.floor(v / 2 ** i) & 1);

// ------------------------------------------------------------------------------------------------ the sums

const text = [..."123456789"].map(c => c.charCodeAt(0));
assert.equal(crc15(text.flatMap(b => msbBits(b, 8))), 0x059E, "CRC-15/CAN");
assert.equal(crc16(text), 0x4B37, "CRC-16/MODBUS");
assert.equal(crc16(text) ^ 0xFFFF, 0xB4C8, "CRC-16/USB");
assert.equal(crc5(0, 11), 2, "CRC-5/USB: SETUP to address 0 is 2D 00 10");

// ------------------------------------------------------------------------------------------------ with a clock

{ // I2C: SCL 0, SDA 1
    const b = new Bus(4e6, 3), h = 1 / 800e3;
    const half = () => b.wait(h);
    const start = () => { half(); b.set(1, 0); half(); b.set(0, 0); half(); };
    const byte = (v, ack = 0) => { for (const x of [...msbBits(v, 8), ack]) { b.set(1, x); half(); b.set(0, 1); half(); b.set(0, 0); half(); } };
    const stop = () => { b.set(1, 0); half(); b.set(0, 1); half(); b.set(1, 1); half(); };
    start(); byte(0x78); byte(0x00); byte(0xAF); stop();
    start(); byte(0x79, 0); byte(0x12, 1); stop();
    start(); byte(0xA0, 1); stop();
    reads("i2c", b, [0, 1], ["start", "3C W", "00", "AF", "stop", "start", "3C R", "12", "stop", "start", "50 W NAK", "stop"]);
}
for (const mode of [0, 3]) { // SPI: CLK 0, MOSI 1, MISO 2, CS 3
    const cpol = mode >> 1, b = new Bus(4e6, 8 | cpol), h = 1 / 2e6;
    b.wait(4 * h).set(3, 0).wait(h);
    for (const [o, i] of [[0x9F, 0x00], [0x00, 0xEF], [0x00, 0x40]])
        for (let k = 7; k >= 0; k--) {
            if (mode === 3) b.set(0, !cpol); // the data change on the first edge
            b.set(1, o >> k & 1).set(2, i >> k & 1).wait(h);
            b.set(0, mode === 3 ? cpol : !cpol).wait(h); // the second edge of mode 3, the first of mode 0
            if (mode === 0) b.set(0, cpol);
        }
    b.wait(h).set(3, 1).wait(4 * h);
    reads("spi", b, [0, 1, 2, 3], ["9F / 00", "00 / EF", "00 / 40"], { mode });
}
{ // I2S: SCK 0, WS 1, SD 2; 16 bits, the word select turns a clock before the high bit
    const b = new Bus(4e6), h = 1 / 2e6, bits = [];
    for (const [side, v] of [[1, 7], [0, 1234], [1, -5], [0, -32768], [1, 32767]]) msbBits(v & 0xFFFF, 16).forEach(x => bits.push([side, x]));
    bits.forEach(([side, v], i) => {
        const ws = bits[i + 1]?.[0] ?? 0;
        b.set(0, 0).set(1, ws).set(2, v).wait(h).set(0, 1).wait(h);
    });
    reads("i2s", b, [0, 1, 2], ["L 1234", "R -5", "L -32768", "R 32767"]);
}
{ // SWD: SWCLK 0, SWDIO 1; the line changes after the clock fell
    const b = new Bus(4e6), h = 1 / 2e6;
    const put = bits => { for (const v of bits) b.set(0, 0).set(1, v).wait(h).set(0, 1).wait(h); };
    const request = (ap, rnw, a) => { const x = [ap, rnw, a & 1, a >> 1]; return [1, ...x, x.reduce((s, v) => s ^ v), 0, 1]; };
    const parity = v => lsbBits(v, 32).reduce((s, x) => s ^ x);
    put([...Array(56).fill(1), 0, 0]);
    put([...request(0, 1, 0), 0, 1, 0, 0, ...lsbBits(0x2BA01477, 32), parity(0x2BA01477), 0, 0, 0]);
    put([...request(1, 0, 1), 0, 1, 0, 0, 0, ...lsbBits(0x20000000, 32), parity(0x20000000), 0, 0]);
    put([...request(0, 0, 2), 0, 0, 1, 0, 0, 0, 0]);
    reads("swd", b, [0, 1], ["line reset", "DP IDCODE read", "OK", "2BA01477", "AP 4 write", "OK", "20000000", "DP SELECT write", "WAIT"]);
}
{ // JTAG: TCK 0, TMS 1, TDI 2, TDO 3; from Run-Test/Idle
    const b = new Bus(4e6), h = 1 / 2e6;
    const clock = (tms, tdi = 0, tdo = 0) => b.set(0, 0).set(1, tms).set(2, tdi).set(3, tdo).wait(h).set(0, 1).wait(h);
    const shift = (tdi, tdo, n) => { for (let i = 0; i < n; i++) clock(i === n - 1 ? 1 : 0, lsbBits(tdi, n)[i], lsbBits(tdo, n)[i]); clock(1); clock(0); };
    clock(0); clock(1); clock(1); clock(0); clock(0); shift(0xE, 0x1, 4);            // IR
    clock(1); clock(0); clock(0); shift(0, 0x4BA00477, 32);                          // DR
    for (let i = 0; i < 5; i++) clock(1);
    reads("jtag", b, [0, 1, 2, 3], ["IR[4] E / 1", "DR[32] 00000000 / 4BA00477", "test-logic reset"]);
}
{ // PS/2: CLK 0, DATA 1
    const b = new Bus(1e6, 3);
    for (const v of [0x1C, 0xF0]) {
        b.wait(300e-6);
        const parity = lsbBits(v, 8).reduce((s, x) => s ^ x, 1);
        for (const x of [0, ...lsbBits(v, 8), parity, 1]) b.set(1, x).wait(20e-6).set(0, 0).wait(40e-6).set(0, 1).wait(20e-6);
    }
    reads("ps2", b.wait(300e-6), [0, 1], ["1C", "F0"]);
}
{ // parallel: CLK 7, data on the rest
    const b = new Bus(1e6);
    for (const v of [0x12, 0x34, 0x7F]) b.set(7, 0).wait(2e-6), b.level = v, b.wait(2e-6).set(7, 1).wait(2e-6);
    reads("parallel", b, [7], ["12", "34", "7F"]);
}

// ------------------------------------------------------------------------------------------------ one wire with its own time

for (const [baud, rate] of [[500e3, 6e6], [1e6, 6e6], [125e3, 1e6]]) { // CAN
    const b = new Bus(rate, 1);
    const frame = (head, data) => {
        const body = [0, ...head, ...msbBits(data.length, 4), ...data.flatMap(v => msbBits(v, 8))];
        const all = [...body, ...msbBits(crc15(body), 15)], wire = [];
        let same = 0, last = -1;
        for (const v of all) {
            wire.push(v);
            same = v === last ? same + 1 : 1;
            last = v;
            if (same === 5) { wire.push(1 - v); last = 1 - v; same = 1; }
        }
        for (const v of [...wire, 1, 0, 1, ...Array(10).fill(1)]) b.set(0, v).wait(1 / baud);
    };
    b.wait(12 / baud);
    frame([...msbBits(0x123, 11), 0, 0, 0], [0xAA, 0x00, 0x00, 0xFF, 0x1F]);
    frame([...msbBits(0x18DAF110 >>> 18, 11), 1, 1, ...msbBits(0x18DAF110 & 0x3FFFF, 18), 0, 0, 0], [0x02, 0x10]);
    reads("can", b, [0], ["ID 123", "DLC 5", "AA", "00", "00", "FF", "1F", "CRC", "ACK", "ID 18DAF110x", "DLC 2", "02", "10", "CRC", "ACK"]);
}
{ // LIN at 19200 Bd
    const baud = 19200, b = new Bus(500e3, 1);
    const id = 0x12, p = i => id >> i & 1;
    const pid = id | (p(0) ^ p(1) ^ p(2) ^ p(4)) << 6 | (p(1) ^ p(3) ^ p(4) ^ p(5) ^ 1) << 7;
    const sum = bytes => { let s = 0; for (const v of bytes) { s += v; if (s > 255) s -= 255; } return ~s & 0xFF; };
    const frame = (data, check) => {
        b.wait(20 / baud).set(0, 0).wait(13 / baud).set(0, 1).wait(1 / baud);
        for (const v of [0x55, pid, ...data, check]) b.serial(0, v, baud);
    };
    frame([0x01, 0x02], sum([pid, 0x01, 0x02]));
    frame([0x55, 0x00], sum([0x55, 0x00]));
    b.wait(30 / baud);
    const enhanced = sum([pid, 1, 2]).toString(16).toUpperCase().padStart(2, "0"), classic = sum([0x55, 0]).toString(16).toUpperCase().padStart(2, "0");
    const name = "ID 12";
    reads("lin", b, [0], ["break", "sync", name, "01", "02", `sum ${enhanced} enhanced`, "break", "sync", name, "55", "00", `sum ${classic} classic`]);
}
{ // USB low speed: D+ 0, D- 1; idle J is D- high
    const b = new Bus(6e6, 2), bit = 1 / 1.5e6;
    const state = s => b.set(0, s === "K").set(1, s === "J");
    const packet = bytes => {
        let level = "J", ones = 0;
        for (const v of [...lsbBits(0x80, 8), ...bytes.flatMap(x => lsbBits(x, 8))]) {
            if (!v) level = level === "J" ? "K" : "J";
            state(level); b.wait(bit);
            ones = v ? ones + 1 : 0;
            if (ones === 6) { level = level === "J" ? "K" : "J"; state(level); b.wait(bit); ones = 0; }
        }
        state("0"); b.wait(2 * bit); state("J"); b.wait(6 * bit);
    };
    const data = [0x80, 0x06, 0x00, 0x01, 0x00, 0x00, 0xFF, 0x00], sum = crc16(data) ^ 0xFFFF;
    b.wait(10 * bit);
    packet([0x2D, 0x00, 0x10]);
    packet([0xC3, ...data, sum & 0xFF, sum >> 8]);
    packet([0xD2]);
    reads("usb", b, [0, 1], ["SETUP 00.0", "DATA0 80 06 00 01 00 00 FF 00", "ACK"]);
}
{ // WS2812: green, red, blue, the high bit first
    const b = new Bus(6e6);
    b.wait(60e-6);
    for (const rgb of [0xFF8000, 0x102030])
        for (const x of msbBits((rgb >> 8 & 0xFF) << 16 | (rgb >> 16) << 8 | rgb & 0xFF, 24)) b.set(0, 1).wait(x ? 0.8e-6 : 0.4e-6).set(0, 0).wait(x ? 0.45e-6 : 0.85e-6);
    reads("ws2812", b.wait(60e-6), [0], ["1 #FF8000", "2 #102030"]);
}
{ // DHT22: 65.2 %, -10.1 °C
    const b = new Bus(1e6, 1), bytes = [0x02, 0x8C, 0x80, 0x65];
    bytes.push(bytes.reduce((s, v) => s + v) & 0xFF);
    b.wait(50e-6).set(0, 0).wait(1e-3).set(0, 1).wait(30e-6).set(0, 0).wait(80e-6).set(0, 1).wait(80e-6);
    for (const x of bytes.flatMap(v => msbBits(v, 8))) b.set(0, 0).wait(50e-6).set(0, 1).wait(x ? 70e-6 : 27e-6);
    b.set(0, 0).wait(50e-6).set(0, 1).wait(100e-6);
    reads("dht", b, [0], ["65.2 %RH -10.1 °C"]);
}
{ // DShot300
    const b = new Bus(6e6), bit = 1 / 300e3;
    const body = 1046 << 1, v = body << 4 | (body ^ body >> 4 ^ body >> 8) & 0xF;
    for (let f = 0; f < 2; f++) {
        b.wait(20e-6);
        for (const x of msbBits(v, 16)) b.set(0, 1).wait(bit * (x ? 0.75 : 0.375)).set(0, 0).wait(bit * (x ? 0.25 : 0.625));
    }
    reads("dshot", b.wait(20e-6), [0], ["1046", "1046"]);
}
{ // RC5: address 5, command 35, the toggle bit set; the receiver idles high, a one falls in the middle
    const b = new Bus(100e3, 1), half = 889e-6;
    b.wait(5e-3);
    for (const x of [1, 1, 1, ...msbBits(5, 5), ...msbBits(35, 6)]) { b.set(0, x).wait(half); b.set(0, 1 - x).wait(half); }
    b.set(0, 1).wait(10e-3);
    reads("rc5", b, [0], ["addr 5 cmd 35 T"]);
}

// ------------------------------------------------------------------------------------------------ over a UART

{ // both directions
    const b = new Bus(2e6, 3);
    b.wait(1e-3);
    for (const c of "AT\r\n") b.serial(0, c.charCodeAt(0), 115200);
    b.wait(1e-3);
    for (const c of "OK\r\n") b.serial(1, c.charCodeAt(0), 115200);
    b.wait(1e-3);
    reads("uart", b, [0, 1], ["TX 41 'A'", "TX 54 'T'", "TX 0D", "TX 0A", "RX 4F 'O'", "RX 4B 'K'", "RX 0D", "RX 0A"]);
}
{ // Modbus RTU: read ten holding registers of unit 1, the textbook frame
    const b = new Bus(500e3, 1), frame = [0x01, 0x03, 0x00, 0x00, 0x00, 0x0A, 0xC5, 0xCD];
    for (let f = 0; f < 2; f++) { b.wait(8e-3); for (const v of frame) b.serial(0, v, 9600); }
    const one = ["unit 1", "read holding", "00", "00", "00", "0A", "CRC"];
    reads("modbus", b.wait(8e-3), [0], [...one, ...one]);
}
{ // DMX512
    const b = new Bus(2e6, 1);
    b.wait(50e-6).set(0, 0).wait(100e-6).set(0, 1).wait(12e-6);
    for (const v of [0, 255, 10, 0]) b.serial(0, v, 250e3, { stops: 2 });
    reads("dmx", b.wait(100e-6), [0], ["break", "start code 00", "1: 255", "2: 10", "3: 0"]);
}
{ // MIDI, with a running status
    const b = new Bus(500e3, 1);
    b.wait(1e-3);
    for (const v of [0x90, 60, 100, 60, 0, 0xF8, 0xC2, 5, 0xE0, 0, 64]) b.serial(0, v, 31250);
    reads("midi", b.wait(1e-3), [0], ["ch1 note on 60 100", "ch1 note on 60 0", "clock", "ch3 program 5", "ch1 pitch bend 0"]);
}
{ // SBUS: inverted, even parity, two stop bits
    const b = new Bus(2e6), channels = Array.from({ length: 16 }, (_, i) => 172 + i * 100);
    const bits = channels.flatMap(v => lsbBits(v, 11)), bytes = [0x0F];
    for (let i = 0; i < 22; i++) bytes.push(bits.slice(8 * i, 8 * i + 8).reduce((s, x, k) => s | x << k, 0));
    bytes.push(0, 0);
    b.wait(1e-3);
    for (const v of bytes) b.serial(0, v, 100e3, { parity: "even", invert: true, stops: 2 });
    reads("sbus", b.wait(1e-3), [0], [...channels.map((v, i) => `ch${i + 1} ${v}`), "flags 00"]);
}

// ------------------------------------------------------------------------------------------------ whatever is on the lines

let seed = 1;
const random = () => (seed = seed * 48271 % 2147483647) / 2147483647;
for (const kind of ["low", "high", "noise", "runs"]) {
    const x = new Uint8Array(12_288);
    for (let i = 0, v = 0, left = 0; i < x.length; i++) {
        if (kind === "high") x[i] = 255;
        else if (kind === "noise") x[i] = random() * 256;
        else if (kind === "runs") { if (!left--) { v = random() * 256; left = random() * 40; } x[i] = v; }
    }
    for (const p of PROTOCOLS)
        for (const rate of [1000, 100_000, 1_000_000, 6_000_000, 10_666_666]) {
            const got = p.read(x, rate, p.wires.map((_, i) => i), {});
            for (const w of got.words) assert(Number.isFinite(w.from) && Number.isFinite(w.to) && typeof w.text === "string", `${p.id} on ${kind}`);
        }
}
console.log(`passed: ${passed} signals read, ${PROTOCOLS.length} protocols on any input`);
