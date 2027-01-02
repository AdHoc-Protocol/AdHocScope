// The functions of the program behind the gateway, in the page: any command of its catalog, run on the capture of the
// screen, on the instrument, on a recording or on the file that is open, and what it answers - its text, its places
// over the trace, its pictures and files. The page counts nothing here ( core/compute.ts, common/tool/Do.cs ): a command
// the program gets is here with no word of code but its translation.

import type { Frame } from "../core/dsp.ts";
import { bytesOf, catalog, fileUrl, helpOf, run, upload, type Answer, type Argument, type Command } from "../core/compute.ts";
import { gatewayAddress, ownGateway } from "../core/gateway.ts";
import { profile } from "../core/panel.ts";
import { change, fresh, load, save } from "../core/kept.ts";
import { listed } from "./gateways.ts";
import type { ScreenNote } from "./screen";
import { EXPRESSION_HELP } from "../core/analysis/source.ts";
import { field, h, key, named, t } from "./ui";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";

/** What the panel needs of the page. */
export interface ProgramHost {
    /** The capture on the screen, and the same as a data file. */
    frame(): Frame | undefined;
    capture(): Uint8Array<ArrayBuffer> | undefined;
    /** The gateway this page is connected through, if it is. */
    at(): string | undefined;
    /** The recordings of the recorder, and the data file being looked through, by its name at the gateway. */
    recordings(): readonly string[];
    opened(): string | undefined;
    /** Puts a data file on the screen. */
    open(bytes: Uint8Array): void;
    running(): boolean;
    /** Stops the acquisition: the capture on the screen stays. */
    stop(): void;
    /** The places over the trace. */
    found(notes: readonly ScreenNote[]): void;
    showAt(from: number, to: number): void;
}

/** The names of the commands in the words of the page; a command the program has got since is named by the program. */
const TITLES: Readonly<Record<string, string>> = {
    m: t("Measurements"), lv: t("Voltage levels"), cu: t("Cursors"), wv: t("Waveform as text"), pc: t("Picture"), xy: t("XY"), f: t("Spectrum"),
    tf: t("Spectrum over time"), id: t("What is on the line"), st: t("Edges and what follows them"), ra: t("Supply rail"),
    ji: t("Periods and jitter"), qa: t("Purity of a sine"), ey: t("Eye of a serial line"), tm: t("Delays between two"),
    ph: t("Phase and gain"), dy: t("Time shift of two signals"), pu: t("Pulse widths"), ck: t("Check the signal"), fd: t("Find events"),
    gl: t("Glitches"), od: t("Unlike cycles"), lk: t("Places alike"), vf: t("Verify by rules"), cm: t("Compare with a reference"),
    mx: t("Math channels and filters"), pf: t("Power"), de: t("Which bus is this"), bi: t("Bits of a line"), cc: t("Which check sum"),
    la: t("Logic lines"), ir: t("Infrared remote"), sv: t("Servo"), pl: t("Parallel bus"), ub: t("USB packets"), vk: t("Crankshaft sensor"),
    vc: t("Camshaft to crankshaft"), vj: t("Injector"), vi: t("Ignition"), vp: t("Actuator"), va: t("Alternator ripple"),
    vb: t("Battery and starter"), vs: t("Sensor"), vo: t("Lambda probe"), hi: t("What a recording holds"), tr: t("Trend over a recording"),
    pa: t("Packets of a recording"),
};
const GROUPS: Readonly<Record<string, string>> = {
    Measure: t("Measure"), Signal: t("Signal"), Search: t("Search"), Math: t("Math"), Buses: t("Buses"), Car: t("Car"), Recordings: t("Recordings"),
};
/** The words of the arguments; one that has no words is shown as it is typed. */
const LABELS: Readonly<Record<string, string>> = {
    source: t("Source"), band: t("Settled within, %"), nominal: t("Nominal voltage, V"), tol: t("Tolerance, %"), thr: t("Threshold"),
    edges: t("Edges of the two"), baud: t("Baud rate"), least: t("Least share of the time, %"), level: t("Threshold"),
    limit: t("How many to list"), from: t("From"), to: t("To"), fmt: t("Format"), bitrate: t("Bit rate"), cond: t("Conditions"),
    expr: t("Expression"), expr2: t("Expression"), file: t("Rules file"), ref: t("Reference"), protocol: t("Protocol"), hex: t("Bytes in hex"),
};
const OWN: Readonly<Record<string, string>> = {
    "ra thr": t("Event beyond the median, V"), "lk min": t("Least likeness"), "sp mode": t("SPI mode"), "ck mode": t("SPI mode"),
};

