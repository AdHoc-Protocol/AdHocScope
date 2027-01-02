// The whole chain without a board: this program - the generated TypeScript - the generated C of the firmware - a
// simulated part on the probes. It checks that the parts are told apart, their pins named and their values met, that
// every pack of the protocol goes there and back, and that a broken line, a killed instrument and refused commands are
// survived. What it cannot check is the electronics: the models of firmware/sim are ideal.
//
//   node build.mjs && node dist/test.mjs
//   node ../docker/run.mjs does the same in a container, and under the sanitizers

import { calibrateJoined, calibrateOpen } from "./core/calibrate.ts";
import { identify, type Found } from "./core/identify.ts";
import { Link, Refused, type CalibrationData, type Counter, type Drive, type Drives, type Line, type Port, type Record_, type Step } from "./core/link.ts";
import { Meter } from "./core/meter.ts";
import { capacitance, esr, inductance, resistance } from "./core/passive.ts";
import { simulator } from "./core/usb.node.ts";
import childProcess, { type ChildProcess } from "node:child_process";
import { rmSync, writeFileSync } from "node:fs";
import { syncBuiltinESMExports } from "node:module";
import { tmpdir } from "node:os";
import path from "node:path";

let failed = 0, passed = 0;

function check(name: string, ok: boolean, got: string): void {
    if (ok) passed++;
    else { failed++; console.log(`FAIL  ${name}: ${got}`); }
}
const near = (name: string, got: number, want: number, share: number) =>
    check(name, Math.abs(got - want) <= share * want, `${got} instead of ${want}`);

async function on(parts: string, job: (m: Meter) => Promise<void>): Promise<void> {
    const link = new Link();
    link.onFailure = why => check(parts, false, why.message);
    try {
        await link.connect(simulator(parts.split(" ")));
        await job(new Meter(link));
    } catch (e) {
        check(parts, false, (e as Error).message);
    }
    await link.disconnect();
}

/** `pins`: the role of TP1, TP2, TP3, "" - not named. */
function named(parts: string, found: Found[], kind: string, pins: string[]): void {
    const f = found[0];
    check(parts + " kind", found.length === 1 && f.kind === kind, found.map(x => x.title).join(" + "));
    const got = [0, 1, 2].map(p => f?.pins.find(x => x.probe === p)?.role ?? "");
    check(parts + " pins", got.join() === pins.join(), got.join());
}

const calibration = path.join(tmpdir(), `tester-sim-test-${process.pid}.cal`);
process.env.TESTER_SIM_CAL = calibration;
rmSync(calibration, { force: true });
await on("R:1:2:0.001 R:2:3:0.001", m => calibrateJoined(m));
await on("F:1000", m => calibrateOpen(m));

for (const ohm of [1, 10, 100, 600, 4700, 30e3, 220e3, 1e6, 10e6])
    await on(`R:1:2:${ohm}`, async m => near(`R ${ohm}`, await resistance(m, 0, 1), ohm, ohm < 5 ? 0.05 : 0.005));
for (const [farads, ohm] of [[22e-12, 0], [470e-12, 0], [47e-9, 0], [1e-6, 0.5], [100e-6, 1], [470e-6, 0.2], [4700e-6, 0.1]]) {
    await on(`C:1:2:${farads}:${ohm || 0.01}`, async m => {
        near(`C ${farads}`, (await capacitance(m, 0, 1)).farads, farads, 0.03);
        if (farads > 0.5e-6) near(`ESR of ${farads}`, await esr(m, 0, 1), ohm, 0.15);
    });
}
for (const [henries, ohm] of [[100e-6, 0.3], [1e-3, 8], [10e-3, 30]])
    await on(`L:1:2:${henries}:${ohm}`, async m => near(`L ${henries}`, await inductance(m, 0, 1), henries, 0.2));

const cases: [string, string, string[]][] = [
    ["R:1:3:1000", "resistor", ["lead", "", "lead"]],
    ["C:2:3:47e-6", "capacitor", ["", "+", "−"]],
    ["L:1:2:1e-3:8", "inductor", ["lead", "lead", ""]],
    ["D:3:1", "diode", ["cathode", "", "anode"]],
    ["LED:2:3", "diode", ["", "anode", "cathode"]],
    ["NPN:1:2:3:250", "bjt", ["base", "collector", "emitter"]],
    ["NPN:3:1:2:80", "bjt", ["collector", "emitter", "base"]],
    ["PNP:2:3:1:150", "bjt", ["emitter", "base", "collector"]],
    ["NMOS:1:2:3:1.8", "mosfet", ["gate", "drain", "source"]],
    ["PMOS:3:1:2:1.5", "mosfet", ["drain", "source", "gate"]],
    ["NJFET:1:2:3:1.5", "jfet", ["gate", "drainSource", "sourceDrain"]],
    ["PJFET:2:1:3:2.0", "jfet", ["drainSource", "gate", "sourceDrain"]],
    ["SCR:3:1:2", "thyristor", ["anode", "cathode", "control"]],
    ["TRIAC:1:2:3", "triac", ["control", "T2", "T1"]],
    ["R:1:2:1000 R:2:3:3300", "potentiometer", ["end", "wiper", "end"]],
];
for (const [parts, kind, pins] of cases) await on(parts, async m => named(parts, await identify(m), kind, pins));

