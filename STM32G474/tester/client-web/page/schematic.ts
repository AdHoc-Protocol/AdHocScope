// The part drawn as in a circuit diagram, each of its leads named by the probe it is on.

import type { Found, Role } from "../core/semi.ts";
import { SVG } from "./icons.ts";
import type { Writer } from "./text.ts";

/** What a lead is told by: its probe and, under it, its role. */
export interface Lead { probe: number; role: string; }

type Point = [number, number];

function node(tag: string, set: Record<string, string | number>, text?: string): SVGElement {
    const e = document.createElementNS(SVG, tag);
    for (const [name, value] of Object.entries(set)) e.setAttribute(name, String(value));
    if (text !== undefined) e.textContent = text;
    return e;
}

class Drawing {
    readonly el = node("svg", { viewBox: "0 0 220 172", class: "schematic", role: "img" }) as SVGSVGElement;

    line(...points: Point[]): void { this.path("M" + points.map(p => p.join(" ")).join("L")); }
    path(d: string, cls = "wire"): void { this.el.append(node("path", { d, class: cls })); }
    /** A filled head of an arrow at `to`, pointing away from `from`. */
    arrow(from: Point, to: Point, size = 9): void {
        const angle = Math.atan2(to[1] - from[1], to[0] - from[0]);
        const wing = (side: number) => `${to[0] - size * Math.cos(angle + side)} ${to[1] - size * Math.sin(angle + side)}`;
        this.path(`M${to[0]} ${to[1]}L${wing(0.42)}L${wing(-0.42)}Z`, "head");
    }
    text(x: number, y: number, text: string, cls = "note", anchor = "middle"): void {
        this.el.append(node("text", { x, y, class: cls, "text-anchor": anchor }, text));
    }

    /** The end of a lead: a dot, the probe and the role. `side` - where the words stand. */
    lead(at: Point, lead: Lead | undefined, side: "left" | "right" | "top" | "bottom" | "under"): void {
        if (!lead) return;
        const [x, y] = at, cls = `tp${lead.probe + 1}`;
        this.el.append(node("circle", { cx: x, cy: y, r: 4.5, class: "dot " + cls }));
        const name = `TP${lead.probe + 1}`;
        if (side === "under") this.text(x, y + 21, name, "probe " + cls);
        else if (side === "left" || side === "right") {
            const tx = side === "left" ? x - 2 : x + 2, anchor = side === "left" ? "start" : "end";
            this.text(tx, y - 11, name, "probe " + cls, anchor);
            this.text(tx, y + 20, lead.role, "role", anchor);
        } else {
            this.text(x + 10, side === "top" ? y + 4 : y - 4, name, "probe " + cls, "start");
            this.text(x + 10, side === "top" ? y + 18 : y + 10, lead.role, "role", "start");
        }
    }
}

// ------------------------------------------------------------------------------------------------ two leads

export type Two = "resistor" | "capacitor" | "inductor" | "jumper" | "diode" | "led" | "schottky" | "unknown";

/** A part between two leads; `mark` - what is written under the symbol. */
export function twoLeads(kind: Two, one: Lead, two: Lead, mark = ""): SVGSVGElement {
    const d = new Drawing();
    const y = 80;
    switch (kind) {
        case "resistor":
        case "unknown":
            d.line([16, y], [70, y]);
            d.line([150, y], [204, y]);
            d.path(`M70 ${y - 16}h80v32h-80z`);
            if (kind === "unknown") d.text(110, y + 6, "?", "sign");
            break;
        case "inductor":
            d.line([16, y], [66, y]);
            d.line([154, y], [204, y]);
            d.path(`M66 ${y}a11 11 0 0 1 22 0a11 11 0 0 1 22 0a11 11 0 0 1 22 0a11 11 0 0 1 22 0`);
            break;
        case "capacitor":
            d.line([16, y], [101, y]);
            d.line([119, y], [204, y]);
            d.path(`M101 ${y - 28}v56M119 ${y - 28}v56`, "plate");
            if (one.role === "+") d.text(86, y - 22, "+", "sign");
            break;
        case "jumper":
            d.line([16, y], [204, y]);
            break;
        default:
            d.line([16, y], [92, y]);
            d.line([126, y], [204, y]);
            d.path(`M92 ${y - 19}L126 ${y}L92 ${y + 19}Z`);
            d.path(kind === "schottky" ? `M133 ${y - 14}v-6h-7v40h-7v-6` : `M126 ${y - 20}v40`);
            if (kind === "led") {
                for (const x of [100, 118]) { d.line([x, y - 24], [x + 14, y - 40]); d.arrow([x, y - 24], [x + 16, y - 42], 8); }
            }
    }
    d.lead([16, y], one, "left");
    d.lead([204, y], two, "right");
    if (mark) d.text(110, 136, mark, "value");
    return d.el;
}

