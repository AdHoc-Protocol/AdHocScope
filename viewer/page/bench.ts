// What the tools of the page ( logger, watchdog, frequency response, decoder, comparison ) get from it, and the large
// area their charts are shown in. They read one line at a time, in volts at the probe tip: the chosen input, or the
// chosen line of the logic inputs.

import type { Device } from "../core/device.ts";
import type { Capture } from "../core/dsp.ts";
import type { Panel } from "../core/panel.ts";
import { h, key, t } from "./ui";

/** Volts at the probe tip over a capture or a piece of the stream. */
export interface Seen { min: number; avg: number; max: number }

export interface Note { from: number; to: number; text: string; short?: string; bad?: boolean } // seconds from the trigger

/** The line the samples of the stream are of: how fast, the window of the input, volts of one code. */
export interface Line { rate: number; low: number; high: number; step: number; ac: boolean }

/** Who takes the gap-free samples, volts: `ended` - no more come, whoever stopped them. */
export interface Sink { samples(volts: Float32Array, line: Line): void; lost(count: number): void; ended(): void }

export interface Bench {
    device(): Device;
    panel(): Panel;
    /** The input the tools are of: the chosen one while both are read, else CH1. */
    input(): number;
    toast(text: string, bad?: boolean): void;
    /** The next capture that arrives, or undefined after `ms`. */
    nextCapture(ms: number): Promise<Capture | undefined>;
    /** Words over the trace of the screen. */
    annotate(notes: readonly Note[]): void;
    /** What is on the screen is read again: how to read it has changed, and a stopped capture brings nothing new. */
    reread(): void;
    /** What is on the probe, over the screen; empty: nothing to tell. */
    say(text: string): void;
    /** The sample stream at about `rate` to `to` in place of captures. */
    stream(rate: number, to: Sink): void;
    /** Captures again, whoever took the stream. */
    unstream(): void;
    /** Finds the settings for what is on the probe; false: it could not. */
    autoSet(): Promise<boolean>;
    /** Sets the instrument as the panel stands now, after a tool has changed the panel. */
    apply(): void;
    lab: Lab;
    /** On a phone an open sheet leaves the chart no room: closes it. */
    uncover(): void;
}

/** Whether samples stand at an end of the window of the input, so that the signal beyond it is not seen. The bottom of
    a window that begins at 0 V is where a signal to ground rests: nothing is cut there. */
export function clipped(v: ArrayLike<number>, low: number, high: number, step: number): boolean {
    const under = low < -8 * step ? low + 8 * step : -Infinity, over = high - 8 * step;
    let n = 0;
    for (let i = 0; i < v.length; i++) if (v[i] <= under || v[i] >= over) n++;
    return n > v.length * 0.002;
}

/** One chart at a time over the lower part of the screen. */
export class Lab {
    private owner = "";
    private readonly title = h("b");
    private readonly body = h("div", { class: "lab-body" });
    private closed: (() => void) | undefined;
    readonly el = h("div", { class: "lab", hidden: true },
        h("div", { class: "lab-head" }, this.title, h("span", { class: "gap" }), key("close", t("Close"), () => this.hide())), this.body);

    /** Gives the area to `owner`; `build` fills it when it was somebody else's. */
    show(owner: string, title: string, build: (host: HTMLElement) => void, closed?: () => void): void {
        this.el.hidden = false;
        this.title.textContent = title;
        if (this.owner === owner) return;
        this.closed?.();
        this.owner = owner;
        this.closed = closed;
        this.body.replaceChildren();
        build(this.body);
    }

    shows(owner: string): boolean { return !this.el.hidden && this.owner === owner; }

    hide(): void {
        this.el.hidden = true;
        this.closed?.();
        this.closed = undefined;
        this.owner = "";
    }
}