/** While captures come a command is run no more often than this, and a slow one more seldom. */
const EVERY_MS = 250;
const EXPRESSION = "=";

/** The name of the screen's capture at the gateway: one a page, so that two of them keep out of each other's way. */
const SCREEN = `screen-${Math.random().toString(36).slice(2, 6)}.adh`;

/** The words of a line; "quoted words" are one. */
const words = (line: string): string[] => [...line.matchAll(/(?:"[^"]*"|[^\s"])+/g)].map(m => m[0].replaceAll("\"", ""));

export class Program {
    private commands: Command[] = [];
    /** The gateway the catalog is of. */
    private reached: string | undefined;
    private looking: Promise<string | undefined> | undefined;
    private readonly what = named(h("select", { class: "long", onchange: () => this.choose() }), t("Analysis"));
    private readonly on = h("select", { class: "long", onchange: () => this.show() });
    private readonly args = h("div", { class: "analysis-options" });
    private values: { arg: Argument; value: () => string }[] = [];
    private readonly line = h("input", { type: "text", class: "wanted", spellcheck: false, placeholder: "m ch1/lp:10k", onchange: () => this.keep("", "line", this.line.value) });
    private readonly every = h("input", { type: "checkbox", checked: !!load("Sources", profile.instrument.INSTRUMENT)?.every_capture, onchange: () => this.everyChosen() });
    private readonly everyRow = h("label", { class: "check" }, this.every, h("span", { textContent: t("On every capture") }));
    private readonly without = h("p", { class: "note", hidden: true,
        textContent: t("Decoding and analysis are done by the program behind the gateway: connect through it, or open this page from it") });
    private readonly form: HTMLElement;
    private readonly report = h("pre", { class: "report" });
    private readonly shown = h("div", { class: "program-made" });
    private readonly old = h("p", { class: "note", textContent: t("The report is of an earlier capture"), hidden: true });
    private readonly where = h("output");
    private readonly stepper: HTMLElement;
    private places: Answer["places"] = [];
    private at = -1;
    /** The capture the report is of. */
    private seen: Frame | undefined;
    private answered = false;
    private busy = false;
    private again = false;
    private next = 0;
    /** The names of the inputs the lists of sources are made of. */
    private listed = "";
    private readonly host: ProgramHost;
    readonly content: readonly Node[];

    constructor(host: ProgramHost) {
        this.host = host;
        this.stepper = h("div", { class: "keys stepper", hidden: true },
            key("prev", t("Previous place"), () => void this.step(-1)), key("next", t("Next place"), () => void this.step(1)), this.where,
            key("close", t("Remove the marks"), () => this.forget()));
        this.form = h("div", { hidden: true },
            this.what, field(t("Run on"), named(this.on, t("Run on"))), this.args, named(this.line, t("Command line")),
            h("div", { class: "keys" }, key("search", t("Analyze"), () => void this.run(), t("Analyze")),
                key("info", t("Help"), () => void this.help()), this.everyRow),
            this.stepper, this.old, this.shown, this.report);
        this.content = [this.without, this.form];
        if (ownGateway()) void this.look();
    }