// ------------------------------------------------------------------------------------------------ three leads

function bipolar(npn: boolean, base: Lead, collector: Lead, emitter: Lead): SVGSVGElement {
    const d = new Drawing();
    d.path("M110 80m-44 0a44 44 0 1 0 88 0a44 44 0 1 0-88 0", "ring");
    d.line([16, 80], [90, 80]);
    d.path("M90 54v52", "plate");
    d.line([90, 68], [128, 46], [128, 16]);
    d.line([90, 92], [128, 114], [128, 156]);
    if (npn) d.arrow([90, 92], [122, 111], 11);
    else d.arrow([128, 114], [97, 96], 11);
    d.lead([16, 80], base, "left");
    d.lead([128, 16], collector, "top");
    d.lead([128, 156], emitter, "bottom");
    return d.el;
}

function mosfet(n: boolean, gate: Lead, drain: Lead, source: Lead): SVGSVGElement {
    const d = new Drawing();
    d.line([16, 104], [78, 104]);
    d.path("M78 56v48", "plate");
    d.path("M90 50v16M90 72v16M90 94v16", "plate");
    d.line([90, 58], [124, 58], [124, 16]);
    d.line([90, 102], [124, 102], [124, 156]);
    d.line([90, 80], [124, 80], [124, 102]);
    if (n) d.arrow([124, 80], [93, 80]);
    else d.arrow([90, 80], [121, 80]);
    // the body diode: from the source to the drain in N channel, the other way about in P channel
    d.line([124, 40], [160, 40], [160, 68]);
    d.line([124, 120], [160, 120], [160, 92]);
    d.path(n ? "M149 92h22L160 70ZM149 69h22" : "M149 68h22L160 90ZM149 91h22");
    d.line([160, 68], [160, 70]);
    d.line([160, 90], [160, 92]);
    d.lead([16, 104], gate, "left");
    d.lead([124, 16], drain, "top");
    d.lead([124, 156], source, "bottom");
    return d.el;
}

function junctionFet(n: boolean, gate: Lead, upper: Lead, lower: Lead): SVGSVGElement {
    const d = new Drawing();
    d.line([16, 98], [100, 98]);
    d.path("M100 52v56", "plate");
    d.line([100, 62], [134, 62], [134, 16]);
    d.line([100, 98], [134, 98], [134, 156]);
    if (n) d.arrow([60, 98], [96, 98], 11);
    else d.arrow([100, 98], [70, 98], 11);
    d.lead([16, 98], gate, "left");
    d.lead([134, 16], upper, "top");
    d.lead([134, 156], lower, "bottom");
    return d.el;
}

function thyristor(gate: Lead, upper: Lead, lower: Lead): SVGSVGElement {
    const d = new Drawing();
    d.line([120, 16], [120, 66]);
    d.path("M101 66h38L120 98Z");
    d.path("M101 98h38", "plate");
    d.line([120, 98], [120, 156]);
    d.line([113, 98], [86, 122], [16, 122]);
    d.lead([120, 16], upper, "top");
    d.lead([120, 156], lower, "bottom");
    d.lead([16, 122], gate, "left");
    return d.el;
}

function triac(gate: Lead, t2: Lead, t1: Lead): SVGSVGElement {
    const d = new Drawing();
    d.line([130, 16], [130, 62]);
    d.path("M98 62h64M98 100h64", "plate");
    d.path("M98 62h32L114 100ZM130 100h32L146 62Z");
    d.line([130, 100], [130, 156]);
    d.line([108, 100], [82, 122], [16, 122]);
    d.lead([130, 16], t2, "top");
    d.lead([130, 156], t1, "bottom");
    d.lead([16, 122], gate, "left");
    return d.el;
}

