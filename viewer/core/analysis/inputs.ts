// A capture as the math trace reads it: volts at the probe tips as read, the logic lines that are taken. With peak
// detection an input is the middles of its pairs, at half the rate.

import type { Frame } from "../dsp.ts";
import type { Input } from "./types.ts";

export function inputsOf(f: Frame): Input[] {
    const per = f.peak ? 2 : 1, rate_hz = f.rate / per, start_s = -f.triggerIndex / f.rate, out: Input[] = [];
    f.traces.forEach((trace, i) => {
        if (!trace) return;
        const read = trace.volts, volts = new Float32Array(Math.floor(read.length / per));
        if (per === 1) volts.set(read);
        else for (let k = 0; k < volts.length; k++) volts[k] = (read[2 * k] + read[2 * k + 1]) / 2;
        out.push({ name: `ch${i + 1}`, volts, rate_hz, start_s, step_v: trace.step, low_v: trace.low, high_v: trace.high });
    });
    const logic = f.logic;
    if (logic) {
        const instants = f.traces.find(x => x)?.volts.length ?? logic.length, step = logic.length === instants ? per : 1;
        for (let n = 0; n < 16; n++) {
            if (!(f.lines >>> n & 1)) continue;
            const bits = new Uint8Array(Math.floor(logic.length / step));
            for (let k = 0; k < bits.length; k++) bits[k] = logic[k * step] >>> n & 1;
            out.push({ name: `d${n}`, bits, rate_hz, start_s });
        }
    }
    return out;
}
