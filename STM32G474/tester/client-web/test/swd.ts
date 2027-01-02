// What shows only from inside the chip, on the real board with an ST-Link and nothing soldered to the probes: that the
// pins of the probes are driven, that the followers and the converters behind them read, and that the frequency counter counts real edges on
// PA0. The debugger drives the read pins and reads the levels of the outputs while the tester works; a free timer and DMA
// channel turn the pull of PA0 up and down, which makes edges at an exact frequency with no wire.
//
//   node build.mjs && node dist/swd.mjs          ( probe-rs on the PATH, or its path in PROBE_RS )

import { execFile } from "node:child_process";
import { promisify } from "node:util";
import { FLOAT, HIGH, LOW, Link, type Counter, type Drives } from "../core/link.ts";
import { nodeUsb } from "../core/usb.node.ts";

const run = promisify(execFile), PROBE_RS = process.env.PROBE_RS ?? "probe-rs";
const swd = async (...args: string[]) => (await run(PROBE_RS, [...args.slice(0, 1), "--probe", "0483:3748", "--chip", "STM32G474CEUx", ...args.slice(1)])).stdout;
const read = async (address: number) => parseInt((await swd("read", "b32", "0x" + address.toString(16), "1")).trim().split(/\s+/).pop()!, 16);
const write = (address: number, ...words: number[]) => swd("write", "b32", "0x" + address.toString(16), ...words.map(w => "0x" + (w >>> 0).toString(16)));
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));

let failed = 0;
function check(name: string, ok: boolean, got: string): void {
    if (!ok) failed++;
    console.log(`${ok ? "ok  " : "FAIL"}  ${name}: ${got}`);
}

const GPIO = { A: 0x48000000, B: 0x48000400, C: 0x48000800 }, MODER = 0x00, PUPDR = 0x0C, IDR = 0x10, BSRR = 0x18;
const off = { r100: FLOAT, r680: FLOAT, r470k: FLOAT }, floating: Drives = [off, off, off];

const link = new Link();
await link.connect(nodeUsb());
const vdda = link.info!.vdda_mv;

// ------------------------------------------------------------------------- the converters behind the followers

// The read pins are driven from inside: the followers ( the amplifiers of the chip ) see them in any mode. The inputs
// of the converters themselves are connected only to a pin in the analog mode, where nothing inside drives it: the
// direct readings are checked with the resistors of the probes soldered.
const read_pins = [["A", 3], ["A", 7], ["B", 14]] as const;
const saved: [number, number][] = [];
for (const port of ["A", "B"] as const) {
    const modes = await read(GPIO[port] + MODER);
    saved.push([GPIO[port] + MODER, modes]);
    await write(GPIO[port] + MODER, read_pins.reduce((m, [p, pin]) => p === port ? (m & ~(3 << pin * 2)) | 1 << pin * 2 : m, modes));
}
for (const [level, name] of [[1, "high"], [0, "low"]] as const) {
    for (const [p, pin] of read_pins) await write(GPIO[p] + BSRR, 1 << (pin + (level ? 0 : 16)));
    const codes = await link.probeRun([{ drive: floating, settle_us: 1000, averages: 16, sample: 6, buffered: true }]);
    const mv = codes.map(c => Math.round(c[0] / 65520 * vdda));
    check(`followers, their pins driven ${name}`, mv.every(x => level ? x > vdda - 100 : x < 60), mv.join(" ") + " mV");
}
for (const [address, value] of saved) await write(address, value);

// ------------------------------------------------------------------------- the outputs