await on("D:1:2 R:2:3:470", async m => {
    const found = await identify(m);
    check("diode and resistor", found.map(f => f.kind).join() === "diode,resistor", found.map(f => f.title).join(" + "));
});
await on("F:1000", async m => {
    const found = await identify(m);
    check("empty probes", found[0].kind === "none", found.map(f => f.title).join(" + "));
});

for (const hz of [50, 1000, 123456, 8e6, 100e6]) {
    await on(`F:${hz}:0.25`, async m => {
        let got = 0;
        m.link.onCounter = r => { if (r.periods) got = r.periods * r.timer_hz / r.span_ticks; };
        await m.link.counter(true, 100);
        for (let k = 0; k < 300 && !got; k++) await new Promise(r => setTimeout(r, 20));
        await m.link.counter(false);
        near(`counter ${hz}`, got, hz, 0.001);
    });
}

// ================================================================================================ the link itself

// what no call caught: an error thrown inside the client, out of reach of its caller
const thrown: string[] = [];
process.on("uncaughtException", e => thrown.push(e.message));
process.on("unhandledRejection", e => thrown.push(String((e as Error).message ?? e)));

// the helpers of the open lines: the last one to kill as a pulled cable would, and none may be left
let spawned: ChildProcess | undefined;
const running = new Set<ChildProcess>();
const spawn = childProcess.spawn;
childProcess.spawn = ((...a: Parameters<typeof spawn>) => {
    const child = spawned = spawn(...a);
    running.add(child);
    child.on("exit", () => running.delete(child));
    return child;
}) as typeof spawn;
syncBuiltinESMExports();

/** The port of the simulator with a hand on its bytes, both ways. */
interface Tap {
    port: Port;
    line?: Line;                                    // to the instrument, past the client
    receive(bytes: Uint8Array): void;               // to the client, as if from the instrument
    hold: boolean;                                  // what the client sends is kept in `held`, the instrument gets nothing
    held: Uint8Array[];
    deaf: boolean;                                  // what the instrument sends is lost
    piece: number;                                  // 0 - as it comes; else both ways in pieces of so many bytes, each on a turn of its own
}

function tap(parts: string): Tap {
    const port = simulator(parts.split(" ")), queue: (() => void)[] = [];
    const turn = () => { queue.shift()!(); if (queue.length) setImmediate(turn); };
    const inPieces = (bytes: Uint8Array, to: (b: Uint8Array) => void) => {
        if (!t.piece) return to(bytes);
        if (!queue.length) setImmediate(turn);
        for (let at = 0; at < bytes.length; at += t.piece) {
            const piece = bytes.slice(at, at + t.piece);
            queue.push(() => to(piece));
        }
    };
    const t: Tap = {
        hold: false, deaf: false, piece: 0, held: [],
        receive: () => { },
        port: {
            async open(receive, gone) {
                t.receive = receive;
                const line = await port.open(b => { if (!t.deaf) inPieces(b, receive); }, gone);
                t.line = line;
                return {
                    send: b => { if (t.hold) t.held.push(b.slice()); else inPieces(b, x => line.send(x)); },
                    close: () => line.close(),
                };
            },
        },
    };
    return t;
}

const sleep = (ms: number) => new Promise<void>(r => setTimeout(r, ms));
const tick = () => new Promise<void>(r => setImmediate(r));
async function until(what: () => boolean, ms: number): Promise<boolean> {
    for (const end = Date.now() + ms; !what() && Date.now() < end;) await sleep(5);
    return what();
}
/** The error a call ends with; "" - it succeeded. */
const reason = (p: Promise<unknown>): Promise<Error | ""> => p.then(() => "" as const, e => e as Error);
const text = (e: Error | "") => e === "" ? "done" : e.message;
/** A refusal of the instrument: 0 - bad request, 1 - probe live, 2 - busy, 3 - flash. */
const refusedWith = (name: string, e: Error | "", code: number) => check(name, e instanceof Refused && e.code === code, text(e));

interface Session { link: Link; tap: Tap; said: string[]; ups: boolean[]; }

async function session(name: string, parts: string, job: (s: Session) => Promise<void>): Promise<void> {
    const s: Session = { link: new Link(), tap: tap(parts), said: [], ups: [] };
    s.link.onFailure = why => s.said.push(why.message);
    s.link.onLink = up => s.ups.push(up);
    let timer: ReturnType<typeof setTimeout> | undefined;
    try {
        await Promise.race([
            (async () => { await s.link.connect(s.tap.port); await job(s); })(),
            new Promise((_, no) => timer = setTimeout(() => no(new Error("hung for 90 s")), 90000)),
        ]);
    } catch (e) {
        check(name, false, (e as Error).message);
    }
    clearTimeout(timer);
    await s.link.disconnect();
    check(name + ": nothing thrown outside the calls", thrown.length === 0, thrown.splice(0).join("; "));
}

/** The bytes the client puts on the line for one command, to be sent again by hand. */
async function bytesOf(job: (link: Link) => Promise<unknown>): Promise<Uint8Array> {
    const link = new Link(), t = tap("R:1:2:1000");
    await link.connect(t.port);
    t.hold = true;
    const gone = reason(job(link));
    await until(() => t.held.length > 0, 1000);
    await link.disconnect();
    await gone;
    return new Uint8Array(Buffer.concat(t.held));
}

// ------------------------------------------------------------------------------------------------ drives and circuits

