// The demo of every instrument: each of its scenes is captured as the page captures it and read by what the page reads
// with - a decoder. `node test/demo.test.mjs` ( esbuild, as build.mjs takes it ).

import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const root = path.dirname(fileURLToPath(import.meta.url));
const entry = `export { drivers } from "../core/drivers/index.ts";
export { DemoDevice } from "../core/demo.ts";
export * from "../core/demo-signals.ts";
export { useProfile, settle as fit, bitsOf } from "../core/panel.ts";
export { PROTOCOLS } from "../page/protocols.ts";
export { detect, tracks } from "../page/detect.ts";
export { edges, uart } from "../page/decode.ts";
export { checkLine, settle } from "../page/line.ts";
export { identify } from "../page/signal.ts";
export { readFile } from "../core/files.ts";`;
const built = await esbuild.build({ stdin: { contents: entry, resolveDir: root, loader: "ts" }, bundle: true, format: "esm", write: false, logLevel: "warning" });
const M = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].contents).toString("base64"));
const { drivers, DemoDevice, scenesOf, useProfile, fit, bitsOf, PROTOCOLS, detect, tracks, edges, uart, checkLine, settle, identify } = M;

// the time the demo goes by is the test's
let now = 0;
performance.now = () => now;
// the noise is the same every run
let seed = 7;
Math.random = () => (seed = seed * 48271 % 2147483647) / 2147483647;

/** `count` captures of a scene, `apart` seconds from one to the next. */
function captures(profile, real, id, count = 12, apart = 0.97) {
    const demo = new DemoDevice(profile, real), play = demo.show(id), s = structuredClone(play.panel), frames = [];
    assert.equal(play.id, id);
    fit(s);
    demo.on("frame", f => frames.push({ ...f, volts: f.volts.map(v => v && v.slice()), logic: f.logic?.slice() }));
    demo.connected = true;
    demo.push(s, true);
    for (let i = 0; i < count; i++) {
        now = 1000 * (20 + i * apart);
        demo.frame(false);
    }
    assert.equal(frames.length, count, `${id}: captures`);
    return { demo, play, s, frames };
}

const list = f => bitsOf(f.inputs);
const volts = (f, k) => f.volts[list(f)[k]];
const read = (v, rate) => {
    const dt = 1 / rate, report = checkLine(v, dt, { ac: false, clipped: false }), setting = settle(v, dt, undefined, report.setting);
    return { id: identify(v, dt, report, setting), setting, report };
};
/** The lines a protocol may be given, as the page makes them: the logic lines taken, then the analog inputs as levels. */
function lines(f) {
    const n = f.volts[list(f)[0]]?.length ?? f.logic.length;
    const all = f.logic ? bitsOf(f.lines).map(b => Uint8Array.from(f.logic, v => v >> b & 1)) : [];
    for (const i of list(f)) {
        const found = edges(f.volts[i]), bits = new Uint8Array(n);
        let level = found ? found.first : f.volts[i][0] > 1.5, next = 0;
        for (let k = 0; k < n; k++) {
            while (found && next < found.edges.length && found.edges[next].at <= k) level = found.edges[next++].high;
            bits[k] = level ? 1 : 0;
        }
        all.push(bits);
    }
    return all;
}
const asTracks = all => all.map(bits => tracks(bits, 1)[0]);
function words(id, all, pins, rate, options = {}) {
    const x = new Uint8Array(all[0].length);
    pins.forEach((pin, wire) => { if (pin >= 0) for (let i = 0; i < x.length; i++) if (all[pin][i]) x[i] |= 1 << wire; });
    return PROTOCOLS.find(p => p.id === id).read(x, rate, pins.map((pin, wire) => pin < 0 ? -1 : wire), options).words;
}
/** The bus the page finds by itself, and what it reads of it. */
function bus(f, id) {
    const all = lines(f), found = detect(asTracks(all), all[0].length, f.rate_hz).find(x => x.id === id);
    assert(found, `${id} is not recognised: ${JSON.stringify(detect(asTracks(all), all[0].length, f.rate_hz))}`);
    return { found, words: words(id, all, found.pins, f.rate_hz, found.options) };
}
const near = (got, want, by, what) => assert(Math.abs(got - want) <= by, `${what}: ${got}, not ${want} ± ${by}`);
const range = v => [Math.min(...v), Math.max(...v)];

