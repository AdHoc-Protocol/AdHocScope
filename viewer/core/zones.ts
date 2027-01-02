// The zone trigger of the page: rectangles on the screen that the signal must pass through, or must not. A capture that
// does not meet them all is not shown. It is the page that looks: the instrument does not trigger on a zone, and only
// captures that reach the page are judged. No DOM; page/zones.ts draws the zones and takes the pointer.
//
// A zone stands at times from the trigger and at volts at the tip of the probe, so it moves with the signal when a scale
// or a position changes.

import type { Trace } from "./dsp.ts";

export interface Zone {
    input: number;
    from: number; to: number;   // seconds from the trigger, from <= to
    low: number; high: number;  // volts at the tip, low <= high
    /** The signal must not enter it; false: it must. */
    not: boolean;
}

export const MOST_ZONES = 8;

/** The zone between two opposite corners, taken in any order. */
export const zoneOf = (input: number, t0: number, t1: number, v0: number, v1: number, not: boolean): Zone =>
    ({ input, from: Math.min(t0, t1), to: Math.max(t0, t1), low: Math.min(v0, v1), high: Math.max(v0, v1), not });

/* Where a value, or a band from `bottom` to `top`, stands to the voltages `low` ... `high` of a zone: 1 under them,
   2 over them, 3 in them; 0: it is no number. */
const side = (bottom: number, top: number, low: number, high: number): number =>
    bottom > high ? 2 : top < low ? 1 : bottom <= high ? 3 : 0;

/** Whether the trace enters the rectangle. The trace is what the screen draws: straight from sample to sample, so a
    segment that crosses the rectangle between two samples is in it. With `pairs` the samples are the lowest and the
    highest of each instant and the trace is the band between them. Sample `i` stands `(i - trigger) / rate` seconds from
    the trigger; what of the zone lies outside the record holds nothing. Nothing is allocated.

    A trace is one line without breaks, so over the times of the zone it takes every voltage between its lowest and its
    highest there: it enters the rectangle exactly when it is found in the voltages of the zone, or both under and over
    them. */
export function enters(v: ArrayLike<number>, rate: number, trigger: number, z: Zone, pairs: boolean): boolean {
    const n = pairs ? v.length & ~1 : v.length;
    if (!n) return false;
    // the times of the zone in samples, cut to the record
    let a = z.from * rate + trigger, b = z.to * rate + trigger;
    if (b < 0 || a > n - 1) return false;
    if (a < 0) a = 0;
    if (b > n - 1) b = n - 1;
    const low = z.low, high = z.high;
    let seen = 0; // what side() has said so far
    if (!pairs) {
        // the two ends, between the samples they fall on; then the samples inside
        for (let e = 0; e < 2; e++) {
            const at = e ? b : a, k = Math.floor(at), x = at > k ? v[k] + (v[k + 1] - v[k]) * (at - k) : v[k];
            if ((seen |= side(x, x, low, high)) === 3) return true;
        }
        for (let i = Math.ceil(a), end = Math.floor(b); i <= end; i++) {
            const x = v[i];
            if ((seen |= side(x, x, low, high)) === 3) return true;
        }
        return false;
    }
    // Pairs: the band of pair p holds over the samples 2p ... 2p+1, and goes straight to the band of the next pair from
    // there to sample 2p+2. A smoothed pair may stand the other way round: the lower of the two is the bottom.
    // The whole pairs whose flat part meets the times of the zone:
    for (let p = Math.max(0, Math.ceil((a - 1) / 2)), end = Math.floor(b / 2); p <= end; p++) {
        const x = v[2 * p], y = v[2 * p + 1];
        if ((seen |= x < y ? side(x, y, low, high) : side(y, x, low, high)) === 3) return true;
    }
    // and an end of the zone that falls between two pairs:
    for (let e = 0; e < 2; e++) {
        const at = e ? b : a, p = Math.floor(at / 2), s = at - 2 * p - 1;
        if (s <= 0) continue;
        const x = v[2 * p], y = v[2 * p + 1], nx = v[2 * p + 2], ny = v[2 * p + 3];
        const bottom = (x < y ? x : y) * (1 - s) + (nx < ny ? nx : ny) * s, top = (x < y ? y : x) * (1 - s) + (nx < ny ? ny : nx) * s;
        if ((seen |= side(bottom, top, low, high)) === 3) return true;
    }
    return false;
}