const Z_: Drive = { r100: 0, r680: 0, r470k: 0 };
const H100_: Drive = { r100: 2, r680: 0, r470k: 0 }, L100_: Drive = { r100: 1, r680: 0, r470k: 0 };
const H680_: Drive = { r100: 0, r680: 2, r470k: 0 }, L680_: Drive = { r100: 0, r680: 1, r470k: 0 };
const H470_: Drive = { r100: 0, r680: 0, r470k: 2 }, L470_: Drive = { r100: 0, r680: 0, r470k: 1 };
const analog = (dac: number): Drive => ({ r100: 0, r680: 0, r470k: 3, dac });
const step = (drive: Drives, extra: Partial<Step> = {}): Step => ({ drive, settle_us: 100, averages: 64, sample: 4, buffered: false, ...extra });

/** The voltages of the three probes with resistors only between them, by the numbers of firmware/sim/hw_sim.c. */
function solve(drive: Drives, resistors: [number, number, number][]): number[] {
    const g = [[0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0]];        // conductances and, last, the currents of the sources
    drive.forEach((d, p) => [d.r100, d.r680, d.r470k].forEach((what, s) => {
        if (!what) return;
        const ohm = [100.4, 680.3, 470200][s] + (what === 2 ? 35 : what === 1 ? 20 : 12000);
        g[p][p] += 1 / ohm;
        g[p][3] += (what === 2 ? 3.3 : what === 3 ? d.dac! / 4095 * 3.3 : 0) / ohm;
    }));
    for (const [a, b, ohm] of resistors) {
        g[a][a] += 1 / ohm; g[b][b] += 1 / ohm;
        g[a][b] -= 1 / ohm; g[b][a] -= 1 / ohm;
    }
    for (let c = 0; c < 3; c++)
        for (let r = 0; r < 3; r++)
            if (r !== c) {
                const m = g[r][c] / g[c][c];
                for (let k = c; k < 4; k++) g[r][k] -= m * g[c][k];
            }
    return g.map((row, p) => row[3] / row[p]);
}
/** The reading of a voltage, sixteenths of a code; `offset` - codes of the follower. */
const reading = (v: number, offset = 0) => Math.min(4095, Math.max(0, v / 3.3 * 4095 + offset)) * 16;
const FOLLOWER = [3, -2, 4];

// ------------------------------------------------------------------------------------------------ GetState and the calibration

const FIELDS: (keyof CalibrationData)[] = ["pin_low_ohm", "pin_high_ohm", "r100_ohm", "r680_ohm", "r470k_ohm", "follower_offset", "lead_ohm", "c0_pf", "esr_zero_ohm"];
// every number its own, most of them not exact in a float32
const written = Object.fromEntries(FIELDS.map((name, f) => [name, [0, 1, 2].map(p => f === 5 ? -1.5 - p : f * 100 + p + 0.1)])) as unknown as CalibrationData;
const same = (name: string, got: CalibrationData | undefined, want: (field: keyof CalibrationData, p: number) => number) => {
    const bad = FIELDS.flatMap(f => [0, 1, 2].filter(p => got?.[f]?.[p] !== want(f, p)).map(p => `${f}[${p}] = ${got?.[f]?.[p]}`));
    check(name, bad.length === 0 && FIELDS.every(f => got?.[f]?.length === 3), bad.join(", ") || "wrong lengths");
};
const rounded = (f: keyof CalibrationData, p: number) => Math.fround(written[f][p]);

rmSync(calibration, { force: true });
await session("state", "R:1:2:1000", async ({ link, ups }) => {
    const i = link.info!;
    check("info version", i.major >= 1, `${i.major}.${i.minor}.${i.patch}`);
    check("info uid", i.uid === "000000510000001a00000001", i.uid);
    check("info crystal", i.hse_hz === 8e6, String(i.hse_hz));
    check("info supply", i.vdda_mv === 3300, String(i.vdda_mv));
    same("an empty calibration", link.calibration, () => 0);
    check("link up", link.connected && ups.join() === "true", ups.join());
    await link.writeCalibration(written);
    same("calibration as the instrument answers", link.calibration, rounded);
    await link.getState();
    same("calibration read again", link.calibration, rounded);
    await link.disconnect();
    check("link down", !link.connected && ups.join() === "true,false", ups.join());
});
await session("kept", "R:1:2:1000", async ({ link }) => same("calibration after a restart of the instrument", link.calibration, rounded));
writeFileSync(calibration, new Uint8Array(5));
await session("short file", "R:1:2:1000", async ({ link }) => same("a broken record of the calibration is an empty one", link.calibration, () => 0));

process.env.TESTER_SIM_CAL = path.join(tmpdir(), `no-folder-${process.pid}`, "tester.cal");
await session("flash", "R:1:2:1000", async ({ link, said }) => {
    const e = await reason(link.writeCalibration(written));
    await sleep(100);
    check("a calibration that was not written is an error of the call", e instanceof Refused && e.code === 3, `the call: ${text(e)}; onFailure: ${said.join()}`);
    await link.getState();
    check("the link after a failed write", link.connected, "down");
});
process.env.TESTER_SIM_CAL = calibration;
rmSync(calibration, { force: true });

// ------------------------------------------------------------------------------------------------ ProbeRun

