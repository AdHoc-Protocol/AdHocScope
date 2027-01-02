// The long recorder: for every interval the lowest, the mean and the highest voltage seen, for hours. It takes what the
// page receives - captures or the stream - so between two captures nothing is seen. The record is saved as a data file.

import uPlot from "../vendor/uplot/adhoc-uplot.es.js";
import { Bench, Seen } from "./bench";
import { css, lineColor } from "./screen";
import { axes, fit } from "./views";
import { readFile, writeLog, type LogData } from "../core/files.ts";
import { profile } from "../core/panel.ts";
import { download, field, h, key, named, si, split, symbolWord, t } from "./ui";
import { timeText } from "./when";
import { change, load } from "../core/kept.ts";

const SIZE = 1 << 17; // points kept: a day and a half of one-second ones
const INTERVALS = [1, 5, 30, 60, 300];

export class Logger {
    private readonly x = new Float64Array(SIZE);
    private readonly lo = new Float64Array(SIZE);
    private readonly mid = new Float64Array(SIZE);
    private readonly hi = new Float64Array(SIZE);
    private count = 0;
    private startMs = 0;
    private input: number | undefined; // the input the record is of
    private interval = 1;
    private timer: number | undefined;
    private min = Infinity;
    private max = -Infinity;
    private sum = 0;
    private seen = 0;
    private plot: uPlot | undefined;
    private readonly every = named(h("select", {}, ...INTERVALS.map(s => h("option", { value: String(s), textContent: si(s, "s") }))), t("Interval"));
    private readonly run = key("record", t("Record"), () => this.toggle(), t("Record"), "record");
    private readonly info = h("p", { class: "note" });
    private readonly save = key("save", t("Save data"), () => this.keep(), ".adh");
    private readonly picker = h("input", { type: "file", accept: ".adh,.ADH", hidden: true });
    readonly content: Node[];
    private readonly bench: Bench;

    constructor(bench: Bench) {
        this.bench = bench;
        const kept = load("Recorders")?.log_interval_s;
        if (kept && INTERVALS.includes(kept)) this.every.value = String(kept);
        this.every.onchange = () => change("Recorders", "", p => { p.log_interval_s = +this.every.value; });
        this.save.disabled = true;
        this.picker.onchange = async () => {
            const file = this.picker.files?.[0];
            this.picker.value = ""; // the same file opens again
            if (!file) return;
            try {
                const log = readFile(new Uint8Array(await file.arrayBuffer()), profile).log;
                if (!log) throw new Error("This is not a record of the long recorder");
                this.load(log);
            }
            catch (e) { this.bench.toast(t((e as Error).message), true); }
        };
        this.content = [
            split([field(symbolWord("clock", t("Interval")), this.every), this.info],
                [this.run, key("chart", t("Chart"), () => this.show(), t("Chart")), this.save, key("open", t("Open file"), () => this.picker.click(), t("Open"))]),
            this.picker,
        ];
    }

    private toggle(): void {
        if (this.timer !== undefined) {
            clearInterval(this.timer);
            this.timer = undefined;
            this.run.classList.remove("on");
            return;
        }
        this.interval = +this.every.value;
        this.count = 0;
        this.startMs = Date.now();
        this.input = this.bench.input();
        this.reset();
        this.timer = window.setInterval(() => this.tick(), this.interval * 1000);
        this.run.classList.add("on");
        this.info.textContent = t("Recording");
        this.show();
    }

    private reset(): void { this.min = Infinity; this.max = -Infinity; this.sum = 0; this.seen = 0; }

    see(v: Seen): void {
        if (this.timer === undefined) return;
        if (v.min < this.min) this.min = v.min;
        if (v.max > this.max) this.max = v.max;
        this.sum += v.avg;
        this.seen++;
    }

    private tick(): void {
        if (this.count === SIZE) { // the oldest half goes
            const half = SIZE / 2;
            for (const a of [this.x, this.lo, this.mid, this.hi]) a.copyWithin(0, half);
            this.count = half;
            this.startMs = (this.x[0] - this.interval) * 1000;
        }
        const i = this.count++;
        this.x[i] = Date.now() / 1000;
        this.lo[i] = this.seen ? this.min : NaN;
        this.mid[i] = this.seen ? this.sum / this.seen : NaN;
        this.hi[i] = this.seen ? this.max : NaN;
        this.info.textContent = this.seen
            ? `${t("points")}: ${this.count} · ${si(this.mid[i], "V", 3)} ( ${si(this.min, "V", 3)} … ${si(this.max, "V", 3)} )`
            : `${t("points")}: ${this.count} · ${t("no data")}`;
        this.save.disabled = false;
        this.reset();
        this.draw();
    }

    private show(): void {
        this.bench.lab.show("log", t("Long recorder"), host => {
            const line = (stroke: string, width: number) => ({ stroke: () => css(stroke), width, points: { show: false } });
            this.plot = new uPlot({
                width: 600, height: 200, legend: { show: false }, padding: [12, 14, 0, 0],
                scales: { x: { time: false } },
                axes: axes(v => timeText(v * 1000), v => si(v, "V", 3))
                    .map((a, i) => i ? a : { ...a, space: 96 }),   // a time of day is a long label
                series: [{}, line("--reference", 1), // the mean in the colour of the beam of the input that is recorded
                    { ...line("--trace", 1.5), stroke: () => this.input === undefined ? css("--trace") : lineColor(this.input) }, line("--reference", 1)],
            }, [this.x, this.lo, this.mid, this.hi], host);
            const plot = this.plot;
            new ResizeObserver(() => fit(plot, host)).observe(host);
            fit(plot, host);
            this.draw();
        }, () => { this.plot?.destroy(); this.plot = undefined; });
    }

    /** The chart is painted anew: a beam has another colour. */
    recolor(): void { this.plot?.redraw(false); }

    private draw(): void {
        if (this.count > 1) this.plot?.setData([this.x, this.lo, this.mid, this.hi].map(column => column.subarray(0, this.count)), { fit: true });
    }

    private keep(): void {
        const n = this.count;
        const stamp = new Date(this.startMs).toISOString().slice(0, 19).replace(/[:T]/g, "-");
        download(`${profile.instrument.INSTRUMENT.toLowerCase()}-log-${stamp}.adh`, writeLog({ startMs: this.startMs, intervalS: this.interval, min: this.lo.subarray(0, n), avg: this.mid.subarray(0, n), max: this.hi.subarray(0, n), input: this.input },
            { profile, serial: this.bench.device().serial, firmware: this.bench.device().firmware }));
    }

    /** A record read from a file, on the chart. */
    /** The times of the chart are written anew. */
    redraw(): void { this.plot?.redraw(); }

    load(log: LogData): void {
        if (this.timer !== undefined) this.toggle();
        this.count = Math.min(log.avg.length, SIZE);
        this.startMs = log.startMs;
        this.input = log.input;
        this.interval = log.intervalS;
        for (let i = 0; i < this.count; i++) {
            this.x[i] = log.startMs / 1000 + (i + 1) * log.intervalS;
            this.lo[i] = log.min[i]; this.mid[i] = log.avg[i]; this.hi[i] = log.max[i];
        }
        this.info.textContent = `${t("points")}: ${this.count}`;
        this.save.disabled = !this.count;
        this.show();
        this.draw();
    }
}
