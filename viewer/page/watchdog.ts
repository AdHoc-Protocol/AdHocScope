// Watches the voltage and calls out when it leaves the limits: a tone and a buzz of this device and a message. It hears
// what the page receives, so it needs captures ( trigger in Auto ) or a stream.

import { Bench, Seen } from "./bench";
import { field, h, key, named, si, split, symbolWord, t } from "./ui";
import { moment, timeText } from "./when";
import { fresh, load, save } from "../core/kept.ts";

const AGAIN_MS = 10_000; // while it stays outside

export class Watchdog {
    private on = false;
    private outside = false;
    private calledAt = 0;
    private count = 0;
    private audio: AudioContext | undefined;
    private readonly low = named(h("input", { type: "number", step: "0.1", placeholder: "—", class: "volts" }), t("Alarm below, V"));
    private readonly high = named(h("input", { type: "number", step: "0.1", placeholder: "—", class: "volts" }), t("Alarm above, V"));
    private readonly last = h("p", { class: "note" });
    private readonly arm = key("bell", t("Watch"), () => this.toggle(), t("Watch"));
    readonly content: Node[];
    private readonly bench: Bench;

    constructor(bench: Bench) {
        this.bench = bench;
        const was = load("Watchdog"), shown = (v: number | undefined) => v === undefined ? "" : String(+v.toPrecision(6));
        this.low.value = shown(was?.below);
        this.high.value = shown(was?.above);
        const keep = () => {
            this.outside = false;
            const pack = fresh("Watchdog"), limit = (input: HTMLInputElement) => input.value === "" ? undefined : +input.value;
            pack.below = limit(this.low);
            pack.above = limit(this.high);
            save("Watchdog", pack);
        };
        this.low.onchange = this.high.onchange = keep;
        this.content = [
            // the upper limit over the lower one, as they lie on the screen
            split([field(symbolWord("limitAbove", t("above")), this.high, "V"), field(symbolWord("limitBelow", t("below")), this.low, "V")],
                [this.arm]),
            this.last,
        ];
    }

    private toggle(): void {
        this.on = !this.on;
        this.outside = false;
        this.count = 0;
        this.arm.classList.toggle("on", this.on);
        if (this.on) {
            this.audio ??= new AudioContext(); // a browser gives sound only to a page a hand has touched
            void this.audio.resume();
            this.last.textContent = t("Watching");
        } else this.last.textContent = "";
    }

    see(v: Seen): void {
        if (!this.on) return;
        const low = this.low.value === "" ? -Infinity : +this.low.value, high = this.high.value === "" ? Infinity : +this.high.value;
        const under = v.min < low, over = v.max > high;
        if (!under && !over) { this.outside = false; return; }
        const now = Date.now();
        if (this.outside && now - this.calledAt < AGAIN_MS) return;
        if (!this.outside) this.count++;
        this.outside = true;
        this.calledAt = now;
        const what = ` · ${si(over ? v.max : v.min, "V", 3)} ${t(over ? "above" : "below")} ${si(over ? high : low, "V", 3)}`;
        this.last.replaceChildren(moment(now), `${what} · ${t("times")}: ${this.count}`);
        this.bench.toast(timeText(now) + what, true);
        this.tone();
        navigator.vibrate?.([200, 100, 200]);
    }

    private tone(): void {
        const a = this.audio;
        if (!a) return;
        for (let i = 0; i < 3; i++) {
            const source = a.createOscillator(), level = a.createGain(), at = a.currentTime + i * 0.25;
            source.frequency.value = 880;
            level.gain.value = 0.2;
            source.connect(level).connect(a.destination);
            source.start(at);
            source.stop(at + 0.18);
        }
    }
}
