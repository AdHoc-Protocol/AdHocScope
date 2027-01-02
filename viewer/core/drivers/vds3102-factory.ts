// The factory adjustment of the VDS3102: the packs that change its calibration, as commands the page asks about before
// it sends them. The factory software has the same under its calibration menu; the instrument does not check what it is
// given, so a wrong value stays until it is set again or the factory calibration is restored.
// What a change lives in: the adjustment packs change the calibration in use, in RAM, until StoreCalibration writes it.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import type Link from "../../../common/typescript/protocol/Viewer/gen/VDS3102Link/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/VDS3102Link/Actor0";
import type { Command, Factory, Field } from "../device.ts";

import D = Viewer.VDS3102_;

const api = Actor0.Start;
type Conn = InstanceType<typeof Link>;

/** How the commands get to the instrument: the driver's own two ways. */
export interface Wire {
    /** Sent, not answered: a refusal comes as a Problem and is said by the page. */
    send(kind: string, make: (c: Conn) => boolean): void;
    /** Answered with Done or a Problem that names pack `request`. */
    done(request: number, make: (c: Conn) => boolean, ms?: number): Promise<void>;
}

/** The largest calibration script the instrument takes, bytes. */
const MOST_SCRIPT = 16384;
const RANGES = ["2 mV", "5 mV", "10 mV", "20 mV", "50 mV", "100 mV", "200 mV", "500 mV", "1 V", "2 V", "5 V"];
const CHANNEL: Field = { name: "Channel", options: ["CH1", "CH2"] };
const CLOCK: Field = { name: "ADC clock", options: ["800 MHz", "1 GHz"] }; // the places of D.AdcClock
const RANGE: Field = { name: "Range", options: RANGES };
const VALUE: Field = { name: "Value", min: 0, max: 0xFFFF_FFFF };
const ADC_CHANNELS: Field = { name: "Channels of the ADC", options: ["Two channels", "One channel"] };

export function factory(wire: Wire, told: () => readonly string[]): Factory {
    const number = (v: number | string | Uint8Array | undefined) => v as number;
    const send = (name: string, make: (c: Conn) => boolean) => wire.send(`factory ${name}`, make);
    /** A command that is sent and not answered. */
    const set = (name: string, changes: string, fields: readonly Field[], make: (v: readonly number[], c: Conn) => boolean): Command =>
        ({ name, changes, fields, run: values => { const v = values.map(number); send(name, c => make(v, c)); } });
    const bench = (name: string, step: D.BenchCalibration.Step, changes?: string): Command =>
        ({ name, changes, run: () => send("bench", c => api.send_VDS3102_BenchCalibration(D.BenchCalibration.New.of(step), c)) });

    return {
        told,
        commands: [
            set("Offset DAC value", "A value of the offset DAC", [{ name: "Table", options: ["DAC step", "Zero code"] },
                CLOCK, CHANNEL, RANGE, VALUE],
                (v, c) => api.send_VDS3102_OffsetDac(D.OffsetDac.New.of(v[0] === 1, v[1] as D.AdcClock, v[2] as Viewer.TwoChannels, v[3] as D.Range, v[4]), c)),
            set("Trigger shift", "The correction of the trigger position", [CHANNEL, VALUE],
                (v, c) => api.send_VDS3102_TriggerShift(D.TriggerShift.New.of(v[0] as Viewer.TwoChannels, v[1]), c)),
            set("ADC full scale", "A full scale code of the ADC", [{ name: "Table", options: ["By index", "One channel, by range", "Two channels", "One channel"] },
                CLOCK, { name: "Index", min: 0, max: 10 }, VALUE],
                (v, c) => api.send_VDS3102_FullScale(D.FullScale.New.of(v[0] as D.FullScale.Table, v[1] as D.AdcClock, v[2], v[3]), c)),
            set("ADC fine gain", "A fine gain of one branch of the ADC", [{ name: "Mode", min: 0, max: 3 }, { name: "Branch", min: 0, max: 7 }, RANGE,
                { name: "Value", min: -128, max: 127 }],
                (v, c) => api.send_VDS3102_FineGain(D.FineGain.New.of(v[0], v[1], v[2] as D.Range, v[3]), c)),
            set("Front-end gain", "A gain code of the input amplifier", [ADC_CHANNELS, CHANNEL, RANGE, VALUE],
                (v, c) => api.send_VDS3102_CoarseGain(D.CoarseGain.New.of(v[0] === 1, v[1] as Viewer.TwoChannels, v[2] as D.Range, v[3]), c)),
            set("Trigger level value", "A trigger level code", [CHANNEL, { name: "Edge", options: ["Rising", "Falling"] }, VALUE],
                (v, c) => api.send_VDS3102_TriggerValue(D.TriggerValue.New.of(v[0] as Viewer.TwoChannels, v[1] as Viewer.Edge, v[2]), c)),
            set("Next ADC phase", "The phase of the ADC clock goes one step on", [], (_v, c) => api.send_VDS3102_NextAdcPhase(c)),
            {
                name: "Board identity", changes: "What the instrument says of its board",
                fields: [{ name: "Hardware version", text: 32 }, { name: "Serial number", text: 32 }],
                run: ([hardware, serial]) => {
                    const p = new D.BoardIdentity();
                    if (hardware) p.hardware = hardware as string;
                    if (serial) p.serial = serial as string;
                    send("identity", c => api.send_VDS3102_BoardIdentity(p, c));
                },
            },
            {
                name: "Store the calibration", changes: "Writes the calibration in use to the flash; as the factory one it restarts the instrument",
                fields: [{ name: "Store", options: ["With the settings", "As the factory calibration"] }],
                run: ([as]) => wire.done(D.StoreCalibration.__id, c => api.send_VDS3102_StoreCalibration(D.StoreCalibration.New.of(as === 1), c), 60_000),
            },
            {
                name: "Write the calibration script", changes: "Replaces the factory calibration in the flash with this file and restarts the instrument",
                fields: [{ name: "Script file", file: ".txt" }],
                run: ([bytes]) => {
                    if (!(bytes instanceof Uint8Array) || bytes.length > MOST_SCRIPT || !new TextDecoder().decode(bytes).includes("END"))
                        throw new Error("This file is not a calibration script");
                    const p = new D.CalibrationScript();
                    p.text_new(bytes.length).array().set(bytes);
                    return wire.done(D.CalibrationScript.__id, c => api.send_VDS3102_CalibrationScript(p, c), 60_000);
                },
            },
            // calibration against the factory bench: the instrument says what signal it wants, a person gives it
            bench("Start the bench calibration", D.BenchCalibration.Step.Start, "Calibrates from the signals of a factory bench"),
            bench("Next bench request", D.BenchCalibration.Step.Next),
            bench("Confirm the bench signal", D.BenchCalibration.Step.Confirm, "The calibration takes the signal as the one asked for"),
            bench("Reject the bench signal", D.BenchCalibration.Step.Reject),
            bench("Abort the bench calibration", D.BenchCalibration.Step.Abort, "Restarts the instrument"),
        ],
    };
}
