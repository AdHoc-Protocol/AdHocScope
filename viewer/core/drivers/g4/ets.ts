// Equivalent-time sampling: a rate above what the converters give, put together out of captures of a repeating signal.
// The instrument tells where between two instants the trigger fell ( to one clock of its core ), so each capture lands
// on its own places of a finer grid; a few of them fill it. A signal that does not repeat shows as noise: then ask a
// rate the instrument has.

import { bitsOf } from "../../panel.ts";
import { listOf16, nextPlace, type Frame, type List16 } from "./scope.ts";

const MOST = 16;                    // places between two instants

export class Ets {
    private places = 0;
    private key = "";
    private sums: Float32Array[] = [];
    private counts: Uint16Array[] = [];
    /** What is given out, filled in turn as the frames of the instrument are ( Scope.keep() ). */
    private made: Uint16Array[][] = [[], [], []];
    private turn = 0;
    private kept = -1;

    reset(): void { this.places = 0; }
    keep(): void { this.kept = this.turn; }

    /** `wanted` - instants a second asked for. Returns the frame as it is, or the finer one. */
    take(f: Frame, wanted: number): Frame {
        const times = Math.min(MOST, Math.floor(wanted / f.rate_hz * 1.02));
        if (times < 2 || !f.triggered || f.logic || f.acquire === 2 || !f.inputs) return f;
        const inputs = bitsOf(f.inputs), n = f.ch[inputs[0]]!.size * times;
        const key = times + " " + n + " " + f.rate_hz + " " + f.inputs + " " + f.range.join() + " " + f.trigger_index;
        if (this.places !== times || this.key !== key) {
            this.places = times;
            this.key = key;
            this.made = [[], [], []];
            this.kept = -1;
            this.sums = inputs.map(() => new Float32Array(n));
            this.counts = inputs.map(() => new Uint16Array(n));
            for (const set of this.made) for (let k = 0; k < inputs.length; k++) set.push(new Uint16Array(n));
        }
        // the trigger fell `trigger_offset` of an instant after instant trigger_index: sample i is that much earlier
        const shift = Math.round(f.trigger_offset * times), made = this.made[this.turn = nextPlace(this.turn, this.kept)];
        const ch: (List16 | undefined)[] = f.ch.slice();
        for (let k = 0; k < inputs.length; k++) {
            const c = f.ch[inputs[k]]!, v = c.array(), sum = this.sums[k], count = this.counts[k];
            for (let i = 0, at = 0 - shift | 0; i < c.size; i++, at += times) { // | 0: never -0, which would make `at` a float
                if (at < 0 || at >= n) continue;
                if (count[at] >= 8) { sum[at] = sum[at] * 7 / 8; count[at] = 7; }    // the old ones fade out
                sum[at] += v[i];
                count[at]++;
            }
            ch[inputs[k]] = listOf16(filled(sum, count, made[k]));
        }
        return { ...f, rate_hz: f.rate_hz * times, trigger_index: f.trigger_index * times, trigger_offset: 0, taken: undefined, ch };
    }
}

/** The means of the places; a place nothing fell on yet lies on the line between its neighbours. */
function filled(sum: Float32Array, count: Uint16Array, out: Uint16Array): Uint16Array {
    const n = sum.length;
    let last = -1;
    for (let i = 0; i < n; i++) {
        if (!count[i]) continue;
        out[i] = sum[i] / count[i] + 0.5 | 0;
        const from = last < 0 ? out[i] : out[last];
        for (let j = last + 1; j < i; j++) out[j] = from + (out[i] - from) * (j - last) / (i - last) + 0.5 | 0;
        last = i;
    }
    for (let j = last + 1; j < n; j++) out[j] = last < 0 ? 0 : out[last];
    return out;
}
