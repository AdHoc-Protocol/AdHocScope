// The frequency response of a circuit: the generator drives it with a square wave of one frequency after another, the
// chosen input looks at its output, and the amplitude of the driving frequency itself - the first harmonic - is taken from
// each capture. With a reference - the same sweep with the probe on the generator itself - what the generator, the cable
// and the input do is taken out.

import uPlot from "../vendor/uplot/adhoc-uplot.es.js";
import { profile, nearest, dcCoupling, autoMode, COLUMNS, type Settings } from "../core/panel.ts";
import type { Capture } from "../core/dsp.ts";
import type { GeneratorProfile } from "../core/device.ts";
import { Bench, clipped } from "./bench";
import { css } from "./screen";
import { axes, fit } from "./views";
import { download, field, h, key, named, si, split, t } from "./ui";
import { fresh, load, save } from "../core/kept.ts";
import Float32List from "../../common/typescript/protocol/Viewer/lib/collections/Float32List";

/** The generator that drives the circuit: the first that makes a square wave. */
const output = (generators: readonly GeneratorProfile[]) => generators.findIndex(g => g.waveforms.includes("Square"));
/** At least ten samples a period at the highest rate, and no more than the generator makes. */
const maxHz = (spec?: GeneratorProfile) => Math.min(profile.instrument.MAX_RATE_HZ / 10, spec?.max_hz ?? 500_000);
/** The square wave it is set to, volts from its lowest to its highest: 0 … 3.3 V where it can be chosen. */
const swing = (spec?: GeneratorProfile) => Math.min(3.3, spec?.max_vpp || 3.3, spec?.level_limit_v ?? Infinity);
/** The first harmonic of that wave: the drive when there is no reference. */
const drive = (spec?: GeneratorProfile) => 4 / Math.PI * swing(spec) / 2;

interface Sweep { hz: number[]; volts: number[] } // the amplitude ( half of peak to peak ) of the driving frequency

/** Amplitude of the frequency `hz` in a capture: one bin of a Fourier transform under a Hann window. */
export function amplitudeAt(values: ArrayLike<number>, rate: number, hz: number): number {
    const n = values.length, w = 2 * Math.PI * hz / rate;
    let mean = 0;
    for (let i = 0; i < n; i++) mean += values[i];
    mean /= n;
    let re = 0, im = 0, weight = 0;
    for (let i = 0; i < n; i++) {
        const k = 0.5 - 0.5 * Math.cos(2 * Math.PI * i / (n - 1)), v = (values[i] - mean) * k;
        re += v * Math.cos(w * i);
        im -= v * Math.sin(w * i);
        weight += k;
    }
    return 2 * Math.hypot(re, im) / weight;
}

const sleep = (ms: number) => new Promise<void>(r => setTimeout(r, ms));

export class Bode {
    private busy = false;
    private stopped = false;
    private readonly number = (value: string, title: string) => named(h("input", { type: "number", value, class: "volts hz" }), title);
    private readonly from = this.number("20", t("From, Hz"));
    private readonly to = this.number("100000", t("To, Hz"));
    private readonly perDecade = named(h("select", {}, ...[5, 10, 20, 40].map(n => h("option", { value: String(n), textContent: `${n}` }))), t("Points per decade"));
    private readonly info = h("p", { class: "note" });
    private readonly measure = key("run", t("Measure"), () => void this.sweep(false), t("Measure"));
    private readonly calibrate = key("reference", t("Reference"), () => void this.sweep(true), t("Reference"));
    private readonly halt = key("stop", t("Stop"), () => { this.stopped = true; }, t("Stop"));
    private reference: Sweep | undefined;
    private plot: uPlot | undefined;
    private hz: number[] = [];
    private db: (number | null)[] = [];
    readonly content: Node[];
    private readonly bench: Bench;