const CHOICES = (k: number): Drive[] => [Z_, H100_, L100_, H680_, L680_, H470_, L470_, analog(k * 132), { r100: 2, r680: 1, r470k: 0 }, { r100: 0, r680: 1, r470k: 2 }, analog(4095)];
// 32 states, all different, of all three probes
const many = Array.from({ length: 32 }, (_, k) => {
    const c = CHOICES(k), drive: Drives = [c[(k * 7 + 3) % c.length], c[(k * 5 + 1) % c.length], c[(k * 3 + 7) % c.length]];
    if (drive.every(d => d === Z_)) drive[0] = H680_;
    return step(drive, { sample: k % 8, buffered: k % 4 === 3, settle_us: 100 + k });
});
const CHAIN: [number, number, number][] = [[0, 1, 1000], [1, 2, 3300]];
const ONE: [number, number, number][] = [[0, 1, 1000]];
function readingsMatch(name: string, codes: ArrayLike<number>[], steps: Step[], resistors: [number, number, number][], most = 24): void {
    let worst = 0, where = "";
    steps.forEach((s, k) => solve(s.drive, resistors).forEach((v, p) => {
        const want = reading(v, s.buffered ? FOLLOWER[p] : 0), off = Math.abs(codes[p][k] - want);
        if (!(off <= worst)) { worst = off; where = `step ${k} TP${p + 1} reads ${codes[p][k]}, the circuit gives ${want.toFixed(0)}`; }
    }));
    check(name, codes.every(c => c.length === steps.length) && worst <= most, `${codes.map(c => c.length).join("/")} readings; ${where}`);
}

await session("probe run", "R:1:2:1000 R:2:3:3300", async ({ link }) => {
    readingsMatch("32 states of a ProbeRun against the circuit", await link.probeRun(many), many, CHAIN);
    readingsMatch("the same 32 states again", await link.probeRun(many), many, CHAIN);
    for (const averages of [1, 4096]) {
        const one = [step([H680_, L680_, Z_], { averages })];
        readingsMatch(`averages ${averages}`, await link.probeRun(one), one, CHAIN, averages === 1 ? 96 : 24);
    }
});

await session("settle", "C:1:2:1e-6", async ({ link }) => {
    const [a] = await link.probeRun([
        step([L100_, L100_, Z_], { settle_us: 5000 }), step([H680_, L680_, Z_], { settle_us: 50, sample: 0 }),
        step([H680_, L680_, Z_], { settle_us: 20000, sample: 0 }),
    ]);
    check("settle_us is waited", a[1] < reading(2.3) && a[2] > reading(3.25), `${a[1]} then ${a[2]}`);
});

// ------------------------------------------------------------------------------------------------ TransientRun

const charge: Record_ = {
    before: [L680_, L680_, Z_], after: [H680_, L680_, Z_], back: [L680_, L680_, Z_], settle_us: 20000, sample: 4, buffered: false,
    period_ticks: 1001, delay_ticks: 300, pre: 8, back_at: 600, points: 1024, repeats: 1,
};
/** 1 uF between TP1 and TP2: the voltages of the three probes at point j of `charge`, as the circuit has them. */
function charged(j: number): number[] {
    const T = 1004, up = (680.3 + 35) + (680.3 + 20), down = 2 * (680.3 + 20), C = 1e-6;
    const t = ((j - charge.pre + 1) * T - charge.delay_ticks) / 170e6, back = (charge.back_at - charge.pre) * T / 170e6;
    if (t < 0) return [0, 0, 0];
    if (t < back) {
        const i = 3.3 / up * Math.exp(-t / (up * C));
        return [3.3 - i * (680.3 + 35), i * (680.3 + 20), 0];
    }
    const left = 3.3 * (1 - Math.exp(-back / (up * C))) * Math.exp(-(t - back) / (down * C));
    return [left / down * (680.3 + 20), 0, 0];      // TP2 goes below ground: it reads 0
}

await session("record", "C:1:2:1e-6", async ({ link }) => {
    const spread = async (repeats: number, most: number) => {
        const got = await link.transient({ ...charge, repeats });
        check(`record x${repeats}: head`, got.period_ticks === 1004 && got.delay_ticks === 300 && got.pre === 8, `${got.period_ticks} ${got.delay_ticks} ${got.pre}`);
        let worst = 0, where = "", sum = 0, n = 0;
        for (let j = 0; j < charge.points; j++) {
            const v = charged(j);
            for (let p = 0; p < 2; p++) {
                const off = got.codes[p][j] - reading(v[p]);
                if (!(Math.abs(off) <= worst)) { worst = Math.abs(off); where = `point ${j} TP${p + 1} reads ${got.codes[p][j]}, the circuit gives ${reading(v[p]).toFixed(0)}`; }
                if (reading(v[p]) > 100) { sum += off * off; n++; }
            }
        }
        check(`record x${repeats}: 1024 points against the circuit, with the switch back`, got.codes.every(c => c.length === 1024) && worst <= most, `${got.codes.map(c => c.length).join("/")} points; ${where}`);
        check(`record x${repeats}: the floating probe reads nothing`, got.codes[2].every(c => c < 80), String(Math.max(...got.codes[2])));
        return Math.sqrt(sum / n);
    };
    const one = await spread(1, 120), sixteen = await spread(16, 60);
    check("repeats are averaged", one > 8 && sixteen < one / 2, `rms ${one.toFixed(1)} with 1, ${sixteen.toFixed(1)} with 16`);

    const followed = await link.transient({ ...charge, buffered: true });
    const low = followed.codes[2].reduce((s, c) => s + c, 0) / 1024;
    check("record through the followers", Math.abs(low - FOLLOWER[2] * 16) < 8, `TP3 reads ${low.toFixed(0)} on the average`);

    // the client hands out the arrays where they were received: the next reply must not be written over them
    const kept = followed.codes.map(c => c.slice());
    const plain = await link.transient({ ...charge, back: undefined, back_at: 0, points: 2, pre: 1 });
    check("record of 2 points, no switch back", plain.codes.every(c => c.length === 2), plain.codes.map(c => c.length).join("/"));
    check("a record stays as it was when the next one comes", followed.codes.every((c, p) => c.length === kept[p].length && c.every((x, i) => x === kept[p][i])), "it changed");
});

