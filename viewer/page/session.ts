// A recording looked at in time: the whole of it in a strip, the chosen window large. The window is panned and zoomed
// with the chart's own gestures; what is drawn comes from the index of the recording, a file of the computer read here,
// so hours are as quick as a second. The analog inputs share one scale of volts,
// the digital lines stand on lanes under them.

import uPlot from "../vendor/uplot/adhoc-uplot.es.js";
import { bitsOf } from "../core/panel.ts";
import { seriesOf, LINE0, type View } from "../core/view.ts";
import { axes, fit } from "./views";
import { css, lineColor, seriesName, seriesPen } from "./screen";
import { h, key, si, t } from "./ui";
import { moment } from "./when";

/** Where the windows of a recording come from. */
export interface SessionSource {
    name: string;
    view(from: number, to: number, columns: number): Promise<View>;
    /** The packs of a window as a data file. */
    part(from: number, to: number): Promise<Uint8Array>;
}

/** h:mm:ss with as many decimals of a second as a window of `span` seconds needs. */
function clock(seconds: number, span: number): string {
    const decimals = span < 0.01 ? 5 : span < 1 ? 3 : span < 60 ? 1 : 0;
    const whole = Math.floor(seconds), minutes = Math.floor(whole / 60);
    const rest = (seconds - minutes * 60).toFixed(decimals).padStart(decimals ? decimals + 3 : 2, "0");
    return `${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, "0")}:${rest}`;
}

/** The digits that tell apart the values between `lo` and `hi`: a small change on a large value needs more. */
function digits(lo: number, hi: number, least: number): number {
    const span = hi - lo, top = Math.max(Math.abs(lo), Math.abs(hi));
    return span > 0 && top > 0 ? Math.min(7, Math.max(least, Math.ceil(Math.log10(top / span)) + 2)) : least;
}

export class Session {
    private readonly title = h("h2");
    private readonly strip = h("canvas", { class: "session-strip" });
    private readonly host = h("div", { class: "session-plot" });
    private readonly when = h("p", { class: "session-when" });
    private readonly stats = h("p", { class: "session-stats" });
    private readonly go = h("input", { class: "wanted", placeholder: "0:00:00" });
    readonly el: HTMLElement;
    private source: SessionSource | undefined;
    private plot: uPlot | undefined;
    /** What the plot is made for, as the screen numbers it. */
    private series: number[] = [];
    private whole: View | undefined;
    private shown: View | undefined;
    private from = 0;
    private to = 0;          // not after `from`: all
    private busy = false;    // a window is being made
    private stale = false;   // another was wished meanwhile
    private setting = false; // the scale is set by us, not by a gesture
    private y: [number, number] = [-1, 1]; // the volts the inputs span

    /** `opened` takes the packs of the window: the views of the instrument show them. */
    constructor(private readonly opened: (bytes: Uint8Array) => void, private readonly say: (text: string, bad?: boolean) => void) {
        const zoom = (by: number) => () => this.ask((this.from + this.to) / 2 - (this.to - this.from) * by / 2, (this.from + this.to) / 2 + (this.to - this.from) * by / 2);
        const page = (by: number) => () => this.ask(this.from + (this.to - this.from) * by, this.to + (this.to - this.from) * by);
        this.go.onchange = () => {
            const at = this.go.value.split(":").reduce((s, part) => s * 60 + Number(part), 0), span = this.to - this.from;
            if (Number.isFinite(at)) this.ask(at - span / 2, at + span / 2);
        };
        this.el = h("section", { class: "session", hidden: true },
            h("header", {}, this.title, key("close", t("Close"), () => this.close(), undefined, "shut")),
            this.strip, this.host, this.when, this.stats,
            h("div", { class: "keys" },
                key("prev", t("Earlier"), page(-0.8)), key("next", t("Later"), page(0.8)),
                key("zoomIn", t("Zoom in"), zoom(0.5)), key("zoomOut", t("Zoom out"), zoom(2)),
                key("fit", t("Whole recording"), () => this.ask(0, 0), t("All")),
                this.go,
                key("open", t("Open in the instrument view"), () => void this.open(), t("Open"))));
        const seek = (e: PointerEvent) => {
            if (!this.whole || !(e.buttons & 1)) return;
            const at = (e.offsetX / this.strip.clientWidth) * this.whole.seconds, span = this.to - this.from;
            const start = Math.min(Math.max(at - span / 2, 0), Math.max(this.whole.seconds - span, 0));
            this.ask(start, start + span);
        };
        this.strip.onpointerdown = e => { this.strip.setPointerCapture(e.pointerId); seek(e); };
        this.strip.onpointermove = seek;
        // the plot takes what the lines under it leave: it is measured itself, not the whole of this view
        const sizes = new ResizeObserver(() => { if (this.plot) { fit(this.plot, this.host); this.paintStrip(); } });
        sizes.observe(this.host);
        sizes.observe(this.strip);
    }