    constructor(bench: Bench) {
        this.bench = bench;
        this.perDecade.value = "10";
        this.halt.disabled = true;
        const was = load("Bode"), reference = load("BodeReference");
        if (was) {
            if (was.from_hz !== undefined) this.from.value = String(was.from_hz);
            if (was.to_hz !== undefined) this.to.value = String(was.to_hz);
            this.perDecade.value = String(was.per_decade);
        }
        const values = (list: Float32List.RW | undefined) => list ? Array.from(list.array().subarray(0, list.size)) : [];
        const kept: Sweep = { hz: values(reference?.raw_hz), volts: values(reference?.raw_volts) };
        if (kept.hz.length > 1 && kept.volts.length === kept.hz.length) this.reference = kept;
        this.from.onchange = this.to.onchange = this.perDecade.onchange = () => {
            const pack = fresh("Bode"), hz = (input: HTMLInputElement) => input.value.trim() ? +input.value : undefined;
            pack.from_hz = hz(this.from);
            pack.to_hz = hz(this.to);
            pack.per_decade = +this.perDecade.value;
            save("Bode", pack);
        };
        this.content = [
            h("p", { class: "note", textContent: t("Generator to the input of the circuit, probe on its output. First take a reference with the probe on the generator itself.") }),
            split([field(t("From"), this.from, "Hz"), field(t("To"), this.to, "Hz"), field(t("Points"), this.perDecade, t("per decade"))],
                [this.calibrate, this.measure, this.halt, key("camera", t("Save PNG"), () => this.png(), "PNG")]),   // in the order of use
            this.info,
        ];
        this.describe();
    }

    private describe(): void {
        const r = this.reference;
        this.info.textContent = r ? `${t("Reference")}: ${si(r.hz[0], "Hz", 3)} … ${si(r.hz[r.hz.length - 1], "Hz", 3)}` : t("No reference: gain is counted from the square wave of the generator");
    }

    private points(): number[] {
        const generators = this.bench.device().profile.generators, most = maxHz(generators[output(generators)]);
        const from = Math.min(most, Math.max(10, Math.round(+this.from.value || 20)));
        const to = Math.min(most, Math.max(from, Math.round(+this.to.value || most)));
        const per = +this.perDecade.value, out: number[] = [];
        for (let i = 0; ; i++) {
            const f = Math.round(from * 10 ** (i / per));
            if (f >= to) break;
            if (f !== out[out.length - 1]) out.push(f);
        }
        out.push(to);
        return out;
    }

    private async sweep(asReference: boolean): Promise<void> {
        const device = this.bench.device(), panel = this.bench.panel();
        const n = output(device.profile.generators), spec = device.profile.generators[n], told = device.generator(n);
        if (this.busy || !device.connected || !told) return;
        // a copy: a driver may keep one object and write into it what the instrument says during the sweep
        const generator = { ...told };
        this.busy = true;
        this.stopped = false;
        this.measure.disabled = this.calibrate.disabled = true;
        this.halt.disabled = false;
        const before: Settings = structuredClone(panel.settings);
        const points = this.points(), got: Sweep = { hz: [], volts: [] };
        const chosen = this.bench.input(), set = panel.settings, input = set.channel[chosen];
        this.hz = [];
        this.db = [];
        this.show();
        const range = nearest(profile.vdiv_mv, 500), shape = spec!.waveforms.indexOf("Square");
        try {
            this.bench.unstream();
            set.inputs = 1 << chosen;
            set.lines = 0;
            set.digital = set.digitalFocus = false;
            set.acquire = 0;
            set.position = COLUMNS / 2;
            set.triggerMode = autoMode();
            set.source = chosen;
            set.level = swing(spec) / 2;
            Object.assign(input, { voltsDiv: range, offset: -75, coupling: dcCoupling(), smoothing: 0 });
            for (const [i, f] of points.entries()) {
                if (this.stopped || !device.connected) break;
                let timeDiv = 0; // the screen holds three periods at least, the record four times that
                while (timeDiv < profile.tdiv_ns.length - 1 && profile.tdiv_ns[timeDiv] * profile.divisions_x * 1e-9 < 3 / f) timeDiv++;
                set.timeDiv = timeDiv;
                device.setGenerator(n, { on: true, waveform: shape, frequency_hz: f, duty: 0.5, amplitude_v: swing(spec), offset_v: swing(spec) / 2 });
                this.bench.apply();
                await sleep(Math.max(i ? Math.max(50, 3000 / f) : 500, profile.tdiv_ns[timeDiv] * profile.divisions_x * 4e-6)); // and the record holds nothing from before
                let amplitude: number | undefined, hz = f;
                for (let attempt = 0; attempt < 6 && !this.stopped; attempt++) {
                    const wait = 1500 + profile.tdiv_ns[timeDiv] * profile.divisions_x * 8e-6;
                    await this.bench.nextCapture(wait); // the one that may have been taken before the change
                    const frame: Capture | undefined = await this.bench.nextCapture(wait);
                    const asked = device.record?.rate_hz;
                    if (!frame || asked && Math.abs(frame.sampleRateHz / asked - 1) > 0.15) continue;
                    let lo = Infinity, hi = -Infinity;
                    for (const v of frame.samples) { if (v < lo) lo = v; if (v > hi) hi = v; }
                    const actual = device.generator(n)?.actual_hz ?? f;
                    hz = Math.abs(actual - f) < f * 0.05 ? actual : f;
                    amplitude = amplitudeAt(frame.samples, frame.sampleRateHz, hz);
                    break;
                }
                if (amplitude === undefined) continue;
                got.hz.push(hz);
                got.volts.push(amplitude);
                const base = !asReference && this.reference ? at(this.reference, hz) : drive(spec);
                this.hz.push(hz);
                this.db.push(20 * Math.log10(Math.max(1e-5, amplitude / base)));
                this.draw();
                this.info.textContent = `${i + 1} / ${points.length} · ${si(hz, "Hz", 3)} · ${si(amplitude * 2, "V", 3)} Vpp`;
            }
            if (asReference && got.hz.length > 1 && !this.stopped) {
                this.reference = got;
                const pack = fresh("BodeReference");
                pack.raw_hz = Float32List.RW.from(got.hz);
                pack.raw_volts = Float32List.RW.from(got.volts);
                save("BodeReference", pack);
                this.describe();
            } else if (!asReference) this.summary();
        } finally {
            Object.assign(panel.settings, before);
            if (device.connected) {
                device.setGenerator(n, generator);
                this.bench.apply();
            }
            this.busy = false;
            this.measure.disabled = this.calibrate.disabled = false;
            this.halt.disabled = true;
        }
    }