const checks = {
    overview({ frames }, p) {
        for (const f of frames) {
            const { id } = read(volts(f, 0), f.rate_hz);
            assert(id.kind === "square" || id.kind === "pwm", id.kind);
            near(id.hz, 1000, 10, "overview Hz");
            // nothing on the lines is taken for a bus
            assert.deepEqual(detect(asTracks(lines(f)), volts(f, 0).length, f.rate_hz), []);
        }
    },
    ringing({ frames }) {
        for (const f of frames) {
            const v = volts(f, 0), [low, high] = range(v);
            assert(low < -0.6 && high > 3.9, `overshoot: ${low} … ${high}`);
            near(read(v, f.rate_hz).id.hz, 20_000, 200, "ringing Hz");
        }
    },
    pwm({ frames }) {
        const duties = new Set();
        for (const f of frames) {
            const { id } = read(volts(f, 0), f.rate_hz);
            assert(id.kind === "pwm" || id.kind === "square", id.kind);
            near(id.hz, 1000, 10, "pwm Hz");
            duties.add(Math.round(id.duty * 10));
        }
        assert(duties.size > 3, "the duty does not breathe: " + [...duties]);
    },
    servo({ frames }) {
        for (const f of frames) {
            const { id } = read(volts(f, 0), f.rate_hz);
            assert.equal(id.kind, "servo");
            near(id.hz, 50, 0.5, "servo Hz");
            assert(id.pulse > 1e-3 && id.pulse < 2e-3, `pulse ${id.pulse}`);
        }
    },
    uart({ frames }) {
        const seen = new Set();
        for (const f of frames) {
            const v = volts(f, 0), { id, setting } = read(v, f.rate_hz);
            assert.equal(id.kind, "uart");
            near(setting.baud, 9600, 100, "baud");
            const text = String.fromCharCode(...uart(v, 1 / f.rate_hz, setting).words.map(w => w.byte));
            const sent = M.UART_TEXTS.find(t => text.startsWith(t));
            assert(sent, `read ${JSON.stringify(text)}`);
            seen.add(sent);
        }
        assert(seen.size >= 3, "one message only");
    },
    i2c({ frames }) {
        const seen = new Set();
        for (const f of frames) {
            const { found, words } = bus(f, "i2c");
            assert.deepEqual(found.pins, [0, 1]);
            const text = words.map(w => w.text);
            assert.deepEqual(text.slice(0, 6), ["start", "48 W", "00", "restart", "48 R", text[5]], text.join(" · "));
            assert(!words.some(w => w.bad), text.join(" · "));
            const degrees = (parseInt(text[5], 16) << 8 | parseInt(text[6], 16)) / 16 * 0.0625;
            assert(M.I2C_DEGREES.includes(degrees), `${degrees} degrees: ${text.join(" · ")}`);
            assert.equal(text[7], "stop");
            seen.add(degrees);
        }
        assert(seen.size > 2, "one reading only");
    },
    spi({ frames }, p) {
        const wired = !p.linesFromAnalog && p.lines.length >= 4;
        let done = 0;
        for (const f of frames) {
            const { found, words } = bus(f, "spi"), got = words.map(w => w.text);
            const want = wired
                ? M.SPI_FLASH.map(([out, back]) => out.map((b, i) => `${b.toString(16).padStart(2, "0")} / ${back[i].toString(16).padStart(2, "0")}`.toUpperCase()))
                : M.SPI_TEXTS.map(t => [...t].map(c => c.charCodeAt(0).toString(16).padStart(2, "0").toUpperCase()));
            assert.deepEqual(found.pins.slice(0, 2), [0, 1], "clock and data");
            assert(want.some(w => w.join() === got.join()), `spi read ${got}`);
            done++;
        }
        assert.equal(done, frames.length);
    },
    can({ frames, play }) {
        assert.equal(play.protocol, "can");
        const seen = new Set();
        for (const f of frames) {
            const got = words("can", lines(f), [0], f.rate_hz), text = got.map(w => w.text);
            assert(!got.some(w => w.bad) && text.includes("ACK") && text.includes("CRC"), text.join(" · "));
            for (const t of text) if (t.startsWith("ID ")) seen.add(t);
        }
        for (const { id } of M.CAN_FRAMES) assert(seen.has(`ID ${id.toString(16).toUpperCase().padStart(3, "0")}`), `no frame ${id}: ${[...seen]}`);
    },
    ir({ frames }) {
        const seen = new Set();
        for (const f of frames) {
            const { id } = read(volts(f, 0), f.rate_hz);
            assert.equal(id.kind, "nec");
            assert(!id.words[0].bad && id.words[0].text.startsWith("addr 00 cmd"), id.words.map(w => w.text).join());
            assert(id.words.some(w => w.text === "repeat"), "no repeat");
            seen.add(id.words[0].byte);
        }
        assert(seen.size > 3);
    },
    onewire({ frames }) {
        for (const f of frames) {
            const { id } = read(volts(f, 0), f.rate_hz);
            assert.equal(id.kind, "onewire", `taken for ${id.kind}`);
            const text = id.words.map(w => w.text);
            assert.deepEqual(text.slice(0, 4), ["RESET", "presence", "CC", "BE"], text.join(" · "));
            const bytes = text.slice(4).map(t => parseInt(t, 16));
            assert.equal(bytes.length, 9, text.join(" · "));
            assert.equal(M.crc8dallas(bytes.slice(0, 8)), bytes[8]);
            assert(M.ONEWIRE_DEGREES.includes((bytes[0] | bytes[1] << 8) / 16));
            assert(!id.coarse, "a pulse under three samples");
        }
    },
    rail({ frames }) {
        for (const f of frames) {
            const v = volts(f, 0), [low, high] = range(v);
            assert(low > 2.4 && low < 2.9 && high < 3.5, `rail ${low} … ${high}`);
        }
        for (const f of frames) assert.notEqual(read(volts(f, 0), f.rate_hz).id.kind, "uart", "the rail is taken for a serial line");
    },
    harmonics({ frames, play }) {
        assert(play.spectrum);
        near(read(volts(frames[0], 0), frames[0].rate_hz).id.hz, 1000, 10, "Hz");
    },
    phase({ frames }) { // the phase itself is the program's to tell ( ph )
        for (const f of frames) assert.equal(list(f).length > 1, true);
    },
    filter({ frames }, p) {
        for (const f of frames) {
            const v = volts(f, 0), [low, high] = range(v), between = v.filter(x => x > 0.5 && x < 2.8).length / v.length;
            assert(low < 0.2 && high > 3.1 && between > 0.2, `filtered ${low} … ${high}, between ${between}`);
            if (list(f).length > 1) { const [a, b] = range(volts(f, 1)); assert(a < 0.1 && b > 3.2, `drive ${a} … ${b}`); }
        }
    },
    charge({ frames }) {
        for (const f of frames) {
            const [low, high] = range(volts(f, 0));
            assert(low < 0.1 && high > 3, `charge ${low} … ${high}`);
        }
    },
    glitch({ profile, real }) {
        const { frames } = captures(profile, real, "glitch", 100, 0.06);
        const odd = frames.filter(f => range(volts(f, 0))[1] > 4).length;
        assert(odd >= 2 && odd <= 6, `${odd} of 100 captures with a glitch`);
    },
    dc({ frames }) {
        for (const f of frames) {
            const { id } = read(volts(f, 0), f.rate_hz);
            assert.equal(id.kind, "steady");
            near(id.level, 2.5, 0.01, "level");
        }
    },
};

