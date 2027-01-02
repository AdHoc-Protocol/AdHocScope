// The tester from the command line.
//
//   node dist/tester.mjs identify            what is on the probes
//   node dist/tester.mjs r 1 2               resistance between TP1 and TP2
//   node dist/tester.mjs c 1 2 | l 1 2       capacitance with ESR | inductance
//   node dist/tester.mjs d 1 2               a diode: anode TP1, cathode TP2
//   node dist/tester.mjs v                   one reading of the three probes
//   node dist/tester.mjs freq [seconds]      the frequency on PA0
//   node dist/tester.mjs cal joined | open   calibration: the probes joined by a wire, then empty
//   node dist/tester.mjs info | boot | help
//
// --serial <number>                    one of several boards
// --sim <part> [<part> ...] --         no board: the firmware on this computer with these parts, see firmware/sim

import { calibrateJoined, calibrateOpen } from "./core/calibrate.ts";
import { identify, type Found } from "./core/identify.ts";
import { Link } from "./core/link.ts";
import { Meter, drives } from "./core/meter.ts";
import { capacitance, esr, inductance, resistance } from "./core/passive.ts";
import { diode } from "./core/semi.ts";
import { probe, type Quantity, type Say } from "./core/format.ts";
import { nodeUsb, simulator } from "./core/usb.node.ts";
import { Writer } from "./page/text.ts";

/** What the console says: the words of the page, in the English they are written in. */
const en = new Writer("en", {});
const written = (x: number, unit: Quantity["unit"], digits?: number) => en.quantity({ x, unit, digits });

const args = process.argv.slice(2);
let parts: string[] | undefined, serial = "";
if (args[0] === "--sim") {
    const end = args.indexOf("--");
    if (end < 0) fail("after the parts of --sim put --");
    parts = args.splice(0, end + 1).slice(1, -1);
}
if (args[0] === "--serial") serial = args.splice(0, 2)[1] ?? "";

function fail(why: string): never {
    console.error(why);
    process.exit(1);
}

function print(found: Found): void {
    console.log(en.title(found));
    if (found.pins.length) console.log("  " + found.pins.map(p => `${en.role(p.role)}: ${probe(p.probe)}`).join(", "));
    for (const item of found.items) console.log(`  ${(item.name ? en.name(item.name) + ":" : "").padEnd(34)}${en.value(item.value)}`);
    for (const note of found.notes) console.log("  " + en.note(note));
}

const pair = (): [number, number] => {
    const a = Number(args[1]) - 1, b = Number(args[2]) - 1;
    if (!(a >= 0 && a < 3 && b >= 0 && b < 3 && a !== b)) fail("two probes of 1, 2, 3 are wanted");
    return [a, b];
};

/** What this tester has and how far it goes: the limits are those of the model, on a board they are to be measured. */
const HELP = `Probes TP1, TP2, TP3; the frequency counter is on PA0. A part is taken out of its circuit, a capacitor is discharged.
  identify            what is on the probes (the same with no command)
  r 1 2               resistance, 0.1 Ω - 15 MΩ
  c 1 2               capacitance, 10 pF - 10 mF; ESR from 0.5 µF
  l 1 2               inductance, from 10 µH
  d 1 2               diode: anode, cathode
  v                   voltages of the probes, 0 - 3.3 V
  freq [seconds]      frequency and duty cycle on PA0: logic 0 - 3.3 V, up to 20 MHz
  cal joined | open   calibration: the probes joined together | empty
  info | boot | help
  --serial <number>   one of several boards
  --sim <part>... --  no board, on the firmware simulator (the parts: firmware/sim/sim.h)`;
const COMMANDS = ["identify", "info", "v", "r", "c", "l", "d", "freq", "cal", "boot"];

const link = new Link();
link.onFailure = why => console.error(en.error(why));
const meter = new Meter(link);

async function run(): Promise<void> {
    const command = args[0] ?? "identify";
    if (!COMMANDS.includes(command)) {
        if (command === "help" || command === "--help" || command === "-h") return console.log(HELP);
        fail(`no such command: ${command}\n${HELP}`);
    }
    await link.connect(parts ? simulator(parts) : nodeUsb(serial));
    const say: Say = (what, a, b) => console.error("… " + en.doing(what, a, b));
    const started = Date.now();
    switch (command) {
        case "info": {
            const i = link.info!;
            console.log(`firmware ${i.major}.${i.minor}.${i.patch}, number ${i.uid}`);
            console.log(`supply ${(i.vdda_mv / 1000).toFixed(3)} V, crystal ${i.hse_hz ? written(i.hse_hz, "Hz") : "not found: the frequency is accurate to about 1 %"}`);
            console.log("probes TP1, TP2, TP3; the frequency counter on PA0 (logic 0 - 3.3 V, up to 20 MHz)");
            console.log(meter.calibrated ? "calibration stored" : "not calibrated: nominal values");
            break;
        }
        case "identify":
            for (const found of await identify(meter, say)) print(found);
            break;
        case "v": {
            const s = await meter.state(drives());
            s.v.forEach((v, p) => console.log(`${probe(p)}  ${written(v, "V")}`));
            break;
        }
        case "r": {
            const [a, b] = pair(), r = await resistance(meter, a, b);
            console.log(en.reading("r", r));
            break;
        }
        case "c": {
            const [a, b] = pair(), c = await capacitance(meter, a, b);
            console.log(`capacitance ${en.reading("c", c.farads)}`);
            if (c.farads > 0.5e-6) console.log(`ESR ${written(await esr(meter, a, b), "ohm", 2)}`);
            break;
        }
        case "l": {
            const [a, b] = pair(), l = await inductance(meter, a, b);
            console.log(en.reading("l", l));
            break;
        }
        case "d": {
            const [a, k] = pair();
            print(await diode(meter, { a, k }));
            break;
        }
        case "freq": {
            const seconds = Number(args[1] ?? 3);
            link.onCounter = r => console.log(r.periods
                ? written(r.periods * r.timer_hz / r.span_ticks, "Hz", 6) + (r.cycle_ticks ? `, duty cycle ${(100 * r.high_ticks / r.cycle_ticks).toFixed(1)} %` : "")
                : "no signal");
            await link.counter(true, 200);
            await new Promise(done => setTimeout(done, seconds * 1000));
            await link.counter(false);
            break;
        }
        case "cal":
            if (args[1] === "joined") await calibrateJoined(meter, say);
            else if (args[1] === "open") await calibrateOpen(meter, say);
            else fail("cal joined | cal open");
            console.log(link.calibration);
            break;
        case "boot":
            link.bootloader();
            await new Promise(done => setTimeout(done, 200));
            break;
    }
    console.error(`${((Date.now() - started) / 1000).toFixed(1)} s`);
}

run().then(() => link.disconnect()).then(() => process.exit(0), e => { console.error(en.error(e as Error)); process.exit(1); });