    /** Finds a gateway that answers, and takes its catalog; undefined: there is none. */
    look(): Promise<string | undefined> {
        return this.looking ??= (async () => {
            const tried = [...new Set([this.host.at(), ownGateway(), ...listed(), gatewayAddress()].filter(a => a !== undefined))];
            for (const at of tried)
                try {
                    const commands = await catalog(at);
                    if (at !== this.reached || commands.length !== this.commands.length) { this.commands = commands; this.fill(); }
                    this.reached = at;
                    this.without.hidden = true;
                    this.form.hidden = false;
                    this.show();
                    return at;
                } catch { /* none there, or one of before */ }
            this.reached = undefined;
            this.without.hidden = false;
            this.form.hidden = true;
            return undefined;
        })().finally(() => this.looking = undefined);
    }

    private fill(): void {
        const groups = new Map<string, HTMLOptGroupElement>();
        for (const c of this.commands) {
            let group = groups.get(c.group);
            if (!group) groups.set(c.group, group = h("optgroup", { label: GROUPS[c.group] ?? c.group }));
            group.append(h("option", { value: c.code, textContent: `${TITLES[c.code] ?? c.title} · ${c.code}`, title: c.what }));
        }
        this.what.replaceChildren(...groups.values(), h("option", { value: "", textContent: t("Command line") }));
        const chosen = load("Analysis")?.chosen;
        this.what.value = chosen === "" || this.commands.some(c => c.code === chosen) ? chosen! : "id";
    }

    private get command(): Command | undefined { return this.commands.find(c => c.code === this.what.value); }

    private kept(code: string, name: string): string {
        return load("Analysis")?.options?.find(k => k!.analysis === code && k!.option === name)?.value ?? "";
    }

    private keep(code: string, name: string, value: string): void {
        change("Analysis", "", kept => {
            const option = new Viewer.Viewer_.AnalysisOption();
            option.analysis = code;
            option.option = name;
            option.value = value.slice(0, 200);
            kept.options = [...(kept.options ?? []).filter(k => !(k!.analysis === code && k!.option === name)), option];
        });
    }

    private choose(): void {
        change("Analysis", "", a => a.chosen = this.what.value);
        this.forget();
        this.show();
    }

    private everyChosen(): void {
        const pack = fresh("Sources");
        pack.instrument = profile.instrument.INSTRUMENT;
        pack.every_capture = this.every.checked;
        save("Sources", pack);
        if (this.every.checked) void this.run();
    }

    /** The inputs of the capture on the screen, as the program names them. */
    private inputs(): [string, string][] {
        const f = this.host.frame(), out: [string, string][] = [];
        f?.traces.forEach((trace, i) => {
            const pin = profile.channels[i];
            if (trace) out.push([`ch${i + 1}`, pin && pin.toLowerCase() !== `ch${i + 1}` ? `ch${i + 1} · ${pin}` : `ch${i + 1}`]);
        });
        if (f?.logic) for (let n = 0; n < 16; n++) if (f.lines >>> n & 1) out.push([`d${n}`, `d${n}`]);
        return out;
    }

