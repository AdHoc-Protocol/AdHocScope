// Comparing with a reference: the same point of a board that works and of one that does not, each taken from the first
// change on the probe. The records of the working one are a library to pick from; what differs is lit in both traces.

import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { readFile, writeStream, type About } from "../core/files.ts";
import { slot } from "../core/capture.ts";
import { profile } from "../core/panel.ts";
import { Bench, Line, clipped } from "./bench";
import { Recorder, Shape, Volts, compare, shape } from "./compare.ts";
import * as library from "./library";
import { change, load } from "../core/kept.ts";
import { CompareView } from "./versus";
import { download, field, h, holdButton, key, named, si, split, t } from "./ui";

const SECONDS = [1, 5, 20];
const TOLERANCES = [0.05, 0.1, 0.25];
const RATES = [400000, 100000, 20000];       // the fastest times an edge to 2.5 µs

/** A record as it is compared: volts at the probe tip, and the window of the input they were taken in. */
interface Taken { volts: Float32Array; rate: number; low: number; high: number; step: number }

const PLAIN: Volts = { zero: 0, step: 1 }; // the samples are volts already

/* A record is a data file: the samples of the stream as codes whose scale spans the window of the record. */
function written(taken: Taken, about: About): Uint8Array<ArrayBuffer> {
    const step = (taken.high - taken.low) / 4095 || 1e-3, zero = Math.min(4095, Math.max(0, Math.round(-taken.low / step)));
    const codes = new Uint8Array(2 * taken.volts.length);
    for (let i = 0; i < taken.volts.length; i++) {
        const v = Math.min(65535, Math.max(0, Math.round((taken.volts[i] / step + zero) * 16)));
        codes[2 * i] = v;
        codes[2 * i + 1] = v >> 8;
    }
    const start = new Viewer.StreamStart();
    start.tick_hz = Math.round(taken.rate * 1000);
    start.period = 1000;
    start.format = Viewer.SampleFormat.U16;
    start.divisor = 16;
    start.slots_new(1)[0] = slot(0, Viewer.SlotKind.Value, step * 1e9, zero * 256, 10); // volts at the tip: a probe of 1
    return writeStream([{ start }, { first: 0, codes }], about);
}

/** The record a data file holds; throws when it holds none. */
function opened(bytes: Uint8Array): Taken {
    const file = readFile(bytes, profile);
    let rate = 0, step = 0, low = 0, high = 0, length = 0;
    const chunks: Float32Array[] = [];
    for (const part of file.stream)
        if ("stream" in part) { rate ||= part.stream.rate_hz; step = part.stream.step[0] ?? 0; low = part.stream.low[0] ?? 0; high = part.stream.high[0] ?? 0; }
        else if ("piece" in part && part.piece.volts[0]) { const v = part.piece.volts[0].slice(); chunks.push(v); length += v.length; }
    if (!rate || !step || !length) throw new Error("A recording of the sample stream is needed");
    const volts = new Float32Array(length);
    let at = 0;
    for (const c of chunks) { volts.set(c, at); at += c.length; }
    return { volts, rate, low, high, step };
}

export class Reference {
    private entries: library.Entry[] = [];
    private chosen: { id: number; shape: Shape } | undefined;
    private readonly select = named(h("select", { class: "long", onchange: () => void this.choose(+this.select.value) }), t("Known good"));
    private readonly name = named(h("input", { type: "text", class: "wanted", onchange: () => void this.renamed() }), t("Name"));
    private readonly duration = named(h("select", {}, ...SECONDS.map(s => h("option", { value: String(s), textContent: si(s, "s") }))), t("Duration"));
    private readonly speed = named(h("select", {}, ...RATES.map(r => h("option", { value: String(r), textContent: si(r, "S/s") }))), t("Sample rate"));
    private readonly tolerance = named(h("select", {}, ...TOLERANCES.map(x => h("option", { value: String(x), textContent: `${x * 100} %` }))), t("Tolerance"));
    readonly recordKey = key("record", t("Record reference"), () => this.press("record"), t("Record reference"), "record");
    readonly compareKey = key("reference", t("Compare"), () => this.press("compare"), t("Compare"));
    private readonly status = h("p", { class: "note" });
    private readonly picker = h("input", { type: "file", accept: ".adh,.ADH", hidden: true });
    private readonly view = new CompareView();
    /** What the stream is being taken for. */
    private job: { kind: "record" | "compare"; rate: number; recorder?: Recorder; line?: Line; told: number } | undefined;
    readonly content: Node[];
    private readonly bench: Bench;