await session("record repeats", "R:1:2:1000", async ({ link }) => {
    const got = await link.transient({ before: [H100_, Z_, Z_], after: [H100_, Z_, Z_], settle_us: 0, sample: 0, buffered: false, period_ticks: 68, delay_ticks: 1, pre: 1, back_at: 0, points: 2, repeats: 10000 });
    const all = [...got.codes[0], ...got.codes[1]];
    check("10000 repeats of a full scale do not overflow", all.length === 4 && all.every(c => c > 65500 && c <= 65520), all.join());
});

// ------------------------------------------------------------------------------------------------ what is refused

await session("refused", "R:1:2:1000", async ({ link, said }) => {
    const base: Record_ = { before: [L680_, Z_, Z_], after: [H680_, Z_, Z_], settle_us: 100, sample: 4, buffered: false, period_ticks: 1000, delay_ticks: 100, pre: 4, back_at: 0, points: 16, repeats: 1 };
    const back: Drives = [L680_, Z_, Z_], hundred: Drive = { r100: 3, r680: 0, r470k: 0 };
    const bad: [string, Partial<Record_>][] = [
        ["a period shorter than the conversion", { period_ticks: 244, delay_ticks: 1 }],
        ["delay 0", { delay_ticks: 0 }],
        ["a delay of a whole period", { delay_ticks: 1000 }],
        ["a floating pin that starts to drive", { after: [H680_, L680_, Z_] }],
        ["a driving pin that starts to float", { after: [Z_, Z_, Z_] }],
        ["a switch of an analog pin", { before: [L680_, analog(100), Z_], after: [H680_, H470_, Z_] }],
        ["a switch back that floats", { back: [Z_, Z_, Z_], back_at: 8 }],
        ["analog behind 100 ohm", { before: [hundred, L680_, Z_], after: [hundred, H680_, Z_] }],
        ["pre at the end", { pre: 16 }],
        ["back_at at pre", { back, back_at: 4 }],
        ["back_at at the end", { back, back_at: 16 }],
        ["1 point", { points: 1, pre: 0 }],
        ["1025 points", { points: 1025 }],
        ["longer than 20 s", { period_ticks: 212500004 }],
    ];
    for (const [what, change] of bad) refusedWith(`record refused: ${what}`, await reason(link.transient({ ...base, ...change })), 0);
    const good: [string, Partial<Record_>][] = [
        ["the shortest period", { period_ticks: 245, delay_ticks: 247 }],
        ["pre at the last point", { pre: 15 }],
        ["back_at at the last point", { back, back_at: 15 }],
        ["20 s long", { period_ticks: 212500000 }],
    ];
    for (const [what, change] of good) {
        const e = await reason(link.transient({ ...base, ...change }));
        check(`record taken: ${what}`, e === "", text(e));
    }
    refusedWith("probe run refused: no steps", await reason(link.probeRun([])), 0);
    refusedWith("probe run refused: analog behind 680 ohm", await reason(link.probeRun([step([{ r100: 0, r680: 3, r470k: 0 }, Z_, Z_])])), 0);
    refusedWith("probe run refused: the last of 32 steps is wrong", await reason(link.probeRun([...many.slice(0, 31), step([hundred, Z_, Z_])])), 0);
    readingsMatch("a run after the refused ones", await link.probeRun(many), many, ONE);
    check("a refusal of a call is not told twice", said.length === 0, said.join());
});

await session("33 steps", "R:1:2:1000", async ({ link }) => {
    const e = await reason(link.probeRun([...many, many[0]]));
    check("33 steps are refused by the call itself", e !== "" && e.message !== "noAnswer" && thrown.length === 0, `the call: ${text(e)}; thrown outside: ${thrown.join()}`);
    thrown.length = 0;
    const after = await reason(link.getState());
    check("the link after 33 steps", after === "", text(after));
});

// ------------------------------------------------------------------------------------------------ Discharge