/** The zones and the count of what they have judged. A zone of an input that a capture does not hold says nothing of it. */
export class ZoneTrigger {
    readonly zones: Zone[] = [];
    /** Switched off, the zones stay and judge nothing. */
    on = true;
    /** Captures judged since the zones last changed, and those of them that met every zone. */
    taken = 0;
    passed = 0;
    /** When the last one passed, ms of the caller's clock; -Infinity: none yet. */
    passedAt = -Infinity;

    /** Whether a capture of these traces is judged. */
    judges(traces: readonly (Trace | undefined)[]): boolean {
        if (!this.on) return false;
        for (let i = 0; i < this.zones.length; i++) if (traces[this.zones[i].input]) return true;
        return false;
    }

    /** Whether the capture meets every zone: enters each one it must, and none it must not. */
    meets(traces: readonly (Trace | undefined)[], rate: number, trigger: number, pairs: boolean): boolean {
        for (let i = 0; i < this.zones.length; i++) {
            const z = this.zones[i], t = traces[z.input];
            if (t && enters(t.shown, rate, trigger, z, pairs) === z.not) return false;
        }
        return true;
    }

    /** meets(), counted. */
    judge(traces: readonly (Trace | undefined)[], rate: number, trigger: number, pairs: boolean, now: number): boolean {
        const ok = this.meets(traces, rate, trigger, pairs);
        this.taken++;
        if (ok) { this.passed++; this.passedAt = now; }
        return ok;
    }

    /** The count starts anew: the zones are others now. */
    reset(): void {
        this.taken = this.passed = 0;
        this.passedAt = -Infinity;
    }

    add(z: Zone): boolean {
        if (this.zones.length >= MOST_ZONES) return false;
        this.zones.push(z);
        this.reset();
        return true;
    }

    remove(z: Zone): void {
        const at = this.zones.indexOf(z);
        if (at < 0) return;
        this.zones.splice(at, 1);
        this.reset();
    }

    clear(): void {
        this.zones.length = 0;
        this.reset();
    }
}

/** How long a re-arm waits for the instrument to say that it stands, ms. */
export const STAND_WAIT_MS = 500;

/** Single with zones: the instrument takes one capture and stands. One that does not meet the zones is followed by
    arming it again, until one does - that one stays in the instrument, for its record memory too. Only a single shot that
    this page has asked for is armed again; what is taken between one shot and the arming of the next is not seen. */
export class SingleHunt {
    /** The page has asked the instrument to run, and no capture has been shown since. */
    private asked = false;
    private timer: ReturnType<typeof setTimeout> | undefined;
    private readonly arm: () => void;

    constructor(arm: () => void) { this.arm = arm; }

    /** An arming is on its way: the acquisition goes on though the instrument may stand. */
    get pending(): boolean { return this.timer !== undefined; }

    /** The page asked for run or stop. */
    run(go: boolean): void {
        this.asked = go;
        this.drop();
    }

    /** A capture of a single shot is on the screen: the shot is over. */
    accept(): void { this.run(false); }

    /** A capture of a single shot did not meet the zones. `stands`: the instrument has said it stopped; else the arming
        waits for that ( stood ), so that the word of the stop does not come after it. */
    reject(stands: boolean): void {
        if (this.asked) this.soon(stands ? 0 : STAND_WAIT_MS);
    }

    /** The instrument says it stands. Without a rejected capture before it, it is a stop at the instrument or by another
        viewer: nothing is armed. */
    stood(): void {
        if (this.timer !== undefined) this.soon(0);
    }

    private drop(): void {
        if (this.timer !== undefined) clearTimeout(this.timer);
        this.timer = undefined;
    }

    private soon(ms: number): void {
        this.drop();
        this.timer = setTimeout(() => { this.timer = undefined; this.arm(); }, ms);
    }
}
