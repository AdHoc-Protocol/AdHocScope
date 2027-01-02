// The generator's signal as a picture: two periods of the shape that is on, with an arrow over each thing a control
// changes - from where to where it is measured. The arrows and the controls have the same colours.

import { si } from "./ui.ts";

export interface Wave {
    shape: string;            // as in Viewer.Waveform: "Sine", "Square", ...
    on: boolean;
    amplitude_v: number;      // peak to peak
    offset_v: number;         // the middle
    duty: number;             // 0 .. 1
    frequency_hz: number;
    table?: ArrayLike<number>; // of "Custom", 0 .. 1
}

/** What an arrow is for: the control of the same name is shown with it. */
export interface Arrows { amplitude: boolean; offset: boolean; duty: boolean }

const WIDTH = 300, HEIGHT = 156;
const LEFT = 56, PERIOD = 94, TOP = 30, BOTTOM = 122, RIGHT = LEFT + 2 * PERIOD;
const AT_AMPLITUDE = 40, AT_MIDDLE = RIGHT + 28, AT_DUTY = 16, AT_PERIOD = 140;

/** The level of a shape at `x` of its period, 0 .. 1 of its swing. */
function level(shape: string, x: number, duty: number, table: ArrayLike<number> | undefined): number {
    const sine = (turns: number) => Math.sin(2 * Math.PI * turns);
    switch (shape) {
        case "Sine": return 0.5 + 0.5 * sine(x);
        case "Square": case "Pulse": return x < duty ? 1 : 0;
        case "Triangle": return x < duty ? x / duty : (1 - x) / (1 - duty);
        case "Sawtooth": return x;
        case "DC": return 0.5;
        case "HalfSine": return Math.max(0, sine(x));
        case "FullWaveSine": return Math.sin(Math.PI * x);
        case "PositiveSine": return 0.5 + 0.5 * sine(x);
        case "ExpRise": return (1 - Math.exp(-5 * x)) / (1 - Math.exp(-5));
        case "ExpFall": return (Math.exp(-5 * x) - Math.exp(-5)) / (1 - Math.exp(-5));
        case "Trapezoid": return Math.max(0, Math.min(1, 4 * x, 2.5 - 4 * x));
        case "PositiveStep": return Math.floor(x * 5) / 4;
        case "ReverseStep": return 1 - Math.floor(x * 5) / 4;
        case "Noise": return Math.abs(sine(x * 437.585) * 9973 % 1);
        case "MultiAudio": return 0.5 + 0.25 * sine(x * 2) + 0.15 * sine(x * 5) + 0.1 * sine(x * 9);
        case "SinkerPulse": return x < duty ? 1 - x / duty : 0; // from the top down over the duty, then nothing
        case "Lorentz": return 1 / (1 + ((x - 0.5) * 12) ** 2);
        case "Custom": return table?.length ? table[Math.min(table.length - 1, x * table.length | 0)] : 0.5;
        default: return 0.5;
    }
}

function node<K extends keyof SVGElementTagNameMap>(tag: K, at: Record<string, string | number> = {}): SVGElementTagNameMap[K] {
    const e = document.createElementNS("http://www.w3.org/2000/svg", tag);
    for (const name in at) e.setAttribute(name, String(at[name]));
    return e;
}

/** An arrow with a head at each end between two points, a tick across each end, and its name. */
function arrow(cls: string, name: string) {
    const line = node("path"), label = node("text", { "text-anchor": "middle" }), g = node("g", { class: cls });
    g.append(line, label);
    return {
        g,
        /** From `a` to `b` along the line `across`: upright, or lying. */
        place(upright: boolean, across: number, a: number, b: number, text = name): void {
            const from = Math.min(a, b), to = Math.max(a, b), head = Math.min(5, (to - from) / 2);
            const p = (along: number, side: number) => upright ? `${across + side} ${along}` : `${along} ${across + side}`;
            line.setAttribute("d", `M${p(from, -5)}L${p(from, 5)}M${p(to, -5)}L${p(to, 5)}M${p(from, 0)}L${p(to, 0)}`
                + `M${p(from + head, -3.5)}L${p(from, 0)}L${p(from + head, 3.5)}M${p(to - head, -3.5)}L${p(to, 0)}L${p(to - head, 3.5)}`);
            label.textContent = text;
            const middle = (from + to) / 2;
            if (upright) {
                const x = across - 9;
                label.setAttribute("x", String(x));
                label.setAttribute("y", String(middle));
                label.setAttribute("transform", `rotate(-90 ${x} ${middle})`);
            } else {
                label.setAttribute("x", String(middle));
                label.setAttribute("y", String(across - 5));
            }
        },
    };
}

