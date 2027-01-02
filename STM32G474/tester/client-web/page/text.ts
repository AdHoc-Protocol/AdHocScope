// The keys and numbers of ../core in words: the page in its language, the command line in English. Every key has a
// word by the types: these tables name words of lang/ui/ru.ts, and lang/index.ts wants all of them of every language.
// Pure.

import { Fault, figures, probe, type Cause, type Doing, type Prefix, type Quantity, type Unit } from "../core/format.ts";
import type { Found, Name, Note, Remark, Role, Title, Value } from "../core/semi.ts";
import type { Lang, Word } from "./lang/index.ts";

// ------------------------------------------------------------------------------------------------ the words of the keys

const TITLE: Record<Title, Word> = {
    nothing: "Nothing found", capacitor: "Capacitor", jumper: "Jumper", resistor: "Resistor", inductor: "Inductor",
    potentiometer: "Variable resistor (potentiometer)", resistors: "Three resistances",
    led: "Diode: {}", schottky: "Diode: {}", silicon: "Diode: {}", diode: "Diode {}",
    npn: "{} transistor", pnp: "{} transistor", mosfetN: "MOSFET, {} channel", mosfetP: "MOSFET, {} channel",
    jfetN: "JFET, {} channel", jfetP: "JFET, {} channel", thyristor: "Thyristor", triac: "Triac",
};
/** What stands in the {} of a title: a word, or a sign that is the same everywhere. */
const KIND: Partial<Record<Title, Word>> = { led: "LED", schottky: "Schottky or germanium diode", silicon: "Silicon diode" };
const SIGN: Partial<Record<Title, string>> = { npn: "NPN", pnp: "PNP", mosfetN: "N", mosfetP: "P", jfetN: "N", jfetP: "P" };

const ROLE: Record<Exclude<Role, "+" | "−" | "T1" | "T2">, Word> = {
    lead: "lead", wiper: "wiper", end: "end", anode: "anode", cathode: "cathode", base: "base", collector: "collector",
    emitter: "emitter", gate: "gate", drain: "drain", source: "source", drainSource: "drain/source", sourceDrain: "source/drain",
    control: "control",
};
type Pair = "p12" | "p13" | "p23";
const PAIR: Record<Pair, [number, number]> = { p12: [0, 1], p13: [0, 2], p23: [1, 2] };
const NAME: Record<Exclude<Name, "" | "esr" | Pair>, Word> = {
    capacitance: "Capacitance", leakage: "Leakage resistance", selfDischarge: "Self-discharge", resistance: "Resistance",
    inductance: "Inductance", winding: "Winding resistance", forward: "Forward voltage", reverse: "Reverse current",
    junction: "Junction capacitance", gain: "hFE (gain)", vbe: "Vbe", collectorLeak: "Collector leakage",
    threshold: "Threshold Vgs", thresholdAt: "Threshold Vgs (at 250 µA)", onResistance: "On resistance",
    gateCapacitance: "Gate capacitance", bodyDiode: "Body diode", cutoff: "Cut-off voltage",
    initialCurrent: "Initial drain current", drainCurrent: "Drain current", onVoltage: "On-state voltage",
    controlVoltage: "Control voltage",
};
const REMARK: Record<Remark, Word> = {
    bodyDiodeCE: "There is a body diode collector - emitter.",
    bothWays: "Conducts both ways: two back-to-back diodes or a zener below 3 V.",
    thirdFree: "Measured with the third lead free.", darlington: "High Vbe: a Darlington or a resistor in the base.",
    lowDrive: "3.3 V is too little to open this transistor fully.",
    interchangeable: "Drain and source are interchangeable: the tester cannot tell them.",
    holding: "Large devices need more holding current than the tester gives: they look like a diode.",
    plusOn: "Plus was on {} while measuring.",
};
const DOING: Record<Doing, Word> = {
    survey: "looking between the probes", transistors: "checking transistors", diodes: "measuring diodes",
    resistance: "measuring resistance", small: "looking for a small capacitance", capacitor: "measuring capacitor {}",
    pins: "resistances of the chip pins", followers: "probes and follower offsets", esrZero: "ESR zero",
    emptyProbes: "capacitance of the empty probes",
};
const CAUSE: Record<Cause, Word> = {
    badRequest: "the tester cannot do this with these pins or times", probeLive: "voltage stays on the probes",
    busy: "the tester is busy", flash: "the calibration was not stored", refused: "the tester refused: {}", stopped: "stopped",
    damaged: "damaged bytes came from the tester", disconnected: "the tester is disconnected",
    notConnected: "the tester is not connected", noAnswer: "the tester does not answer", notJoined: "{} and {} are not joined",
    notEmpty: "something is between {} and {}: take everything off the probes",
    shortRecord: "the tester sent {} record points instead of {}", tooManySteps: "{} steps in a command, {} at most",
};
const INSTEAD: Record<Extract<Value["of"], string>, Word> = {
    openAtZero: "open already at zero voltage", beyondReach: "more than the tester has (3.3 V)",
};
const HOW: Record<NonNullable<Value["how"]>, Word> = { commonEmitter: "common emitter", follower: "follower" };