    constructor(bench: Bench) {
        this.bench = bench;
        this.duration.value = "5";
        this.tolerance.value = "0.1";
        const kept = load("Recorders");
        if (kept) {
            if (SECONDS.includes(kept.reference_s)) this.duration.value = String(kept.reference_s);
            if (RATES.includes(kept.reference_hz)) this.speed.value = String(kept.reference_hz);
            const share = TOLERANCES.find(x => Math.fround(x) === kept.tolerance);
            if (share !== undefined) this.tolerance.value = String(share);
        }
        this.duration.onchange = () => change("Recorders", "", p => { p.reference_s = +this.duration.value; });
        this.speed.onchange = () => change("Recorders", "", p => { p.reference_hz = +this.speed.value; });
        this.tolerance.onchange = () => change("Recorders", "", p => { p.tolerance = +this.tolerance.value; });
        this.picker.onchange = () => void this.import();
        this.content = [
            split([field(t("Known good"), this.select), field(t("Name"), this.name)],
                [key("open", t("Open file"), () => this.picker.click(), t("Open")), key("save", t("Save data"), () => void this.export(), ".adh"),
                    holdButton("trash", t("Delete"), () => void this.remove(), t("Delete"))]),
            split([field(t("Duration"), this.duration), field(t("Sample rate"), this.speed)], [this.recordKey]),
            split([field(t("Tolerance"), this.tolerance)], [this.compareKey]),
            this.status, this.picker,
            h("p", { class: "note", textContent: t("Put the probe on a point of the working board, press Record reference and switch the board on. Then the same point of the other board: Compare, and switch it on.") }),
        ];
        void this.fill();
    }

    // -------------------------------------------------------------------------------------------- the library

    private async fill(select?: number): Promise<void> {
        try { this.entries = await library.list(); }
        catch { this.status.textContent = t("This browser keeps no references: storage is closed"); return; }
        this.entries.sort((a, b) => a.made - b.made);
        this.select.replaceChildren(...(this.entries.length
            ? this.entries.map(e => h("option", { value: String(e.id), textContent: `${e.name} · ${si(e.seconds, "s", 2)}` }))
            : [h("option", { value: "", textContent: t("no references yet") })]));
        const kept = load("Recorders")?.reference_made;
        const id = select ?? this.chosen?.id ?? this.entries.find(e => e.made === kept)?.id;
        const entry = this.entries.find(e => e.id === id) ?? this.entries[this.entries.length - 1];
        if (entry) this.select.value = String(entry.id);
        this.name.value = entry?.name ?? "";
        if (entry?.id !== this.chosen?.id) this.chosen = undefined;
        this.remember(entry);
    }

    private remember(entry: library.Entry | undefined): void {
        if (entry) change("Recorders", "", p => { p.reference_made = entry.made; });
    }

    private async choose(id: number): Promise<Shape | undefined> {
        const entry = this.entries.find(e => e.id === id);
        this.name.value = entry?.name ?? "";
        this.remember(entry);
        if (this.chosen?.id === id) return this.chosen.shape;
        const bytes = await library.read(id);
        if (!bytes) return undefined;
        const taken = opened(bytes);
        this.chosen = { id, shape: shape(taken.volts, taken.rate, PLAIN) };
        return this.chosen.shape;
    }

    private async keep(taken: Taken, name: string): Promise<number> {
        const made = shape(taken.volts, taken.rate, PLAIN);
        const bytes = written(taken, { profile, serial: this.bench.device().serial, firmware: this.bench.device().firmware });
        const id = await library.add({ name, made: Date.now(), seconds: made.seconds, edges: made.times.length }, bytes);
        this.chosen = { id, shape: made };
        await this.fill(id);
        return id;
    }

    private async renamed(): Promise<void> {
        const entry = this.entries.find(e => e.id === +this.select.value), name = this.name.value.trim();
        if (!entry || !name) return;
        await library.rename({ ...entry, name });
        await this.fill(entry.id);
    }

    private async remove(): Promise<void> {
        if (!this.select.value) return;
        await library.remove(+this.select.value);
        this.chosen = undefined;
        await this.fill();
    }

    private async export(): Promise<void> {
        const entry = this.entries.find(e => e.id === +this.select.value);
        const bytes = entry && await library.read(entry.id);
        if (bytes) download(`${entry!.name.replace(/[\\/:*?"<>|]/g, "_")}.adh`, bytes as BlobPart);
    }