let passed = 0;
const failed = [];
for (const driver of drivers)
    for (const link of driver.links) {
        const real = driver.create(link), profile = real.profile;
        useProfile(profile);
        for (const scene of scenesOf(profile)) {
            seed = 7;
            try {
                const got = { ...captures(profile, real, scene.id), profile, real };
                for (const f of got.frames) assert(f.triggered || scene.id === "dc", `${scene.id}: not triggered`);
                checks[scene.id](got, profile);
                passed++;
            } catch (e) {
                failed.push(`${profile.instrument.INSTRUMENT} · ${scene.id}: ${e.message.slice(0, 600)}`);
            }
        }
        const { demo, s } = captures(profile, real, "overview", 2), name = profile.instrument.INSTRUMENT;
        // the meter reads something of every function, in its unit; the counter the frequency of the first input
        const readings = [], counts = [];
        demo.on("meter", r => readings.push(r));
        demo.on("counter", r => counts.push(r));
        demo.on("frame", () => { });
        for (const measures of profile.meter_functions) {
            demo.setMeter({ on: true, measures });
            now += 1000;
            demo.tick();
        }
        assert.equal(readings.length, profile.meter_functions.length, `${name}: meter readings`);
        now += 1000;
        demo.tick();
        if (profile.counter) assert(counts.length && counts.every(c => c.edges > 990 && c.edges < 1010), `${name}: counter`);
        demo.setMeter({ on: false });
        // segments and averaging, where the instrument of the screen has them
        assert.equal(!!demo.sequences, !!real.sequences, `${name}: sequences`);
        if (demo.sequences) {
            const got = [];
            demo.on("frame", f => got.push(f));
            demo.connected = true;
            demo.push(s, true);
            await demo.sequences.acquire({ segments: 8, circular: false, holdoff_s: 0 });
            assert.equal(demo.sequences.captures.length, 8, `${name}: segments`);
            await demo.sequences.show(5);
            assert.equal(got.length, 2);
            await demo.sequences.acquire({ average: 16, positions: 3, holdoff_s: 0 });
            assert.equal(demo.sequences.captures.length, 3, `${name}: averaged`);
        }
        // a data file of a capture opens again
        if (demo.service) {
            const files = (await demo.service.files.list()).files;
            assert.equal(files.length, 2);
            assert.equal(M.readFile(await demo.service.files.read(files[0]), profile).frames.length, 1);
            for (const save of demo.service.files.save)
                if (save.name === "Capture") await save.run();
                else await assert.rejects(save.run());
            assert.equal((await demo.service.files.list()).files.length, 3);
            assert.equal(demo.service.files.save.length, real.service.files.save?.length ?? 0);
        }
    }

if (failed.length) {
    console.error(failed.join("\n\n"));
    console.error(`${failed.length} failed, ${passed} passed`);
    process.exit(1);
}
console.log(`demo: ${passed} scenes of the instruments read as made`);