function potentiometer(wiper: Lead, one: Lead, two: Lead): SVGSVGElement {
    const d = new Drawing();
    d.line([16, 112], [70, 112]);
    d.line([150, 112], [204, 112]);
    d.path("M70 96h80v32h-80z");
    d.line([110, 24], [110, 92]);
    d.arrow([110, 60], [110, 96], 11);
    d.lead([110, 24], wiper, "top");
    d.lead([16, 112], one, "left");
    d.lead([204, 112], two, "right");
    return d.el;
}

/** Three probes, a resistor between each two: `values` in the order TP1-TP2, TP1-TP3, TP2-TP3. */
function three(values: readonly string[]): SVGSVGElement {
    const d = new Drawing();
    const at: Point[] = [[110, 22], [34, 140], [186, 140]];
    const side = (a: number, b: number, value: string, dx: number, dy: number) => {
        const [x1, y1] = at[a], [x2, y2] = at[b], x = (x1 + x2) / 2, y = (y1 + y2) / 2;
        const angle = Math.atan2(y2 - y1, x2 - x1), c = Math.cos(angle), s = Math.sin(angle);
        const corner = (along: number, across: number) => `${x + along * c - across * s} ${y + along * s + across * c}`;
        d.line([x1, y1], [x - 24 * c, y - 24 * s]);
        d.line([x + 24 * c, y + 24 * s], [x2, y2]);
        d.path(`M${corner(-24, -10)}L${corner(24, -10)}L${corner(24, 10)}L${corner(-24, 10)}Z`);
        d.text(x + dx, y + dy, value, "value small");
    };
    side(0, 1, values[0] ?? "", -44, -4);
    side(0, 2, values[1] ?? "", 44, -4);
    side(1, 2, values[2] ?? "", 0, 28);
    d.lead(at[0], { probe: 0, role: "" }, "top");
    // the two below: their names under the dots, clear of the sides
    d.lead(at[1], { probe: 1, role: "" }, "under");
    d.lead(at[2], { probe: 2, role: "" }, "under");
    return d.el;
}

/** Nothing was found: the three probes and nothing between them. */
export function empty(): SVGSVGElement {
    const d = new Drawing();
    ([[110, 30], [40, 130], [180, 130]] as Point[]).forEach((at, probe) => d.lead(at, { probe, role: "" }, probe ? probe === 1 ? "left" : "right" : "top"));
    d.text(110, 96, "—", "sign");
    return d.el;
}

/** The drawing of what was found, its roles and values written by `tx`. */
export function schematic(f: Found, tx: Writer): SVGSVGElement {
    const values = f.items.map(i => tx.value(i.value));
    const lead = (name: Role, nth = 0): Lead => {
        const pin = f.pins.filter(p => p.role === name)[nth] ?? { probe: 0, role: name };
        return { probe: pin.probe, role: tx.role(pin.role) };
    };
    const two = (kind: Two, a: Lead, b: Lead, mark = "") => twoLeads(kind, a, b, mark);
    // the leads of a part with two of them, the lower probe at the left
    const ends = () => {
        const [a, b] = [...f.pins].sort((x, y) => x.probe - y.probe);
        return [{ probe: a.probe, role: tx.role(a.role) }, { probe: b.probe, role: tx.role(b.role) }] as const;
    };
    switch (f.kind) {
        case "resistor": return two(f.title === "jumper" ? "jumper" : "resistor", ...ends(), values[0]);
        case "inductor": return two("inductor", ...ends(), values[0]);
        case "capacitor": return two("capacitor", lead("+"), lead("−"), values[0]);
        case "diode": {
            const kind = f.title === "led" ? "led" : f.title === "schottky" ? "schottky" : "diode";
            const first = f.items[0]?.value.of;              // the forward voltage, without what it was measured at
            return two(kind, lead("anode"), lead("cathode"), typeof first === "object" ? tx.quantity(first) : "");
        }
        case "bjt": return bipolar(f.title === "npn", lead("base"), lead("collector"), lead("emitter"));
        case "mosfet": return mosfet(f.title === "mosfetN", lead("gate"), lead("drain"), lead("source"));
        case "jfet": return junctionFet(f.title === "jfetN", lead("gate"), lead("drainSource"), lead("sourceDrain"));
        case "thyristor": return thyristor(lead("control"), lead("anode"), lead("cathode"));
        case "triac": return triac(lead("control"), lead("T2"), lead("T1"));
        case "potentiometer": return potentiometer(lead("wiper"), lead("end"), lead("end", 1));
        case "resistors": return three(values);
        default: return empty();
    }
}
