// The tester on the real board, over USB: what can be checked without knowing what is soldered to the probes - the
// connection, the converters, the record through DMA, the discharge, the counter, the calibration in the flash and the
// restart. Accuracy and the recognition of parts need the resistors of SCHEMATIC.md and are not checked here.
//
//   node build.mjs && node dist/board.mjs

import { Cancelled, FLOAT, HIGH, LOW, Link, type CalibrationData, type Drives, type Step } from "../core/link.ts";
import { nodeUsb } from "../core/usb.node.ts";

let failed = 0;
function check(name: string, ok: boolean, got: unknown): void {
    if (!ok) failed++;
    console.log(`${ok ? "ok  " : "FAIL"}  ${name}: ${typeof got === "string" ? got : JSON.stringify(got)}`);
}
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
const timed = async <T>(job: () => Promise<T>): Promise<[T, number]> => {
    const from = performance.now(), value = await job();
    return [value, performance.now() - from];
};

const off = { r100: FLOAT, r680: FLOAT, r470k: FLOAT };
const floating: Drives = [off, off, off];
const volts = (codes: ArrayLike<number>, vdda: number) => Array.from(codes, c => Math.round(c / 65520 * vdda)).join(" ") + " mV";
const step = (drive: Drives, buffered = false): Step => ({ drive, settle_us: 100, averages: 16, sample: 4, buffered });

const link = new Link(), port = nodeUsb();
link.onFailure = why => check("nothing fails outside the calls", false, why.message);
await link.connect(port);
const info = link.info!;
check("info", info.vdda_mv > 3000 && info.vdda_mv < 3600, `${info.major}.${info.minor}.${info.patch}, chip ${info.uid}, crystal ${info.hse_hz} Hz, supply ${info.vdda_mv} mV`);
check("crystal", info.hse_hz > 0, info.hse_hz);

// ------------------------------------------------------------------------------------------------ static states

const idle = await link.probeRun([step(floating), step(floating, true)]);
check("floating, direct and followers", idle.every(c => c.length === 2), idle.map(c => volts(c, info.vdda_mv)).join(" | "));
for (const t of [0, 1, 2]) {
    const drive = (level: number): Drives => floating.map((d, i) => i === t ? { ...d, r680: level } : d) as Drives;
    const codes = await link.probeRun([step(drive(HIGH)), step(drive(LOW))]);
    check(`TP${t + 1} through 680 ohm high, then low`, codes[t].length === 2, volts(codes[t], info.vdda_mv) + " at its read pin");
}
const many = Array.from({ length: 32 }, () => step(floating));
const [full, ms32] = await timed(() => link.probeRun(many));
check("32 steps", full[0].length === 32, `${ms32.toFixed(1)} ms`);
const [, ms200] = await timed(async () => { for (let i = 0; i < 200; i++) await link.probeRun([step(floating)]); });
check("200 commands", true, `${(ms200 / 200).toFixed(2)} ms each`);

// ------------------------------------------------------------------------------------------------ the record

const record = { before: floating, after: floating, settle_us: 10, sample: 4, buffered: false, delay_ticks: 1, pre: 4, back_at: 0, points: 1024, repeats: 1 };
for (const [period_ticks, sample, repeats] of [[340, 4, 1], [68, 0, 1], [340, 4, 100], [2620, 7, 1], [200000, 4, 1]]) {
    const [r, ms] = await timed(() => link.transient({ ...record, period_ticks, sample, repeats }));
    const least = period_ticks * 1024 * repeats / 170000;
    check(`record 1024 points, period ${period_ticks}, ${repeats} times`, r.codes.every(c => c.length === 1024) && r.period_ticks >= period_ticks && ms >= least * 0.95,
        `${ms.toFixed(1)} ms ( the samples alone ${least.toFixed(1)} ), first TP1 ${volts(r.codes[0].subarray(0, 4), info.vdda_mv)}`);
}
const high: Drives = [{ ...off, r680: HIGH }, off, off], low: Drives = [{ ...off, r680: LOW }, off, off];
const edge = await link.transient({ ...record, before: low, after: high, period_ticks: 340, points: 64, pre: 8 });
check("record around a switch of PB9", edge.codes[0].length === 64, volts(edge.codes[0].subarray(4, 16), info.vdda_mv));

const slow = link.transient({ ...record, period_ticks: 17000, repeats: 100 }).then(() => "ran to the end", e => e instanceof Cancelled ? "cancelled" : (e as Error).message);
await sleep(100);
const [, stopping] = await timed(() => link.cancel().catch(() => undefined));
check("a long record is stopped", await slow === "cancelled", `${await slow} in ${stopping.toFixed(1)} ms`);

// ------------------------------------------------------------------------------------------------ the rest

const left = await link.discharge().then(d => `${d.mv.join(" ")} mV in ${d.took_ms} ms`, e => (e as Error).message);
check("discharge", true, left);

const readings: string[] = [];
link.onCounter = r => readings.push(r.periods ? `${(r.periods * r.timer_hz / r.span_ticks).toFixed(1)} Hz` : "no signal");
await link.counter(true, 100);
await sleep(2500);
await link.counter(false);
check("counter on PA0", readings.length > 0, `${readings.length} readings: ${readings.slice(0, 5).join(", ")}`);
link.onCounter = undefined;

const before = link.calibration!;
const marked: CalibrationData = { ...before, lead_ohm: [0.125, 0.25, 0.5] };
await link.writeCalibration(marked);
const tell = link.onFailure;
link.onFailure = undefined;                 // the instrument leaves the bus: that is what was asked of it
link.restart();
await sleep(200);
await link.disconnect();
await sleep(1500);
link.onFailure = tell;
const [, back] = await timed(() => link.connect(port));
check("calibration stays through a restart", link.calibration!.lead_ohm.join() === "0.125,0.25,0.5", `${link.calibration!.lead_ohm.join()}, connected in ${back.toFixed(0)} ms`);
await link.writeCalibration(before);
check("calibration put back", link.calibration!.lead_ohm.join() === before.lead_ohm.join(), link.calibration!.lead_ohm.join());

const [, ms20] = await timed(async () => { for (let i = 0; i < 80; i++) { await link.disconnect(); await link.connect(port); } });
check("80 times disconnected and connected", link.connected, `${(ms20 / 80).toFixed(0)} ms each`);

await link.disconnect();
console.log(failed ? `${failed} failed` : "all passed");
process.exit(failed ? 1 : 0);
