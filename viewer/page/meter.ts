// The multimeter and the frequency counter of the instruments that have them: a big reading and the keys of the
// functions the instrument's Profile names. A function key starts the meter; it stops at OFF and when the card is put away
// for another or closed. Opening the card starts nothing.

import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import type { Device, Profile } from "../core/device.ts";
import { MEASURES } from "../core/drivers/twoinput.ts";
import { h, key, segmented, sheet, si, t } from "./ui";

/** As the keys of a meter print them; a name not here is shown as it is. */
const SHORT: Record<string, string> = {
    Auto: "AUTO", VoltsDC: "V ⎓", VoltsAC: "V ∿", MilliVoltsDC: "mV ⎓", MilliVoltsAC: "mV ∿", AmperesDC: "A ⎓", AmperesAC: "A ∿",
    MilliAmperesDC: "mA ⎓", MilliAmperesAC: "mA ∿", Resistance: "Ω", Continuity: "•))", Diode: "▷|", Capacitance: "F",
    TemperatureC: "°C", TemperatureF: "°F", LiveWire: "LIVE", Loop4to20mA: "4–20",
};

/** How a reading of each unit is written. */
const UNITS: Record<number, string> = {
    [Viewer.Unit.Volt]: "V", [Viewer.Unit.Ampere]: "A", [Viewer.Unit.Ohm]: "Ω", [Viewer.Unit.Farad]: "F", [Viewer.Unit.Hertz]: "Hz",
    [Viewer.Unit.Second]: "s", [Viewer.Unit.Celsius]: "°C", [Viewer.Unit.Fahrenheit]: "°F", [Viewer.Unit.Percent]: "%",
};

export interface Meter {
    el: HTMLElement;
    /** Its name: the counter's of an instrument that counts every input and has no meter. */
    title: "Multimeter" | "Frequency counter";
    /** The card is put away: a meter started from its keys stops, for on most instruments the oscilloscope stands still
        while the meter measures. One started on the instrument's own keys is left alone. */
    away(): void;
    meter(reading: Viewer.MeterReading): void;
    counter(reading: Viewer.CounterReading): void;
}

export function meter(profile: Profile, device: () => Device, close: () => void): Meter {
    const big = h("output", { class: "meter-value", textContent: "—" }), small = h("p", { class: "note" }), counted = h("output", { class: "actual", textContent: "—" });
    // a counter of every input: a line for each, under its name
    const perInput = profile.counterPerInput ? profile.channels.map(name => name ? h("p", { class: "actual", textContent: `${name}  —` }) : undefined) : undefined;
    const functions = profile.meter_functions;
    let started: Device | undefined; // whose meter the keys of this card have started
    const chosen = segmented(functions.map(name => SHORT[name] ?? name), i => {
        chosen.show(i);
        (started = device()).setMeter({ on: true, measures: functions[i] });
        big.textContent = "—";
    }, functions.map(name => t(name)));
    const stop = (): void => {
        started = undefined;
        device().setMeter({ on: false });
        chosen.show(undefined);
        big.textContent = "—";
        small.textContent = "";
    };
    const off = key("power", t("Off"), stop, "OFF", "output");
    const content: Node[] = [];
    if (functions.length) content.push(big, small, chosen.el, h("div", { class: "keys end" }, off));
    const title = functions.length ? "Multimeter" : "Frequency counter"; // a counter alone is not called a multimeter
    if (profile.counter) content.push(...title === "Multimeter" ? [h("h4", {}, t("Frequency counter"))] : [], ...perInput ? perInput.filter(line => line !== undefined) : [counted]);
    const measured = functions.map(name => MEASURES[name]);
    let measures: Viewer.MeterFunction | undefined;
    return {
        title,
        el: sheet("meter", "chart", t(title), close, ...content),
        away() {
            // not the meter of an instrument connected since, and nothing is sent into a line that is gone
            if (started && started === device() && started.connected) stop();
        },
        meter(r) {
            // the function may be changed on the instrument's own keys
            if (r.measures !== measures) chosen.show(measured.indexOf(measures = r.measures));
            const unit = UNITS[r.unit] ?? "", value = r.value;
            big.textContent = r.overload ? "OL" : value === undefined ? "—" : r.unit === Viewer.Unit.Celsius || r.unit === Viewer.Unit.Fahrenheit || r.unit === Viewer.Unit.Percent ? `${+value.toFixed(1)} ${unit}` : si(value, unit, 4, true);
            small.textContent = [r.hold ? "HOLD" : "", r.relative !== undefined ? `REL ${si(r.relative, unit, 4, true)}` : ""].filter(Boolean).join(" · ");
        },
        counter(r) {
            const hertz = Viewer.Frequency.toNumber(r.hertz), text = hertz > 0 ? si(hertz, "Hz", 6) : "—", line = perInput?.[r.channel];
            if (line) line.textContent = `${profile.channels[r.channel]}  ${text}`;
            else counted.textContent = text;
        },
    };
}