await session("discharge", "C:1:2:100e-6", async ({ link }) => {
    const [a] = await link.probeRun([step([H100_, L100_, Z_], { settle_us: 100000 })]);
    check("the capacitor was charged", a[0] > reading(3.0), String(a[0]));
    const d = await link.discharge();
    check("discharged: nothing left", d.mv.every(v => v < 10), d.mv.join());
    check("discharged: the time is told", d.took_ms > 1 && d.took_ms < 12000, String(d.took_ms));
    // grounded at both ends each shows half of what is left, one of them below ground: the capacitor itself is asked,
    // with one end grounded, whichever way round it was charged
    const [e] = await link.probeRun([step([Z_, L680_, Z_], { settle_us: 1000 })]);
    check("the capacitor is empty", e[0] < reading(0.012), String(e[0]));
    await link.probeRun([step([L100_, H100_, Z_], { settle_us: 100000 })]);
    await link.discharge();
    const [, f] = await link.probeRun([step([L680_, Z_, Z_], { settle_us: 1000 })]);
    check("the capacitor charged the other way round is empty", f[0] < reading(0.012), String(f[0]));
});
await session("discharge of nothing", "R:1:2:1000", async ({ link }) => {
    const d = await link.discharge();
    check("empty probes are discharged at once", d.mv.every(v => v < 10) && d.took_ms < 20, `${d.mv.join()} ${d.took_ms} ms`);
});
await session("live probe", "C:1:2:1", async ({ link }) => {
    await link.probeRun([step([H100_, L100_, Z_], { settle_us: 10_000_000 })]);
    const started = Date.now();
    refusedWith("a voltage that does not go", await reason(link.discharge()), 1);
    console.log(`note: 12 s of the instrument pass here in ${((Date.now() - started) / 1000).toFixed(1)} s`);
    const e = await reason(link.getState());
    check("the link after a live probe", e === "", text(e));
});

// ------------------------------------------------------------------------------------------------ CounterSetup, CounterReading

await session("counter", "F:1000:0.25", async ({ link }) => {
    const got: Counter[] = [];
    link.onCounter = r => got.push(r);
    await link.counter(true, 100);
    await until(() => got.filter(r => r.periods).length >= 8, 5000);
    const full = got.filter(r => r.periods);
    check("readings come one after another", full.length >= 8, `${got.length} readings`);
    check("each tells the frequency", full.every(r => Math.abs(r.periods * r.timer_hz / r.span_ticks - 1000) < 1), full.map(r => (r.periods * r.timer_hz / r.span_ticks).toFixed(1)).join());
    check("the gate is kept", full.every(r => r.span_ticks >= 8.5e6 && r.span_ticks <= 34e6), full.map(r => r.span_ticks).join());
    check("the duty of the signal", full.some(r => r.cycle_ticks && Math.abs(r.high_ticks / r.cycle_ticks - 0.25) < 0.001), full.map(r => `${r.high_ticks}/${r.cycle_ticks}`).join());
    // other commands go while the counter streams
    const codes = await link.probeRun(many);
    check("a run while the counter streams", codes[0].length === 32, String(codes[0].length));
    await link.counter(false);
    const at = got.length;
    await sleep(300);
    check("the stream ends with counter off", got.length - at <= 1, `${got.length - at} more`);
});
await session("no signal", "R:1:2:1000", async ({ link }) => {
    const got: Counter[] = [];
    link.onCounter = r => got.push(r);
    await link.counter(true, 100);
    await until(() => got.length > 0, 8000);
    check("no signal is told", got.length > 0 && got[0].periods === 0, got.length ? `periods ${got[0].periods}` : "nothing");
    await link.counter(false);
});

// ------------------------------------------------------------------------------------------------ Restart, Bootloader

for (const [what, send] of [["restart", (l: Link) => l.restart()], ["bootloader", (l: Link) => l.bootloader()]] as const)
    await session(what, "R:1:2:1000", async ({ link, said, ups }) => {
        send(link);
        check(`${what}: the instrument leaves`, await until(() => !link.connected, 3000), "still connected");
        check(`${what}: the program is told`, said.length === 1 && ups.join() === "true,false", `${said.join()} ${ups.join()}`);
        const e = await reason(link.getState());
        check(`${what}: a command without the instrument`, text(e) === "notConnected", text(e));
        await link.connect(tap("R:1:2:1000").port);
        readingsMatch(`${what}: connected again`, await link.probeRun(many), many, ONE);
    });

// ------------------------------------------------------------------------------------------------ a broken line

// a record that lasts: enough to break the line in the middle of it
const long: Record_ = { ...charge, settle_us: 0, repeats: 10000 };

await session("disconnect in a run", "C:1:2:1e-6", async ({ link, said }) => {
    const first = reason(link.transient(long)), second = reason(link.probeRun(many));
    await sleep(200);
    const started = Date.now();
    await link.disconnect();
    check("closing in a run is quick", Date.now() - started < 400 && await until(() => running.size === 0, 100), `${Date.now() - started} ms, ${running.size} alive`);
    check("the run ends with the link", text(await first) === "disconnected", text(await first));
    check("the waiting command ends too", text(await second) === "notConnected", text(await second));
    check("a disconnect that was asked for is no failure", said.length === 0, said.join());
    await link.connect(tap("R:1:2:1000").port);
    readingsMatch("connected again after a disconnect", await link.probeRun(many), many, ONE);
});

await session("killed instrument", "C:1:2:1e-6", async ({ link, said, ups }) => {
    await link.writeCalibration(written);
    const victim = spawned!;
    const first = reason(link.transient(long));
    await sleep(200);
    victim.kill("SIGKILL");
    check("the run ends when the instrument is gone", text(await first) === "disconnected", text(await first));
    check("the program is told of it", said.length === 1 && ups.join() === "true,false" && !link.connected, `${said.join()} ${ups.join()}`);
    await link.connect(tap("C:1:2:1e-6").port);
    same("the calibration is there after a kill", link.calibration, rounded);
    const got = await link.transient(charge);
    check("a record after a kill", got.codes[0].length === 1024, String(got.codes[0].length));
});
rmSync(calibration, { force: true });