    async show(source: SessionSource): Promise<void> {
        this.source = source;
        this.whole = this.shown = undefined;
        this.from = this.to = 0;
        this.title.textContent = source.name;
        this.when.textContent = this.stats.textContent = "";
        this.el.hidden = false;
        this.plot?.destroy();
        this.plot = undefined;
        try {
            const whole = await source.view(0, 0, this.columns(this.strip));
            if (this.source !== source) return;
            this.hold(whole);
            this.ask(0, 0);
        } catch (e) { this.say((e as Error).message, true); }
    }

    close(): void {
        this.el.hidden = true;
        this.source = undefined;
    }

    private columns(of: HTMLElement): number { return Math.max(100, of.clientWidth || 1000); }

    /** The whole recording: what it holds, and the volts its inputs span. */
    private hold(whole: View): void {
        this.whole = whole;
        let lo = Infinity, hi = -Infinity;
        for (let e = 0, n = bitsOf(whole.inputs).length; e < n; e++) {
            if (whole.min[e] < lo) lo = whole.min[e];
            if (whole.max[e] > hi) hi = whole.max[e];
        }
        const margin = (hi - lo) * 0.08 || 0.5;
        this.y = lo <= hi ? [lo - margin, hi + margin] : [-1, 1];
        this.shape(seriesOf(whole.inputs, whole.lines));
    }

    /** The plot of these series: made anew when they are others than before. */
    private shape(series: number[]): void {
        if (this.plot && series.length === this.series.length && series.every((s, i) => s === this.series[i])) return;
        this.plot?.destroy();
        this.series = series;
        const lines = series.filter(s => s >= LINE0), analog = series.length - lines.length;
        // the lanes of the lines, from the top: under the inputs they take the lower half
        const lanes = lines.length * (analog && lines.length ? 2 : 1) || 1;
        const volts = (): [number, number] => lines.length ? [this.y[0] - (this.y[1] - this.y[0]), this.y[1]] : this.y;
        const [across, up] = axes(v => clock(v, this.to - this.from), v => analog
            ? v < this.y[0] ? "" : si(v, "V", digits(this.y[0], this.y[1], 3))
            : lines[lines.length - 1 - Math.floor(v)] === undefined ? "" : seriesName(lines[lines.length - 1 - Math.floor(v)]));
        this.plot = new uPlot({
            width: 600, height: 300, legend: { show: false }, padding: [12, 14, 0, 0],
            scales: { x: { time: false }, y: { range: volts }, l: { range: () => [0, lanes] } },
            axes: [across, analog ? up : { ...up, scale: "l", splits: () => lines.map((_, k) => k + 0.5) }],
            series: [{}, ...series.map(s => ({ stroke: () => lineColor(s), scale: s < LINE0 ? "y" : "l", width: 1, points: { show: false }, auto: false }))],
            hooks: {
                setScale: [(u: uPlot, scale: string) => {
                    const { min, max } = u.scales.x;
                    if (scale !== "x" || this.setting || min === undefined || max === undefined || min === null || max === null) return;
                    if (Math.abs(min - this.from) > 1e-9 || Math.abs(max - this.to) > 1e-9) this.ask(min, max); // panned or zoomed by hand
                }],
            },
        }, [[], ...series.map(() => [])], this.host);
        fit(this.plot, this.host);
    }

    /** Wishes a window; while one is made the latest wish waits. */
    private ask(from: number, to: number): void {
        const seconds = this.whole?.seconds ?? 0;
        if (to > from && seconds) { // inside the recording, keeping its length
            const span = Math.min(to - from, seconds);
            from = Math.min(Math.max(from, 0), seconds - span);
            to = from + span;
        }
        this.from = from;
        this.to = to;
        if (this.busy) { this.stale = true; return; }
        const source = this.source;
        if (!source) return;
        this.busy = true;
        void source.view(from, to, this.columns(this.host)).then(view => {
            if (this.source === source) this.draw(view);
        }, e => this.say((e as Error).message, true)).finally(() => {
            this.busy = false;
            if (this.stale) { this.stale = false; this.ask(this.from, this.to); }
        });
    }