    /** Where the gain has fallen by 3 dB from its greatest. */
    private summary(): void {
        const db = this.db as number[];
        if (db.length < 2) return;
        const top = Math.max(...db), cut = top - 3, edges: string[] = [];
        for (let i = 1; i < db.length; i++)
            if ((db[i - 1] - cut) * (db[i] - cut) < 0) {
                const share = (cut - db[i - 1]) / (db[i] - db[i - 1]);
                edges.push(si(this.hz[i - 1] * (this.hz[i] / this.hz[i - 1]) ** share, "Hz", 3));
            }
        this.info.textContent = `${t("Greatest gain")}: ${top.toFixed(1)} dB · −3 dB: ${edges.join(", ") || "—"}`;
    }

    private show(): void {
        this.bench.lab.show("bode", t("Frequency response"), host => {
            this.plot = new uPlot({
                width: 600, height: 200, legend: { show: false }, padding: [12, 14, 0, 0], gpu: false, // saved as a picture
                scales: {
                    x: { time: false, distr: "log" },
                    // never closer than 6 dB, or the noise of a flat response looks like its shape
                    y: { range: (_u: uPlot, [lo, hi]: [number, number]): [number, number] => // NaN: no data
                        Number.isNaN(lo) || Number.isNaN(hi) ? [-40, 3] : [Math.floor(Math.min(lo, hi - 5)), Math.ceil(hi + 1)] },
                },
                axes: axes(v => v ? si(v, "Hz", 3) : "", v => `${v} dB`),
                series: [{}, { stroke: () => css("--trace"), width: 1.5, points: { show: true, size: 5 } }],
            }, [[10, 100], [null, null]], host);
            const plot = this.plot;
            new ResizeObserver(() => fit(plot, host)).observe(host);
            fit(plot, host);
            this.draw();
        }, () => { this.plot?.destroy(); this.plot = undefined; });
    }

    private draw(): void {
        if (this.hz.length) this.plot?.setData([this.hz, this.db]);
    }

    private png(): void {
        const source = this.plot?.root.querySelector("canvas");
        if (!source) return;
        const out = h("canvas", { width: source.width, height: source.height }), g = out.getContext("2d")!;
        g.fillStyle = css("--screen");
        g.fillRect(0, 0, out.width, out.height);
        g.drawImage(source, 0, 0);
        out.toBlob(b => download(`${profile.instrument.INSTRUMENT.toLowerCase()}-response-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, "-")}.png`, b!, "image/png"));
    }
}

/** The reference at `hz`, between its two points that are nearest on a logarithmic scale. */
function at(r: Sweep, hz: number): number {
    let i = r.hz.findIndex(f => f >= hz);
    if (i === 0) return r.volts[0];
    if (i < 0) return r.volts[r.volts.length - 1];
    const share = Math.log(hz / r.hz[i - 1]) / Math.log(r.hz[i] / r.hz[i - 1]);
    return r.volts[i - 1] + (r.volts[i] - r.volts[i - 1]) * share;
}