    /** The controls of the chosen command and of where it runs. */
    private show(): void {
        const opened = this.host.opened(), was = this.on.value;
        this.on.replaceChildren(h("option", { value: "screen", textContent: t("The screen") }),
            h("option", { value: "instrument", textContent: t("The instrument") }),
            ...(opened ? [h("option", { value: "file " + opened, textContent: `${t("Open file")} · ${opened}` })] : []),
            ...this.host.recordings().map(r => h("option", { value: "rec " + r, textContent: `${t("Recording")} · ${r}` })));
        this.on.value = [...this.on.options].some(o => o.value === was) ? was : "screen";
        this.everyRow.hidden = this.on.value !== "screen";
        const command = this.command, inputs = this.inputs();
        this.listed = inputs.map(i => i[0]).join();
        this.line.hidden = !!command;
        if (!command) this.line.value = this.kept("", "line");
        this.values = [];
        let sources = 0;
        this.args.replaceChildren(...(command?.args ?? []).map(arg => {
            const second = arg.kind === "src" && !arg.key && ++sources > 1;
            const label = second ? t("Second source") : OWN[`${command.code} ${arg.name}`] ?? LABELS[arg.name] ?? arg.name;
            const name = second ? "source2" : arg.name, kept = this.kept(command.code, name);
            const changed = (value: string) => { this.keep(command.code, name, value); if (this.answered) void this.run(); };
            if (arg.kind === "choice") {
                const select = h("select", { class: "long", onchange: () => changed(select.value) },
                    h("option", { value: "", textContent: t("Auto") }), ...arg.values.map(v => h("option", { value: v, textContent: v })));
                select.value = arg.values.includes(kept) ? kept : "";
                this.values.push({ arg, value: () => select.value });
                return field(label, named(select, label));
            }
            const typed = h("input", { type: "text", class: "wanted", spellcheck: false, placeholder: arg.initial || t("Auto"), value: kept });
            if (arg.kind === "text") {
                typed.onchange = () => changed(typed.value.trim());
                this.values.push({ arg, value: () => typed.value.trim() });
                return field(label, named(typed, label));
            }
            // a source: an input of the capture, or an expression the program makes of them
            const select = h("select", { class: "long" }, h("option", { value: "", textContent: t("Auto") }),
                ...inputs.map(([value, shown]) => h("option", { value, textContent: shown })),
                h("option", { value: EXPRESSION, textContent: t("Expression") }));
            const custom = kept !== "" && !inputs.some(i => i[0] === kept);
            select.value = custom ? EXPRESSION : kept;
            typed.value = custom ? kept : "";
            typed.placeholder = "ch1-ch2/lp:10k";
            typed.title = EXPRESSION_HELP;
            typed.hidden = !custom;
            select.onchange = () => { typed.hidden = select.value !== EXPRESSION; if (typed.hidden) changed(select.value); };
            typed.onchange = () => changed(typed.value.trim());
            this.values.push({ arg, value: () => select.value === EXPRESSION ? typed.value.trim() : select.value });
            return h("div", {}, field(label, named(select, label)), named(typed, t("Expression")));
        }));
    }

    /** The words of the command as the form has it. */
    private said(): string[] {
        const command = this.command;
        if (!command) return words(this.line.value);
        const byPlace: string[] = [], byKey: string[] = [];
        let gap = 0; // words by their place that were left out before one that is given
        for (const { arg, value } of this.values) {
            const v = value();
            if (arg.key) { if (v) byKey.push(`${arg.key}=${v}`); continue; }
            if (!v) { if (arg.kind === "src") gap++; continue; }
            for (; gap; gap--) byPlace.push(`ch${byPlace.length + 1}`);
            byPlace.push(...(arg.name === "cond" || arg.name.startsWith("expr") ? words(v) : [v]));
        }
        return [command.code, ...byPlace, ...byKey, ...(this.on.value === "instrument" ? ["new=1"] : [])];
    }

    private async run(): Promise<void> {
        if (this.busy) { this.again = true; return; }
        this.busy = true;
        const began = performance.now();
        try {
            const at = await this.look(), said = this.said();
            if (!at || !said.length) return;
            const frame = this.host.frame();
            let on = this.on.value;
            if (on === "screen") {
                const data = this.host.capture();
                if (!data) return this.answer({ code: 1, places: [], files: [], text: t("No capture to analyze") }, at);
                await upload(at, SCREEN, new Blob([data]));
                on = "file " + SCREEN;
            }
            this.seen = frame;
            this.answered = true;
            this.old.hidden = true;
            this.answer(await run(at, on, said), at);
            // the screen has moved on while the program counted: over the new capture the places would lie
            if (on === "file " + SCREEN && !this.every.checked && this.host.running() && this.host.frame() !== frame) {
                this.old.hidden = false;
                this.host.found([]);
            }
        } catch (e) {
            this.answer({ code: 1, places: [], files: [], text: (e as Error).message }, this.reached ?? "");
        } finally {
            this.busy = false;
            this.next = performance.now() + Math.max(EVERY_MS, 3 * (performance.now() - began));
            if (this.again) { this.again = false; void this.run(); }
        }
    }