    private draw(view: View): void {
        const series = seriesOf(view.inputs, view.lines), n = view.time.length;
        this.shown = view;
        if (!this.stale) { this.from = view.from; this.to = view.to; }
        const plot = this.plot!;
        // a window may hold less than the whole: the series it has none of stay empty
        const data = this.series.map(s => {
            const at = series.indexOf(s);
            if (at < 0) return new Float32Array(n).fill(NaN);
            const values = view.value.subarray(at * n, (at + 1) * n);
            if (s < LINE0) return values;
            const lines = this.series.filter(x => x >= LINE0), lane = lines.length - 1 - lines.indexOf(s);
            return values.map(v => lane + 0.15 + 0.7 * v);
        });
        this.setting = true;
        plot.batch(() => {
            plot.setData([view.time, ...data], { fit: false });
            plot.setScale("x", { min: this.from, max: Math.max(this.to, this.from + 1e-6) });
        });
        this.setting = false;
        const span = view.to - view.from;
        const wall = view.startMs ? [" · ", moment(view.startMs + view.from * 1000, true)] : [];
        this.when.replaceChildren(`${clock(view.from, span)} – ${clock(view.to, span)} ${t("of")} ${clock(view.seconds, span)} ( ${si(span, "s", 3)} )`, ...wall, ` · ` +
            `${si(view.samples, "S")}${view.rate ? ` · ${si(view.rate, "S/s", 3)}` : ""}${view.lost ? ` · ${t("lost")} ${si(view.lost, "S")}` : ""}`);
        this.stats.replaceChildren(...series.map((s, e) => {
            const name = h("b", { textContent: seriesName(s) });
            name.style.color = `var(${seriesPen(s)})`;
            const fine = digits(view.min[e]!, view.max[e]!, 4), v = (value: number) => si(value, "V", fine);
            const text = !(view.min[e] <= view.max[e]) ? " —" : s >= LINE0 ? ` ${t("Average")} ${Math.round(view.mean[e] * 100)} %` :
                ` ${t("Min")} ${v(view.min[e]!)} · ${t("Max")} ${v(view.max[e]!)} · ${t("Peak to peak")} ${si(view.max[e] - view.min[e], "V")} · ` +
                `${t("Average")} ${v(view.mean[e]!)} · ${t("RMS")} ${v(view.rms[e]!)}`;
            return h("span", {}, name, text);
        }));
        this.paintStrip();
    }

    private paintStrip(): void {
        const whole = this.whole, canvas = this.strip, ratio = devicePixelRatio;
        const width = canvas.clientWidth, height = canvas.clientHeight;
        if (!whole || !width) return;
        canvas.width = width * ratio;
        canvas.height = height * ratio;
        const g = canvas.getContext("2d")!;
        g.scale(ratio, ratio);
        const x = (s: number) => s / whole.seconds * width, n = whole.time.length;
        const series = seriesOf(whole.inputs, whole.lines), lines = series.filter(s => s >= LINE0).length;
        const part = !lines ? 0 : series.length === lines ? height : height / 2; // of the lanes of the lines
        g.lineWidth = 1;
        series.forEach((s, e) => {
            const k = e - (series.length - lines);
            const y = (v: number) => s < LINE0 ? (height - part) * (1 - (v - this.y[0]) / (this.y[1] - this.y[0]))
                : height - part + (k + 0.85 - 0.7 * v) * part / lines;
            g.strokeStyle = lineColor(s);
            g.beginPath();
            let pen = false;
            for (let i = 0; i < n; i++) {
                const v = whole.value[e * n + i];
                if (!Number.isFinite(v)) { pen = false; continue; }
                if (pen) g.lineTo(x(whole.time[i]), y(v));
                else g.moveTo(x(whole.time[i]), y(v));
                pen = true;
            }
            g.stroke();
        });
        const view = this.shown;
        if (!view) return;
        g.fillStyle = css("--window");
        g.fillRect(x(view.from), 0, Math.max(x(view.to - view.from), 2), height);
        g.strokeStyle = css("--accent");
        g.strokeRect(x(view.from), 0.5, Math.max(x(view.to - view.from), 2), height - 1);
    }

    private async open(): Promise<void> {
        if (!this.source) return;
        try {
            const bytes = await this.source.part(this.from, this.to);
            if (!bytes.length) return this.say(t("Nothing was recorded here"), true);
            this.close();
            this.opened(bytes);
        } catch (e) { this.say((e as Error).message, true); }
    }
}
