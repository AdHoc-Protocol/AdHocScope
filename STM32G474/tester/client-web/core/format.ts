// What the console says is numbers with their units and keys; cli.ts and the page put them into words ( page/text.ts ).

export type Unit = "" | "ohm" | "F" | "H" | "V" | "A" | "Hz" | "s" | "%";
export type Prefix = "G" | "M" | "k" | "" | "m" | "u" | "n" | "p";

export interface Quantity {
    /** In the unit without a prefix. */
    x: number;
    unit: Unit;
    /** Significant digits; three unless said. */
    digits?: number;
    /** Written with this prefix and as short as it is: a limit, like "< 0,1 µA". Absent: the prefix goes by x. */
    prefix?: Prefix;
    /** What the truth is of x. */
    is?: "below" | "above" | "about";
}

export const q = (x: number, unit: Unit, digits?: number): Quantity => ({ x, unit, digits });

const PREFIXES: [number, Prefix][] = [[1e9, "G"], [1e6, "M"], [1e3, "k"], [1, ""], [1e-3, "m"], [1e-6, "u"], [1e-9, "n"], [1e-12, "p"]];

/** The figures, with a point, and the prefix: the screen, the command line and the voice round the same way. */
export function figures(v: Quantity): [string, Prefix] {
    if (v.unit === "") return [String(Math.round(v.x)), ""];            // a ratio: the gain
    if (!isFinite(v.x)) return ["—", ""];
    if (v.prefix !== undefined) return [String(+(v.x / PREFIXES.find(p => p[1] === v.prefix)![0]).toPrecision(12)), v.prefix];
    const a = Math.abs(v.x);
    if (a < 1e-13) return ["0", ""];
    const [scale, prefix] = PREFIXES.find(([s]) => a >= s * 0.9995) ?? PREFIXES[PREFIXES.length - 1];
    const x = v.x / scale;
    const whole = Math.max(1, Math.floor(Math.log10(Math.abs(x))) + 1);
    return [x.toFixed(Math.max(0, (v.digits ?? 3) - whole)), prefix];
}

export const probe = (p: number): string => "TP" + (p + 1);

/** What the console tells it is doing; `a`, `b` - the probes it is about. */
export type Doing = "survey" | "transistors" | "diodes" | "resistance" | "small" | "capacitor" | "pins" | "followers" | "esrZero" | "emptyProbes";
export type Say = (what: Doing, a?: number, b?: number) => void;

export type Cause = "badRequest" | "probeLive" | "busy" | "flash" | "refused" | "stopped" | "damaged" | "disconnected" | "notConnected"
    | "noAnswer" | "notJoined" | "notEmpty" | "shortRecord" | "tooManySteps";

/** An error of the console: its cause and what goes into the words of it. */
export class Fault extends Error {
    readonly key: Cause;
    readonly of: (number | string)[];
    constructor(key: Cause, ...of: (number | string)[]) {
        super([key, ...of].join(" "));
        this.key = key;
        this.of = of;
    }
}