// [port, pin] of the 100 ohm, 680 ohm and 470 kohm resistor of each probe
const outputs = [[["C", 4], ["B", 9], ["A", 4]], [["C", 10], ["B", 10], ["A", 5]], [["C", 11], ["B", 15], ["A", 6]]] as const;
for (const [level, name] of [[HIGH, "high"], [LOW, "low"]] as const) {
    const on: Drives = [0, 1, 2].map(() => ({ r100: level, r680: level, r470k: level })) as Drives;
    const before: Drives = [0, 1, 2].map(() => ({ r100: level === HIGH ? LOW : HIGH, r680: level === HIGH ? LOW : HIGH, r470k: level === HIGH ? LOW : HIGH })) as Drives;
    const record = link.transient({ before, after: on, settle_us: 10, sample: 4, buffered: false, delay_ticks: 1, pre: 4, back_at: 0, points: 1024, repeats: 5, period_ticks: 200000 });
    await sleep(300);                                      // 6 s the record lasts, the debugger takes its time
    const idr = { A: await read(GPIO.A + IDR), B: await read(GPIO.B + IDR), C: await read(GPIO.C + IDR) };
    await record;
    const seen = outputs.map(o => o.map(([port, pin]) => idr[port] >> pin & 1));
    const good = seen.every(o => o.every(bit => bit === (level === HIGH ? 1 : 0)));
    check(`probe outputs ${name} ( 100, 680, 470k of TP1; TP2; TP3 )`, good, seen.map(o => o.join("")).join(" "));
}

// ------------------------------------------------------------------------- the frequency counter on real edges

const TIM7 = 0x40001400, DMA = 0x40020400, CH = 8, CCR = DMA + 0x08 + 20 * (CH - 1), MUX = 0x40020800 + 4 * (8 + CH - 1);
const TABLE = 0x20014000;                                  // RAM between the program's data and its stack
const pulls = await read(GPIO.A + PUPDR), up = (pulls & ~3) | 1, down = (pulls & ~3) | 2;
await write(TABLE, up, down);
await write(0x40021048, (await read(0x40021048)) | 0x6);   // DMA2 and DMAMUX on
await write(0x40021058, (await read(0x40021058)) | 1 << 5); // TIM7 on
await write(MUX, 9);                                       // the update of TIM7 asks for the transfer
await write(CCR + 4, 2, GPIO.A + PUPDR, TABLE);
await write(CCR, 1 | 1 << 4 | 1 << 5 | 1 << 7 | 2 << 8 | 2 << 10);
await write(TIM7 + 0x0C, 1 << 8);                          // DMA on update

const readings: Counter[] = [];
link.onCounter = r => { readings.push(r); };
for (const hz of [10, 100, 1000, 10000, 100000, 500000, 1]) {
    await write(TIM7 + 0x00, 0);
    const fast = hz >= 100;                                // the timer counts to 65536
    await write(TIM7 + 0x28, fast ? 16 : 1699);            // 170 MHz to 10 MHz or to 100 kHz
    await write(TIM7 + 0x2C, Math.round((fast ? 10e6 : 100e3) / (2 * hz)) - 1);
    await write(TIM7 + 0x14, 1);
    await write(TIM7 + 0x00, 1);
    readings.length = 0;
    await link.counter(true, 200);
    await sleep(hz < 5 ? 14000 : 7000);
    await link.counter(false);
    const good = readings.filter(r => r.periods);
    const measured = good.map(r => r.periods * r.timer_hz / r.span_ticks);
    const l = measured[measured.length - 1];
    const duty = good.filter(r => r.cycle_ticks).map(r => r.high_ticks / r.cycle_ticks);
    check(`counter at ${hz} Hz`, l !== undefined && Math.abs(l / hz - 1) < 0.002,
        `${measured.length} of ${readings.length} readings, last ${l?.toFixed(4) ?? "-"} Hz` + (duty.length ? `, duty ${(duty[duty.length - 1] * 100).toFixed(1)} %` : ""));
}
await write(TIM7 + 0x00, 0);
await write(CCR, 0);
await write(GPIO.A + PUPDR, pulls);
await link.disconnect();
console.log(failed ? `${failed} failed` : "all passed");
process.exit(failed ? 1 : 0);