    private async import(): Promise<void> {
        const file = this.picker.files?.[0];
        this.picker.value = ""; // the same file opens again
        if (!file) return;
        try { await this.keep(opened(new Uint8Array(await file.arrayBuffer())), file.name.replace(/\.adh$/i, "")); }
        catch (e) { this.bench.toast(t((e as Error).message), true); }
    }

    // -------------------------------------------------------------------------------------------- taking a record

    /** A key of a job starts it, and pressed again ends it with what has come. */
    press(kind: "record" | "compare"): void {
        if (this.job) { const same = this.job.kind === kind; if (same) { void this.finish(); return; } this.stop(); }
        if (!this.bench.device().connected) return;
        if (kind === "compare" && !this.select.value) { this.bench.toast(t("Record a reference first"), true); return; }
        void this.start(kind).catch(e => this.bench.toast(t((e as Error).message), true));
    }

    private async start(kind: "record" | "compare"): Promise<void> {
        const reference = kind === "compare" ? await this.choose(+this.select.value) : undefined;
        // the other record is taken as fast as the reference was
        const rate: number = reference ? Math.round(1 / reference.sample) : +this.speed.value;
        const job: NonNullable<Reference["job"]> = this.job = { kind, rate, told: 0 };
        (kind === "record" ? this.recordKey : this.compareKey).classList.add("on");
        this.status.textContent = t("Listening to the line");
        const seconds = reference ? reference.seconds : +this.duration.value;
        // a change that starts a record: of the reference a share of its swing, else 0.3 V
        const least = reference ? Math.max(0.3, 0.2 * (reference.high - reference.low)) : 0.3;
        this.bench.stream(rate, {
            samples: (volts, line) => {
                if (this.job !== job) return;
                if (!job.recorder) {
                    job.line = line;
                    job.rate = line.rate; // the instrument makes the nearest it can
                    job.recorder = new Recorder(line.rate, seconds, Math.max(6 / 256 * (line.high - line.low), least));
                } else if (line.rate !== job.line!.rate || line.step !== job.line!.step || line.low !== job.line!.low || line.ac !== job.line!.ac) {
                    this.bench.toast(t("The settings of the input changed: start again"), true);
                    this.stop();
                    return;
                }
                job.recorder.feed(volts);
                if (job.recorder.state === "done") void this.finish();
                else this.progress(job, seconds);
            },
            lost: count => job.recorder?.hole(count),
            ended: () => { if (this.job === job) this.drop(); },
        });
    }

    private progress(job: NonNullable<Reference["job"]>, seconds: number): void {
        const now = performance.now(), r = job.recorder!;
        if (now - job.told < 200) return;
        job.told = now;
        this.status.textContent = r.state === "settling" ? t("Listening to the line")
            : r.state === "armed" ? t("Waiting for a signal: switch the board on")
                : `${t("Recording")} · ${(r.part * seconds).toFixed(1)} / ${si(seconds, "s", 2)}`;
    }

    /** Forgets the job; the stream is not its any more. */
    private drop(): void {
        this.job = undefined;
        this.recordKey.classList.remove("on");
        this.compareKey.classList.remove("on");
        this.status.textContent = "";
    }

    private stop(): void {
        if (!this.job) return;
        this.drop();
        this.bench.unstream();
    }

    private async finish(): Promise<void> {
        const job = this.job;
        if (!job) return;
        this.stop();
        const r = job.recorder;
        if (!r || r.state === "settling") return; // nothing was taken yet
        const line = job.line!, taken: Taken = { volts: r.taken().slice(), rate: job.rate, low: line.low, high: line.high, step: line.step };
        const notes: string[] = [];
        if (r.lost) notes.push(t("Samples were lost: repeat, or take a lower sample rate"));
        if (clipped(taken.volts, taken.low, taken.high, taken.step)) notes.push(t("The signal leaves the window of the input: change V/div and record again"));
        if (job.kind === "record") {
            await this.keep(taken, `${t("Known good")} ${this.entries.length + 1}`);
            this.present(this.chosen!.shape);
        } else {
            const reference = await this.choose(+this.select.value);
            if (!reference) return;
            const here = shape(taken.volts, taken.rate, PLAIN, reference);
            const diff = compare(reference, here, +this.tolerance.value);
            this.present(reference, here, diff);
        }
        this.status.textContent = [this.view.summary, ...notes].join(". ");
    }

    private present(reference: Shape, here?: Shape, diff?: ReturnType<typeof compare>): void {
        this.bench.uncover();
        this.bench.lab.show("compare", t("Comparison"), host => host.append(this.view.el));
        this.view.show(this.name.value, reference, here, diff);
    }
}