await session("no reply", "R:1:2:1000", async ({ link, tap: t }) => {
    t.deaf = true;
    const started = Date.now(), e = await reason(link.getState()), ms = Date.now() - started;
    check("a silent instrument", text(e) === "noAnswer" && ms >= 1900 && ms < 3000, `${text(e)} after ${ms} ms`);
    t.deaf = false;
    const again = await reason(link.getState());
    check("the command repeated", again === "", text(again));
});

await session("command before the line", "R:1:2:1000", async () => {
    const idle = new Link(), e = await reason(idle.getState());
    check("a command before connect", text(e) === "notConnected", text(e));
    idle.restart();
    await idle.disconnect();
});

await session("in pieces", "R:1:2:1000 R:2:3:3300", async ({ link, tap: t, said }) => {
    t.piece = 1;
    await link.writeCalibration(written);
    same("calibration byte by byte, both ways", link.calibration, rounded);
    readingsMatch("32 states byte by byte", await link.probeRun(many), many, CHAIN);
    t.piece = 7;
    const got = await link.transient({ ...charge, settle_us: 100 });
    check("1024 points in pieces of 7 bytes", got.codes.every(c => c.length === 1024), got.codes.map(c => c.length).join("/"));
    check("no failure in pieces", said.length === 0, said.join());
});

await session("late done", "R:1:2:1000", async ({ link, tap: t }) => {
    t.piece = 1;
    await link.writeCalibration(written);
    t.hold = true;                                  // the next command never reaches the instrument
    const e = await reason(link.counter(true, 100));
    check("a reply left over from the command before is not taken for the next one", text(e) === "noAnswer", `counter() ${e === "" ? "succeeded without being sent" : e.message}`);
});
rmSync(calibration, { force: true });

// Bytes of a pack number that does not exist: the instrument drops them and goes on. ( A head of a pack without its
// rest is another matter: the stream has no frames, so it takes the bytes of the commands after it until the program
// connects again. )
const JUNK = new Uint8Array(200).fill(0xFF);

await session("junk to the instrument", "C:1:2:1e-6", async ({ link, tap: t, said }) => {
    let answered = 0;
    for (let i = 0; i < 100; i++) {
        t.line!.send(JUNK.subarray(0, 1 + i * 2));
        answered += await reason(link.getState()) === "" ? 1 : 0;
    }
    check("100 times junk, each followed by a command that is taken", answered === 100, `${answered} of 100`);

    const running_ = link.transient({ ...charge, repeats: 100 });
    for (let i = 0; i < 5; i++) {
        await sleep(20);
        t.line!.send(JUNK);
    }
    const got = await running_;
    check("junk in a run does not disturb it", got.codes.every(c => c.length === 1024) && Math.abs(got.codes[0][charge.pre] - reading(charged(charge.pre)[0])) < 60, `${got.codes[0][charge.pre]} at the switch`);
    check("nothing to tell of the junk", said.length === 0, said.join());
});

await session("junk to the client", "R:1:2:1000", async ({ link, tap: t, said }) => {
    t.receive(new Uint8Array(200).fill(0xFF));
    await sleep(50);
    const told = said.join(), up = link.connected, e = await reason(link.getState());
    // it must not stay deaf: either the link is dropped and said so, or the next command goes through
    check("the client after junk", up ? e === "" : told !== "", `connected ${up}, told "${told}", next command: ${text(e)}`);
    await link.connect(tap("R:1:2:1000").port);
    check("the client connected again after junk", link.connected && link.info !== undefined, "no");
});

await session("bad start", "R:1:2:1000", async ({ link }) => {
    const said: string[] = [];
    link.onFailure = why => said.push(why.message);
    const e = await reason(link.connect(tap("XX:1:2").port));
    await until(() => said.length > 0, 1000);
    check("an instrument that dies at once, its last words told", e !== "" && !link.connected && said.join().includes("tester-sim: "), `${text(e)}; ${said.join()}`);
});

await session("connect twice", "R:1:2:1000", async ({ link, said }) => {
    const a = tap("R:1:2:1000"), b = tap("R:1:2:1000");
    await Promise.all([link.connect(a.port), link.connect(b.port)]);
    check("two connects, the second wins", link.connected && await until(() => running.size === 1, 1000), `${running.size} instruments alive`);
    const twice = tap("R:1:2:1000");
    await Promise.all([link.connect(twice.port), link.connect(twice.port)]);
    await link.disconnect();
    check("one port connected twice at once leaves no line open", await until(() => running.size === 0, 1000), `${running.size} instruments alive after disconnect`);
    check("no failures of it", said.length === 0, said.join());
    for (const child of running) child.kill();
});

// ------------------------------------------------------------------------------------------------ commands repeated and crossing