export function wavePlot(names: { amplitude: string; offset: string; duty: string }, span_v: number, pin?: string) {
    const el = node("svg", { viewBox: `0 0 ${WIDTH} ${HEIGHT}`, class: "waveplot" });
    const zero = node("line", { class: "zero", x1: LEFT, x2: RIGHT }), zeroText = node("text", { class: "zero", x: AT_MIDDLE + 7 });
    zeroText.textContent = "0";
    const middle = node("line", { class: "offset guide", x1: LEFT, x2: AT_MIDDLE });
    const guides = node("path", { class: "amplitude guide" }), shares = node("path", { class: "duty guide" }), periods = node("path", { class: "period guide" });
    const signal = node("path", { class: "signal" });
    const amplitude = arrow("amplitude", names.amplitude), offset = arrow("offset", names.offset), duty = arrow("duty", names.duty), period = arrow("period", "");
    el.append(zero, zeroText, middle, guides, shares, periods, signal, amplitude.g, offset.g, duty.g, period.g);
    if (pin) { // where this signal comes out: two outputs of a board are two pins
        const at = node("text", { class: "pin", x: WIDTH - 6, y: 17, "text-anchor": "end" });
        at.textContent = pin;
        el.append(at);
    }

    function show(w: Wave, has: Arrows): void {
        const dc = w.shape === "DC";
        const middle_v = dc && !has.offset ? w.amplitude_v : w.offset_v; // DC of an output with no middle level stands at its amplitude
        const swing = dc ? 0 : w.amplitude_v, low = middle_v - swing / 2, high = middle_v + swing / 2;
        // the scale holds what the output can give, so that a change is seen as a change
        const bottom = Math.min(0, low), top = Math.max(span_v, high);
        const y = (v: number) => BOTTOM - (v - bottom) / (top - bottom) * (BOTTOM - TOP);
        let d = "";
        const points = 2 * PERIOD, share = Math.min(0.99, Math.max(0.01, w.duty));
        for (let i = 0; i <= points; i++) {
            const x = i === points ? 1 - 1e-6 : i / PERIOD % 1;
            const v = low + level(w.shape, x, share, w.table) * swing;
            d += `${i ? "L" : "M"}${LEFT + i} ${y(v).toFixed(1)}`;
        }
        signal.setAttribute("d", d);
        signal.classList.toggle("off", !w.on);
        zero.setAttribute("y1", String(y(0)));
        zero.setAttribute("y2", String(y(0)));
        zeroText.setAttribute("y", String(y(0) + 3));

        const amplitudes = has.amplitude && (dc ? high > 0 : swing > 0), offsets = has.offset, duties = has.duty;
        amplitude.g.style.display = guides.style.display = amplitudes ? "" : "none";
        if (amplitudes) {
            const from = y(dc ? 0 : low); // the amplitude of DC is its height over zero
            guides.setAttribute("d", `M${AT_AMPLITUDE} ${y(high)}H${RIGHT}M${AT_AMPLITUDE} ${from}H${RIGHT}`);
            amplitude.place(true, AT_AMPLITUDE, y(high), from);
        }
        offset.g.style.display = middle.style.display = offsets ? "" : "none";
        if (offsets) {
            middle.setAttribute("y1", String(y(w.offset_v)));
            middle.setAttribute("y2", String(y(w.offset_v)));
            offset.place(true, AT_MIDDLE, y(0), y(w.offset_v)); // right of the signal
        }
        duty.g.style.display = shares.style.display = duties ? "" : "none";
        if (duties) {
            const to = LEFT + share * PERIOD;
            shares.setAttribute("d", `M${LEFT} ${AT_DUTY}V${y(high)}M${to} ${AT_DUTY}V${y(high)}`);
            duty.place(false, AT_DUTY, LEFT, to);
        }
        const waves = w.shape !== "DC" && w.shape !== "Noise" && w.frequency_hz > 0;
        period.g.style.display = periods.style.display = waves ? "" : "none";
        if (waves) {
            periods.setAttribute("d", `M${LEFT + PERIOD} ${y(low)}V${AT_PERIOD}M${LEFT} ${y(low)}V${AT_PERIOD}`);
            period.place(false, AT_PERIOD, LEFT, LEFT + PERIOD, si(1 / w.frequency_hz, "s", 3));
        }
    }
    return { el, show };
}
