// Probe mode: touch a point - the settings are found, what is there is written large and said aloud, and stays
// after the probe is off. For looking over a board without looking at the instrument or touching its keys.

import { profile, nearest, dcCoupling, autoMode, type Settings } from "../core/panel.ts";
import type { Capture } from "../core/dsp.ts";
import { Bench } from "./bench";
import { Decoder } from "./decoder";
import { Speech } from "./voice";
import { invitation, spoken } from "./speak.ts";
import type { Setting } from "./line.ts";
import type { Identity, Kind } from "./signal.ts";
import { Touch, glance, threshold } from "./probe.ts";
import { icon } from "./icons";
import { h, key, named, split, t } from "./ui";

const SETTLE_MS = 400; // an answer is believed when the signal stays of one kind this long

interface Answer { id: Identity; setting: Setting | undefined; text: string; notes: string }

export class Probe {
    private touch: Touch | undefined; // while the mode is on
    private saved: Settings | undefined; // the panel as it was
    private candidate: { kind: Kind; since: number } | undefined;
    private now: Answer | undefined;  // what is being read
    private kept: Answer | undefined; // what of this touch stays on the screen: a signal says more than a quiet level
    private said: Kind | undefined;   // what of this touch was last said aloud
    private readonly name = h("b");
    private readonly rest = h("span");
    private readonly hint = h("small");
    private readonly voice = named(h("input", { type: "checkbox", onchange: () => this.voiced() }), t("Say aloud"));
    readonly el = h("div", { class: "touched", hidden: true },
        h("div", { class: "touched-head" }, h("label", { class: "check" }, this.voice, icon("beep"), h("span", { textContent: t("Say aloud") })),
            key("close", t("Close"), () => this.stop())),
        this.name, this.rest, this.hint);
    readonly startKey = key("probe", t("Probe mode"), () => { if (this.touch) this.stop(); else this.start(); }, t("Start"));
    readonly content: Node[] = [
        split([h("p", { class: "note", textContent: t("Touch a point with the probe: the instrument sets itself, names what is there and says it. Take the probe away, and the answer stays.") })], [this.startKey]),
    ];
    private readonly bench: Bench;
    private readonly decoder: Decoder;
    private readonly speech: Speech;

    constructor(bench: Bench, decoder: Decoder, speech: Speech) {
        this.bench = bench;
        this.decoder = decoder;
        this.speech = speech;
        this.voice.checked = speech.aloud;
        speech.watch(() => { this.voice.checked = speech.aloud; });
        decoder.answered = (id, setting, text, notes) => this.hear({ id, setting, text, notes });
    }

    get on(): boolean { return this.touch !== undefined; }

    /** What stands on the card: of the touch being read, or of the last one. */
    get answer(): { id: Identity; setting: Setting | undefined } | undefined {
        return this.touch?.phase === "held" ? this.kept : this.now;
    }

    start(): void {
        if (this.touch) return;
        if (!this.bench.device().connected) { this.bench.toast(t("Not connected"), true); return; }
        this.saved = structuredClone(this.bench.panel().settings);
        this.bench.unstream(); // the captures are what is watched
        this.touch = new Touch();
        this.now = this.kept = undefined;
        this.search();
        this.pressed(true);
        this.el.hidden = false;
        this.el.parentElement?.classList.add("probing");
        this.render();
        this.bench.uncover();
        this.speech.say(invitation(this.speech.lang)); // said at the press of a key, a browser lets the page speak from then on
    }

    /** Ends the mode; the panel gets back what it had, and the instrument with it, unless it is gone. */
    stop(restore = true): void {
        if (!this.touch) return;
        this.touch = undefined;
        this.pressed(false);
        this.el.hidden = true;
        this.el.parentElement?.classList.remove("probing");
        this.speech.hush();
        const was = this.saved;
        if (!restore || !was) return;
        Object.assign(this.bench.panel().settings, was);
        if (this.bench.device().connected) this.bench.apply();
    }

    private pressed(on: boolean): void {
        this.startKey.classList.toggle("on", on);
        this.startKey.querySelector("span")!.textContent = t(on ? "Stop" : "Start");
    }

    /** What the input is set to while nothing is on the probe: a logic level and a period of the mains. */
    private search(): void {
        const i = this.bench.input(), set = this.bench.panel().settings, input = set.channel[i];
        set.inputs = 1 << i; // the probed input alone, as fast as it goes
        set.lines = 0;
        set.digital = set.digitalFocus = false;
        set.acquire = 0;
        set.position = 150;
        set.triggerMode = autoMode();
        set.source = i;
        set.timeDiv = nearest(profile.tdiv_ns, 5_000_000);
        Object.assign(input, { coupling: dcCoupling(), voltsDiv: nearest(profile.vdiv_mv, profile.probes[input.probe] === 10 ? 200 : 1000), offset: -75 });
        this.bench.apply();
    }

    see(frame: Capture): void {
        const touch = this.touch;
        if (!touch) return;
        const before = touch.phase;
        const act = touch.see(glance(frame.samples, frame.sampleRateHz, frame.low, frame.high, frame.step), performance.now(), threshold(frame.high - frame.low));
        if (before === "tuning" && touch.phase === "reading") this.fresh();
        if (act === "tune") {
            this.now = this.kept = undefined;
            this.said = undefined;
            void this.bench.autoSet().then(() => this.tuned());
        } else if (act === "search") this.search();
        if (before !== touch.phase) this.render();
    }

    /** The settings for what is on the probe are chosen. */
    tuned(): void {
        if (!this.touch) return;
        this.touch.tuned(performance.now());
        this.fresh();
        this.render();
    }

    private fresh(): void {
        this.candidate = undefined;
        this.decoder.renew();
    }

    /** An answer of the decoder over a capture. */
    private hear(answer: Answer): void {
        if (this.touch?.phase !== "reading") return;
        const now = performance.now(), kind = answer.id.kind;
        if (this.candidate?.kind !== kind) this.candidate = { kind, since: now };
        if (now - this.candidate.since < SETTLE_MS) return;
        this.now = answer;
        if (kind !== "steady" || !this.kept || this.kept.id.kind === "steady") this.kept = answer;
        this.render();
        // once for what is found; a line that falls quiet between its words is not told anew
        if (kind !== this.said && (kind !== "steady" || this.said === undefined)) {
            this.said = kind;
            this.speech.say(spoken(answer.id, answer.setting, this.speech.lang));
        }
    }

    private render(): void {
        const phase = this.touch?.phase;
        const answer = phase === "reading" ? this.now : phase === "held" ? this.kept : undefined;
        const parts = answer?.text.split(" · ") ?? [];
        this.name.textContent = answer ? parts[0]
            : phase === "tuning" || phase === "reading" ? t("Setting up…") : t("Touch a point with the probe");
        this.rest.textContent = parts.slice(1).join(" · ");
        this.hint.textContent = phase === "held" ? (answer ? t("Held: the probe is off") : t("Touch a point with the probe"))
            : answer?.notes ?? "";
        this.el.classList.toggle("held", phase === "held");
    }

    private voiced(): void {
        this.speech.aloud = this.voice.checked;
        const answer = this.now ?? this.kept;
        if (answer) this.speech.say(spoken(answer.id, answer.setting, this.speech.lang));
    }
}