await session("repeated", "R:1:2:1000 R:2:3:3300", async ({ link, tap: t, said }) => {
    let good = 0;
    for (let i = 0; i < 100; i++) good += (await link.probeRun(many))[2].length === 32 ? 1 : 0;
    check("100 runs one after another", good === 100, String(good));

    const steps = Array.from({ length: 20 }, (_, i) => [step([analog(200 * i), Z_, L680_], { settle_us: 1000 })]);
    const all = await Promise.all(steps.map(s => link.probeRun(s)));
    all.forEach((codes, i) => readingsMatch(`asked at once, reply ${i} is its own`, codes, steps[i], CHAIN));

    (link as unknown as { id: number }).id = 0xFFFD;
    for (let i = 0; i < 5; i++) {
        const e = await reason(link.discharge());
        check(`command ${i} around the wrap of the number`, e === "", text(e));
    }

    t.hold = true;
    const one = link.probeRun(many);
    await until(() => t.held.length > 0, 1000);
    const bytes = new Uint8Array(Buffer.concat(t.held));
    t.hold = false;
    t.line!.send(bytes);
    readingsMatch("a command put on the line by hand", await one, many, CHAIN);
    for (let i = 0; i < 3; i++) {
        t.line!.send(bytes);                                    // the same command again: its reply is nobody's
        await sleep(100);
    }
    const two = [step([H680_, Z_, L680_])];
    readingsMatch("the replies left over are dropped", await link.probeRun(two), two, CHAIN);
    check("nothing to tell of it", said.length === 0, said.join());
});

// the client sends one command at a time: what crosses is put on the line by hand
const otherRun = await bytesOf(l => l.probeRun([step([H680_, L680_, Z_])]));
const otherRecord = await bytesOf(l => l.transient({ ...charge, points: 16, back: undefined, back_at: 0 }));
const otherCalibration = await bytesOf(l => l.writeCalibration(written));
const stop = await bytesOf(l => l.discharge());

await session("busy", "R:1:2:1000 R:2:3:3300", async ({ link, tap: t, said }) => {
    const slow = many.map(s => ({ ...s, settle_us: 20000 }));
    for (let i = 0; i < 3; i++) await link.probeRun(many);      // so the numbers differ from those of the bytes by hand
    for (const [what, bytes] of [["ProbeRun", otherRun], ["TransientRun", otherRecord]] as const) {
        const under = link.probeRun(slow);
        await tick();
        t.line!.send(bytes);
        readingsMatch(`the run goes on after a ${what} on top of it`, await under, slow, CHAIN);
        await until(() => said.length > 0, 1000);
        const told = said.splice(0).join();
        check(`a ${what} on top of a run is Busy`, told === new Refused(2).message, told || "no refusal");
    }
    const under = reason(link.probeRun(slow));
    await tick();
    t.line!.send(otherCalibration);
    const e = await under;
    await sleep(100);
    console.log(`note: a calibration on top of a run is refused Busy with no number; the running call ends with "${text(e)}"`);
    await link.getState();
    same("a calibration on top of a run is not taken", link.calibration, () => 0);
});

await session("stop", "C:1:2:1e-6", async ({ link, tap: t, said }) => {
    for (let i = 0; i < 3; i++) await link.probeRun([step([Z_, Z_, L680_])]);
    const stopped = reason(link.transient(long));
    await sleep(100);
    t.line!.send(stop);                                         // Discharge stops a run
    await sleep(200);
    t.line!.send(otherRun);                                     // taken only if nothing runs
    await sleep(200);
    check("Discharge stops a run", said.length === 0, said.join());
    refusedWith("the run stopped by Discharge is told so", await stopped, 2);
});

// ------------------------------------------------------------------------------------------------ the board itself

// what the simulator takes in place of bytes ( sim/sim_main.c ): a record of no length is the program closing the port
// and opening it again with the instrument running on, one of 0xFFFF is the button
const toBoard = (length: number) => spawned!.stdin!.write(Buffer.from([length & 0xFF, length >> 8]));

await session("button", "R:1:2:1000", async ({ link }) => {
    let pressed = 0;
    link.onButton = () => pressed++;
    toBoard(0xFFFF);
    await until(() => pressed > 0, 1000);
    await sleep(100);
    check("a press of the button is told once", pressed === 1, `${pressed} times`);
    toBoard(0xFFFF);
    check("and the next one", await until(() => pressed === 2, 1000), `${pressed} times`);
});

const otherLong = await bytesOf(l => l.transient(long));

await session("new session", "R:1:2:1000 R:2:3:3300 F:1000", async ({ link, tap: t, said }) => {
    // half a command and the port closed: the next program is not heard through the rest of it
    t.line!.send(otherRun.subarray(0, 5));
    toBoard(0);
    readingsMatch("after half a command and a new session", await link.probeRun(many), many, CHAIN);

    const got: Counter[] = [];
    link.onCounter = r => got.push(r);
    await link.counter(true, 100);
    await until(() => got.length > 2, 5000);
    toBoard(0);
    await sleep(100);
    const at = got.length;
    await sleep(300);
    check("a new session stops the counter", at > 2 && got.length === at, `${at} readings, then ${got.length - at} more`);

    t.line!.send(otherLong);                                    // a run of minutes, left under way
    await sleep(100);
    toBoard(0);
    readingsMatch("a new session stops a run", await link.probeRun(many), many, CHAIN);

    // the arenas and queues of a session are given back with it: the heap of the firmware is 16 KB
    for (let i = 0; i < 50; i++) toBoard(0);
    readingsMatch("after 50 sessions more", await link.probeRun(many), many, CHAIN);
    check("nothing to tell of the sessions", said.length === 0, said.join());
});

rmSync(calibration, { force: true });
console.log(`${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
