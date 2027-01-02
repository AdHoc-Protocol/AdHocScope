// What the console costs, measured against the simulator, per operation: time, commands sent, bytes of the line,
// memory of the JavaScript heap, memory of new typed arrays and buffers ( it is outside the heap ) and collections of
// garbage. The same numbers before and after a change.
//
//   node build.mjs && node --expose-gc dist/bench.mjs
//
// The time on Windows is mostly the simulator, which sleeps between the commands it polls ( about 15 ms each ).

import { Session } from "node:inspector/promises";
import { performance, PerformanceObserver } from "node:perf_hooks";
import { rmSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { calibrateJoined } from "./core/calibrate.ts";
import { identify } from "./core/identify.ts";
import { Link, type Port } from "./core/link.ts";
import { Meter } from "./core/meter.ts";
import { capacitance, inductance, resistance } from "./core/passive.ts";
import { simulator } from "./core/usb.node.ts";

let sent = 0, received = 0, chunks = 0, records = 0;

/** The port as it is, its bytes counted. */
const counted = (port: Port): Port => ({
    async open(receive, gone) {
        const line = await port.open(b => { received += b.length; chunks++; receive(b); }, gone);
        return { send: b => { sent += b.length; records++; line.send(b); }, close: () => line.close() };
    },
});

// ------------------------------------------------------------------------------------------------ the typed memory

let typed = 0;

/** Counts the bytes of every new typed array and buffer while installed; a view over an old one is not counted. */
function countTyped(): () => void {
    const g = globalThis as unknown as Record<string, unknown>;
    const undo: (() => void)[] = [];
    const swap = (of: Record<string, unknown>, name: string, to: unknown) => {
        const was = of[name];
        of[name] = to;
        undo.push(() => of[name] = was);
    };
    for (const name of ["ArrayBuffer", "Uint8Array", "Uint16Array", "Uint32Array", "Int32Array", "Float32Array", "Float64Array"]) {
        const real = g[name] as new (...a: unknown[]) => { byteLength: number };
        const proxy: unknown = new Proxy(real, {
            construct(target, args, fresh) {
                const made = Reflect.construct(target, args, fresh === proxy ? target : fresh) as { byteLength: number };
                if (!(args[0] instanceof target.prototype.constructor) && Object.prototype.toString.call(args[0]) !== "[object ArrayBuffer]")
                    typed += made.byteLength;
                else if (name !== "ArrayBuffer" && ArrayBuffer.isView(args[0])) typed += made.byteLength;
                return made;
            },
        });
        swap(g, name, proxy);
    }
    const shared = Object.getPrototypeOf(Uint8Array.prototype) as Record<string, (...a: unknown[]) => { byteLength: number }>;
    for (const name of ["slice", "map"]) {
        const real = shared[name];
        swap(shared, name, function (this: unknown, ...args: unknown[]) {
            const made = real.apply(this, args);
            typed += made.byteLength;
            return made;
        });
    }
    const buffer = Buffer as unknown as Record<string, (...a: unknown[]) => { byteLength: number }>;
    for (const name of ["alloc", "allocUnsafe"]) {
        const real = buffer[name];
        swap(buffer, name, (...args: unknown[]) => { const made = real(...args); typed += made.byteLength; return made; });
    }
    return () => undo.forEach(u => u());
}

let collections = 0;
new PerformanceObserver(list => collections += list.getEntries().length).observe({ entryTypes: ["gc"] });

const inspector = new Session();
inspector.connect();

interface Node_ { selfSize: number; children: Node_[]; }
const bytesOf = (n: Node_): number => n.children.reduce((sum, c) => sum + bytesOf(c), n.selfSize);

async function measure(name: string, times: number, job: () => Promise<unknown>): Promise<void> {
    for (let i = 0; i < Math.min(times, 3); i++) await job();       // the first runs compile
    (globalThis as { gc?: () => void }).gc?.();
    await new Promise(r => setTimeout(r, 20));
    sent = received = chunks = records = collections = 0;
    // every allocation is seen, also of what is collected at once
    await inspector.post("HeapProfiler.startSampling", { samplingInterval: 1024, includeObjectsCollectedByMajorGC: true, includeObjectsCollectedByMinorGC: true } as object);
    const start = performance.now();
    for (let i = 0; i < times; i++) await job();
    const ms = (performance.now() - start) / times;
    const { profile } = await inspector.post("HeapProfiler.stopSampling") as unknown as { profile: { head: Node_ } };
    await new Promise(r => setTimeout(r, 0));
    const heap = bytesOf(profile.head) / times;
    const line = [records / times, sent / times, received / times, chunks / times, collections / times];
    // once more for the typed memory: counting it costs heap of its own
    const stop = countTyped();
    typed = 0;
    for (let i = 0; i < times; i++) await job();
    stop();
    console.log([name.padEnd(24), ms.toFixed(2).padStart(9), line[0].toFixed(1).padStart(6), String(Math.round(heap)).padStart(10), String(Math.round(typed / times)).padStart(9),
        String(Math.round(line[1])).padStart(7), String(Math.round(line[2])).padStart(8), line[3].toFixed(1).padStart(7), line[4].toFixed(3).padStart(7)].join(" "));
}

async function on(parts: string, job: (m: Meter) => Promise<void>): Promise<void> {
    const link = new Link();
    await link.connect(counted(simulator(parts.split(" "))));
    await job(new Meter(link));
    await link.disconnect();
}

console.log("operation".padEnd(24), "ms".padStart(9), "cmds".padStart(6), "heap B".padStart(10), "typed B".padStart(9), "out B".padStart(7), "in B".padStart(8), "chunks".padStart(7), "gc".padStart(7));

const calibration = path.join(tmpdir(), "tester-sim-bench.cal");
process.env.TESTER_SIM_CAL = calibration;
rmSync(calibration, { force: true });

const float = { r100: 0, r680: 0, r470k: 0 };
await on("R:1:2:4700", async m => {
    const step = { drive: [{ ...float, r680: 2 }, { ...float, r680: 1 }, float] as [never, never, never], settle_us: 100, averages: 16, sample: 4, buffered: false };
    const steps = Array.from({ length: 32 }, () => step);
    await measure("probeRun 32 steps", 200, () => m.link.probeRun(steps));
    const record = { before: step.drive, after: step.drive, settle_us: 10, sample: 4, buffered: false, period_ticks: 1000, delay_ticks: 1, pre: 4, back_at: 0, points: 1024, repeats: 1 };
    await measure("transient 1024 points", 100, () => m.link.transient(record));
    await measure("getState", 200, () => m.link.getState());
    await measure("resistance", 20, () => resistance(m, 0, 1));
});
await on("C:1:2:1e-6:0.5", m => measure("capacitance 1 uF", 10, () => capacitance(m, 0, 1)));
await on("NPN:1:2:3:250", m => measure("identify NPN", 3, () => identify(m)));
await on("NMOS:1:2:3:1.8", m => measure("identify NMOS", 3, () => identify(m)));
await on("R:1:2:1000", m => measure("identify resistor 1k", 3, () => identify(m)));
await on("L:1:2:1e-3:8", m => measure("inductance 1 mH", 3, () => inductance(m, 0, 1)));
await on("L:1:2:10e-3:30", m => measure("inductance 10 mH", 2, () => inductance(m, 0, 1)));
await on("R:1:2:0.001 R:2:3:0.001", m => measure("calibrate joined", 2, () => calibrateJoined(m)));
rmSync(calibration, { force: true });
process.exit(0);
