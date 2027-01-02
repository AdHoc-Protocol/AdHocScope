// Persistence of the main screen, on the page: the choice of its time, kept in this browser, and the picture of the
// counts ( core/persist.ts ) drawn between the graticule and the traces, each input in its pen.

import { Persistence, screenOf, type PersistenceHost } from "../core/persist.ts";
import { INPUTS, profile } from "../core/panel.ts";
import type { Frame } from "../core/dsp.ts";
import { fresh, load, save } from "../core/kept.ts";
import { css, seriesPen } from "./screen";
import { field, h, key, named, si, t } from "./ui";

/** How long a capture stays, seconds. */
const KEPT = ["0", "0.5", "2", "10", "Infinity"];
/** The picture is made anew no oftener than this, ms: a glow needs no more, and of a noisy full screen it costs some. */
const PICTURE_MS = 30;

export interface AfterglowHost extends PersistenceHost {
    /** Draws the screen again. */
    repaint(): void;
}

export class Afterglow {
    /** The control: how long, and clear. */
    readonly el: HTMLElement;
    private readonly gathered: Persistence;
    private readonly clearKey: HTMLButtonElement;
    private readonly canvas = document.createElement("canvas");
    private image: ImageData | undefined;
    private readonly colors = new Uint32Array(INPUTS);
    private timer: number | undefined;      // of the fading
    private madeAt = 0;
    private later: number | undefined;       // of a picture that was put off
    /** What it cost so far, for a look in the console: times and ms spent, of captures and of frames painted. */
    readonly cost = { captures: 0, captureMs: 0, paints: 0, paintMs: 0 };
    private readonly host: AfterglowHost;

    constructor(host: AfterglowHost) {
        this.host = host;
        this.gathered = new Persistence(host);
        const instrument = screenOf(profile.instrument.INSTRUMENT);
        const select = h("select", { class: "long", onchange: () => {
            const pack = fresh("XY");
            pack.instrument = instrument;
            pack.persistence = +select.value;
            save("XY", pack);
            this.choose(pack.persistence);
            this.host.repaint();
        } }, ...KEPT.map(v => h("option", { value: v, textContent: v === "0" ? t("Off") : v === "Infinity" ? t("For good") : si(+v, "s", 2) })));
        this.clearKey = key("trash", t("Clear the traces"), () => this.clear(), t("Clear"));
        this.el = h("div", { class: "afterglow" }, field(t("Persistence"), named(select, t("Persistence"))), h("div", { class: "keys" }, this.clearKey));
        Object.assign(this.el, { cost: this.cost });
        const kept = load("XY", instrument)?.persistence;
        select.value = KEPT.find(v => +v === kept) ?? "0";
        this.choose(+select.value);
    }

    /** The picture is made anew: a beam has another colour. */
    recolor(): void { this.gathered.dirty = this.gathered.outdated = true; }

    private choose(seconds: number): void {
        this.clearKey.disabled = !seconds;
        this.gathered.lasting(seconds);
    }

    /** Forgets what was gathered: another signal is on the screen. */
    clear(): void {
        if (!this.gathered.seconds) return;
        this.gathered.clear();
        this.host.repaint();
    }

    /** A capture that came, drawn or not. */
    take(frame: Frame): void {
        const began = performance.now();
        if (!this.gathered.take(frame)) return;
        this.fadeLater();
        this.cost.captures++;
        this.cost.captureMs += performance.now() - began;
    }

    /** Draws the picture over the plot, which is `width` x `height` canvas pixels at `left`, `top`. */
    paint(g: CanvasRenderingContext2D, left: number, top: number, width: number, height: number): void {
        const gathered = this.gathered;
        if (!gathered.seconds) return;
        const began = performance.now();
        if (g.canvas.clientWidth) { // a hidden screen keeps its grid
            const ratio = g.canvas.width / g.canvas.clientWidth;
            gathered.resize(width / ratio, height / ratio);
        }
        gathered.refresh();
        if (!gathered.density.captures) return;
        if (gathered.dirty) {
            const wait = this.madeAt + PICTURE_MS - began;
            if (wait <= 0 || gathered.outdated || !this.image) {
                this.madeAt = began;
                gathered.outdated = false;
                this.picture();
            }
            else this.later ??= window.setTimeout(() => { this.later = undefined; this.host.repaint(); }, wait);
        }
        g.drawImage(this.canvas, left, top, width, height);
        this.cost.paints++;
        this.cost.paintMs += performance.now() - began;
    }

    private picture(): void {
        const density = this.gathered.density, { width, height } = density;
        if (!this.image || this.image.width !== width || this.image.height !== height) {
            this.canvas.width = width;
            this.canvas.height = height;
            this.image = undefined;
        }
        const g = this.canvas.getContext("2d")!;
        this.image ??= g.createImageData(width, height);
        const inputs = this.host.settings().inputs;
        for (let i = 0; i < INPUTS; i++) {
            if (!(inputs >>> i & 1)) continue;
            const rgb = parseInt(css(seriesPen(i)).slice(1), 16);
            this.colors[i] = (rgb & 255) << 16 | rgb & 0xFF00 | rgb >> 16;
        }
        density.render(new Uint32Array(this.image.data.buffer), this.colors);
        g.putImageData(this.image, 0, 0);
        this.gathered.dirty = false;
    }

    /** With no capture coming the old ones go all the same. */
    private fadeLater(): void {
        if (this.timer !== undefined || !this.gathered.fading) return;
        this.timer = window.setTimeout(() => {
            this.timer = undefined;
            this.gathered.refresh();
            if (this.gathered.dirty) this.host.repaint();
            this.fadeLater();
        }, this.gathered.density.step);
    }
}