    private async help(): Promise<void> {
        const at = await this.look(), code = this.said()[0];
        if (!at) return;
        this.forget();
        try { this.write(await helpOf(at, code ?? "fn")); }
        catch (e) { this.write((e as Error).message); }
    }

    /** The report: its lines folded to the width of the panel, a picture of text ( its lines begin with "  |" ) kept
        whole, small; a line of a histogram is not folded either. */
    private write(text: string): void {
        this.report.replaceChildren(...(text ? text.split("\n") : []).map(line => line.startsWith("  next: ") ? this.offered(line.slice("  next: ".length))
            : h("div", { class: line.startsWith("  |") ? "art" : line.includes("###") ? "bar" : "", textContent: line })));
    }

    /** The commands an answer offers ( what id says to run next, its decoder with the parameters found ), each a key:
        a press puts it on the command line and runs it. */
    private offered(commands: string): HTMLElement {
        return h("div", { class: "keys" }, ...commands.split("; ").map(line => h("button", {
            type: "button", class: "key", textContent: line, onclick: () => {
                this.keep("", "line", line);
                this.what.value = "";
                this.choose();
                void this.run();
            },
        })));
    }

    private answer(answer: Answer, at: string): void {
        this.write(answer.text);
        const made = answer.made;
        this.shown.replaceChildren(
            ...(made ? [h("div", { class: "keys" }, key("open", `${t("Open")} · ${made}`, () =>
                void bytesOf(at, made).then(bytes => this.host.open(bytes), e => this.write((e as Error).message)), t("Open")))] : []),
            ...answer.files.map(name => {
                const url = fileUrl(at, name), link = h("a", { href: url, download: name, textContent: name });
                return /\.(png|jpg|bmp)$/i.test(name) ? h("figure", {}, h("img", { src: `${url}?t=${Date.now()}`, alt: name }), link) : h("p", {}, link);
            }));
        // the places lie over the screen only when the command read what is on it
        this.places = this.on.value === "screen" ? [...answer.places].sort((a, b) => a.from - b.from) : [];
        this.at = Math.min(Math.max(this.at, 0), this.places.length - 1);
        this.draw();
    }

    /** Takes the answer and its marks away. */
    private forget(): void {
        this.answered = false;
        this.places = [];
        this.at = -1;
        this.write("");
        this.shown.replaceChildren();
        this.old.hidden = true;
        this.stepper.hidden = true;
        this.host.found([]);
    }

    private draw(): void {
        this.stepper.hidden = !this.places.length;
        this.where.textContent = this.places.length ? `${this.at + 1} / ${this.places.length} · ${this.places[this.at].text}` : "";
        this.host.found(this.places.map((p, i) => ({ from: p.from, to: p.to, bad: p.bad, current: i === this.at, text: i === this.at ? p.text : "" })));
    }

    /** To the place before or after, on a capture that stands. */
    private async step(by: number): Promise<void> {
        if (this.host.running()) this.host.stop();
        // the places are of an earlier capture: the one that stands is asked about
        if (this.seen !== this.host.frame()) await this.run();
        if (!this.places.length) return;
        this.at = (this.at + by + this.places.length) % this.places.length;
        this.draw();
        this.host.showAt(this.places[this.at].from, this.places[this.at].to);
    }

    /** A capture got onto the screen. */
    see(frame: Frame): void {
        if (this.form.hidden || frame === this.seen) return;
        if (this.inputs().map(i => i[0]).join() !== this.listed) this.show();
        if (this.on.value !== "screen") return;
        if (this.every.checked && performance.now() >= this.next) void this.run();
        else if (this.answered && !this.host.running()) void this.run();
        else if (this.answered && !this.every.checked) {
            // the places are of another capture: over this one they would lie
            this.old.hidden = false;
            if (this.places.length) this.host.found([]);
        }
    }

    /** What the lists of where to run are made of has changed. */
    changed(): void { if (!this.form.hidden) this.show(); }
}
