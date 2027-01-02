// What the screen of the instrument shows: the parts that were found, a measurement between two probes in large
// figures, the frequency counter.

import type { Found } from "../core/semi.ts";
import type { Counter } from "../core/link.ts";
import { probe } from "../core/format.ts";
import { schematic, twoLeads, type Two } from "./schematic.ts";
import { alike, deviation, difference, type Measured } from "./reference.ts";
import { h, t, tx } from "./ui.ts";

const pins = (f: Found) => [...f.pins].sort((x, y) => x.probe - y.probe);

/** One found part: its drawing, its name, its values; `ref` - the part of the reference it is compared with. */
export function card(f: Found, ref: Found | undefined): HTMLElement {
    const facts = h("div", { class: "facts" }, h("h2", { textContent: tx.title(f) }));
    if (f.pins.length) facts.append(h("div", { class: "pins" }, ...pins(f).map(p =>
        h("span", {}, h("b", { class: `tp${p.probe + 1}`, textContent: probe(p.probe) }), tx.role(p.role)))));
    if (ref) {
        const same = alike(f, ref);
        const what = [tx.title(ref), ...pins(ref).map(p => `${probe(p.probe)} ${tx.role(p.role)}`)].join(" · ");
        facts.append(h("p", { class: same ? "verdict same" : "verdict differs" }, same ? `✓ ${t("Reference part")}` : `≠ ${t("Reference part")}: ${what}`));
    }
    const table = h("table");
    if (ref) table.append(h("tr", {}, h("th"), h("th"), h("th", { textContent: t("Reference part") })));
    // the same names go one after another ( the forward voltage at three currents ): matched by their order
    const taken = new Set<number>();
    for (const item of f.items) {
        const at = ref ? ref.items.findIndex((other, k) => !taken.has(k) && other.name === item.name) : -1;
        if (at >= 0) taken.add(at);
        const other = at >= 0 ? ref!.items[at].value : undefined, d = other && difference(item.value, other);
        table.append(h("tr", {}, h("td", { textContent: tx.name(item.name) }), h("td", { textContent: tx.value(item.value) }),
            ref ? h("td", { class: "ref" }, other ? tx.value(other) : "—", d !== undefined && h("b", { textContent: `Δ ${percent(d)}` })) : undefined));
    }
    facts.append(table);
    for (const note of f.notes) facts.append(h("p", { class: "note", textContent: tx.note(note) }));
    const drawing = schematic(f, tx);
    return h("article", {}, drawing as unknown as Node, facts);
}

/** The value of a measurement in the words of the page. */
export const valueOf = (m: Measured): string => tx.reading(m.what, m.value);
const esrOf = (ohm: number) => tx.quantity({ x: ohm, unit: "ohm", digits: 2 });

export const NAMES = { r: "Resistance", c: "Capacitance and ESR", l: "Inductance" } as const;
const SHAPE: Record<Measured["what"], Two> = { r: "resistor", c: "capacitor", l: "inductor" };

const percent = (d: number) => `${d > 0 ? "+" : ""}${tx.fixed(d, Math.abs(d) < 10 ? 2 : 1, "%")}`;

/** A measurement in large figures; `ref` - the reference it is compared with, of the same kind. */
export function measured(m: Measured | undefined, what: Measured["what"], a: number, b: number, ref: Measured | undefined): HTMLElement {
    const value = m && m.what === what && m.a === a && m.b === b ? m : undefined;
    const open = value && (what === "r" ? !Number.isFinite(value.value) : what === "l" && !value.value);
    const drawing = twoLeads(open ? "unknown" : SHAPE[what], { probe: a, role: what === "c" ? "+" : "" }, { probe: b, role: what === "c" ? "−" : "" });
    const d = value && ref && ref.what === what ? deviation(value.value, ref.value) : undefined;
    return h("div", { class: "reading" },
        h("h2", { textContent: `${t(NAMES[what])} · ${probe(a)} – ${probe(b)}` }),
        drawing as unknown as Node,
        h("p", { class: open ? "big open" : "big", textContent: value ? valueOf(value) : "—" }),
        value?.esr !== undefined ? h("p", { class: "second", textContent: `ESR ${esrOf(value.esr)}` }) : undefined,
        ref && ref.what === what ? h("p", { class: "verdict" },
            `${t("Reference part")}: ${valueOf(ref)}${ref.esr !== undefined ? `, ESR ${esrOf(ref.esr)}` : ""}`,
            d !== undefined ? h("b", { textContent: ` · Δ ${percent(d)}` }) : undefined) : undefined);
}

export function frequencyText(r: Counter | undefined): string {
    if (!r) return "—";
    return r.periods ? tx.quantity({ x: r.periods * r.timer_hz / r.span_ticks, unit: "Hz", digits: 6 }) : t("no signal");
}
export function dutyText(r: Counter | undefined): string {
    return r?.periods && r.cycle_ticks ? `${t("duty")} ${tx.fixed(100 * r.high_ticks / r.cycle_ticks, 1, "%")}` : "";
}

/** The counter on the screen: its two lines are written anew with every reading. */
export class CounterView {
    private readonly value = h("p", { class: "big" });
    private readonly duty = h("p", { class: "second" });
    readonly el = h("div", { class: "reading" }, h("h2", { textContent: `${t("Frequency counter")} · PA0` }), this.value, this.duty);

    show(r: Counter | undefined): void {
        this.value.textContent = frequencyText(r);
        this.duty.textContent = dutyText(r);
    }
}
