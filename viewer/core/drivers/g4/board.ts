// The settings of a board without keys of its own, followed by the screen ( follow.ts ), with whose each of them is: a
// page must not write over what another set - another page, a program, an AI through the gateway - not even when a
// calibration or a wiring changes what its own panel means in the board's codes. Used for the STM32F103 too.

import { Follow, timeTo } from "../../follow.ts";
import type { Settings, Told } from "../../device.ts";

/** The settings of the time base: each is followed by itself. */
const TIME = ["timeDiv", "position", "inputs", "lines", "acquire"] as const;
export type TimeBase = Pick<Settings, typeof TIME[number]>;
/** A board tells the rate and the length it makes of an order, not those it was asked, and the two can be those of the
    next time base as well. What it tells this soon after an order of this page it made of that order. */
const ANSWER_MS = 1000;
interface Sampling { rate_hz: number; length: number }

export class BoardFollow extends Follow {
    /** Settings the board has that this page did not make. */
    private readonly theirs = new Set<string>();
    /** The time base of the last order, until when an answer to it is taken, and that answer. */
    private order = { timeDiv: 0, until: 0 };
    private answer: Sampling & { timeDiv: number } | undefined;

    override sent(key: string, value: number | boolean): void {
        super.sent(key, value);
        this.theirs.delete(key);
    }

    override has(key: string, value: number | boolean, put: (told: Told) => void): void {
        super.has(key, value, told => {
            this.theirs.add(key);
            put(told);
        });
    }

    /** The screen took this setting as it stood. */
    took(key: string, value: number | boolean): void {
        this.sent(key, value);
        this.theirs.add(key);
    }

    /** What the board has of `key` is what this page set. */
    mine(key: string): boolean { return !this.theirs.has(key); }

    /** An order of the sampling: what the board makes of it is not known yet. */
    sentTime(time: TimeBase): void {
        for (const key of TIME) this.sent(key, time[key]);
        this.order = { timeDiv: time.timeDiv, until: performance.now() + ANSWER_MS };
        this.answer = undefined;
    }

    /** The time base of what the board tells, where that is what it made of an order of this page. */
    placeOf(made: Sampling): number | undefined {
        const { timeDiv, until } = this.order;
        if (performance.now() < until) this.answer = { rate_hz: made.rate_hz, length: made.length, timeDiv };
        const a = this.answer;
        return a && a.rate_hz === made.rate_hz && a.length === made.length ? a.timeDiv : undefined;
    }

    tookTime(time: TimeBase): void { for (const key of TIME) this.took(key, time[key]); }

    /** `also` - what a driver does once a setting of the time base is known to be another's. */
    hasTime(time: TimeBase, also?: () => void): void {
        for (const key of TIME) this.has(key, time[key], told => {
            timeTo(told, { [key]: time[key] });
            also?.();
        });
    }

    mineTime(): boolean { return TIME.every(key => this.mine(key)); }

    override reset(): void {
        super.reset();
        this.theirs.clear();
        this.order = { timeDiv: 0, until: 0 };
        this.answer = undefined;
    }
}