/** Every word these tables and the Writer ask of a language. */
export const KEYS: Word[] = [...new Set<Word>([
    ...[TITLE, KIND, ROLE, NAME, REMARK, DOING, CAUSE, INSTEAD, HOW].flatMap(t => Object.values<Word>(t)),
    "about", "above", "at", "open circuit", "no inductance seen",
])];

// ------------------------------------------------------------------------------------------------ the signs

interface Signs { prefix: Record<Prefix, string>; unit: Record<Unit, string>; by: Record<NonNullable<Value["by"]>, string>; }
const SI: Signs = {
    prefix: { G: "G", M: "M", k: "k", "": "", m: "m", u: "µ", n: "n", p: "p" },
    unit: { "": "", ohm: "Ω", F: "F", H: "H", V: "V", A: "A", Hz: "Hz", s: "s", "%": "%" },
    by: { Ic: "Ic", Ib: "Ib", Vgs: "|Vgs|" },
};
const RUSSIAN: Signs = {
    prefix: { G: "Г", M: "М", k: "к", "": "", m: "м", u: "мк", n: "н", p: "п" },
    unit: { "": "", ohm: "Ом", F: "Ф", H: "Гн", V: "В", A: "А", Hz: "Гц", s: "с", "%": "%" },
    by: { Ic: "Iк", Ib: "Iб", Vgs: "|Uзи|" },
};
/** The languages that write a decimal point; the others a comma. */
const POINT: readonly Lang[] = ["en", "zh", "zh-TW", "ja", "ko"];

/** `frame` with its {} filled in turn. */
const filled = (frame: string, inside: readonly (string | number)[]): string =>
    frame.split("{}").reduce((out, part, i) => out + (inside[i - 1] ?? "") + part);

// ------------------------------------------------------------------------------------------------ the writer

/** Writes what ../core says in one language; `words` - those of the language, English is the key itself. */
export class Writer {
    private readonly signs: Signs;
    private readonly point: boolean;
    private readonly words: Partial<Record<Word, string>>;

    constructor(lang: Lang, words: Partial<Record<Word, string>>) {
        this.signs = lang === "ru" ? RUSSIAN : SI;
        this.point = POINT.includes(lang);
        this.words = words;
    }

    word(w: Word): string { return this.words[w] ?? w; }

    private num(figures_: string): string { return this.point ? figures_ : figures_.replace(".", ","); }

    quantity(v: Quantity): string {
        const [x, prefix] = figures(v);
        const text = v.unit === "" ? x : `${this.num(x)} ${this.signs.prefix[prefix]}${this.signs.unit[v.unit]}`;
        if (v.is === "below") return "< " + text;
        return v.is ? `${this.word(v.is)} ${text}` : text;
    }

    /** A number with so many places after the point, no prefix. */
    fixed(x: number, places: number, unit: Unit): string { return `${this.num(x.toFixed(places))} ${this.signs.unit[unit]}`; }

    value(v: Value): string {
        let text = typeof v.of === "string" ? this.word(INSTEAD[v.of]) : this.quantity(v.of);
        if (v.at) {
            const at = `${this.word("at")} ${v.by ? this.signs.by[v.by] + " = " : ""}${this.quantity(v.at)}`;
            text += v.bracket ? ` (${at})` : " " + at;
        }
        return v.how ? `${text} (${this.word(HOW[v.how])})` : text;
    }

    /** A measurement between two probes: ohms ( Infinity - nothing conducts ), farads, henries ( 0 - no coil ). */
    reading(what: "r" | "c" | "l", x: number): string {
        if (what === "r") return Number.isFinite(x) ? this.quantity({ x, unit: "ohm", digits: 4 }) : this.word("open circuit");
        if (what === "l") return x ? this.quantity({ x, unit: "H" }) : this.word("no inductance seen");
        return this.quantity({ x, unit: "F" });
    }

    title(f: Found): string {
        const kind = KIND[f.title];
        return filled(this.word(TITLE[f.title]), [kind ? this.word(kind) : SIGN[f.title] ?? f.number ?? ""]);
    }

    role(r: Role): string { return r === "+" || r === "−" || r === "T1" || r === "T2" ? r : this.word(ROLE[r]); }

    name(n: Name): string {
        if (n === "" || n === "esr") return n && "ESR";
        if (n === "p12" || n === "p13" || n === "p23") return `${probe(PAIR[n][0])} – ${probe(PAIR[n][1])}`;
        return this.word(NAME[n]);
    }

    note(n: Note): string { return filled(this.word(REMARK[n.key]), n.probe === undefined ? [] : [probe(n.probe)]); }

    doing(what: Doing, a?: number, b?: number): string {
        return filled(this.word(DOING[what]), a === undefined || b === undefined ? [] : [`${probe(a)} – ${probe(b)}`]);
    }

    /** An error of the console in words; one of the browser or of the system has its own. */
    error(e: Error): string { return e instanceof Fault ? filled(this.word(CAUSE[e.key]), e.of) : e.message; }
}
