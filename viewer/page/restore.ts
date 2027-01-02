// The question a page asks on coming to an instrument others may use: the panel the person had is not the one that
// stands, and it is not put back by itself ( core/panel.ts, arrive ). A card over the foot of the screen, no dialog of
// the browser: the page works on under it. Two answers: the person's settings go into the instrument, at once; or what
// stands is taken, and the saved settings are forgotten for it. Left unanswered it is asked again on the next visit -
// unless something of the panel was turned, which is an answer too.

import type { Device, Network } from "../core/device.ts";
import { COLUMNS, profile, perDiv, tenfold, UNITS_PER_DIV, type Change, type Settings } from "../core/panel.ts";
import { h, si, t } from "./ui";

/** One other that holds the instrument, as the instrument names it. */
export function clientWords(o: NonNullable<Network["others"]>[number]): string {
    const dotted = (v: number) => [v >>> 24, v >>> 16 & 255, v >>> 8 & 255, v & 255].join(".");
    return [
        o.kind === "usb" ? "USB" : o.kind === "web" ? t("web page") : "LAN", o.address === undefined ? "" : dotted(o.address),
        o.encrypted ? t("encrypted") : "", `${t("since")} ${new Date(o.since).toTimeString().slice(0, 5)}`,
    ].filter(Boolean).join(" ");
}

/** Why the panel was not put back by itself, and what putting it back means for others. `through` - the instrument
    is reached through the gateway, where viewers it does not know of may be watching. */
function reasons(standing: Device["standing"], through: boolean): string[] {
    const others = standing?.others;
    if (others?.length) return [`${t("Others are connected now:")} ${others.map(clientWords).join(" · ")}`, t("Restoring changes their picture too.")];
    const why = t(standing?.set ? "It was not done by itself: the instrument has been set since it was switched on."
        : "It was not done by itself: the instrument may have been set from its own keys or by someone else.");
    return through ? [why, t("Others may be watching through the gateway: restoring changes their picture too.")] : [why];
}

/** The value of one thing of a panel, in words; `name` - of the input or line at a place of the series. */
function valueOf(s: Settings, { what, input = 0 }: Change, name: (series: number) => string, line: (n: number) => string): string {
    const c = s.channel[input], bits = (mask: number, of: (i: number) => string) => {
        const list: string[] = [];
        for (let i = 0; i < 32 && mask >>> i; i++) if (mask >>> i & 1) list.push(of(i));
        return list.join(", ") || "—";
    };
    switch (what) {
        case "inputs": return bits(s.inputs, name);
        case "lines": return bits(s.lines, line);
        case "timeDiv": return `${si(profile.tdiv_ns[s.timeDiv] * 1e-9, "s")}/div`;
        case "voltsDiv": return `${si(profile.vdiv_mv[c.voltsDiv] / 1000 * tenfold(c), "V")} V/div`;
        case "offset": return si(c.offset / UNITS_PER_DIV * perDiv(c), "V");
        case "coupling": return profile.couplings[c.coupling];
        case "threshold": return c.threshold === undefined ? t("Auto") : si(c.threshold * tenfold(c), "V", 3);
        case "position": return s.position >= 0 && s.position < COLUMNS ? `${Math.round(s.position / COLUMNS * 100)} %`
            : si((COLUMNS / 2 - s.position) / COLUMNS * profile.divisions_x * profile.tdiv_ns[s.timeDiv] * 1e-9, "s", 3);
        case "acquire": return t(profile.acquires[s.acquire]);
        case "triggerType": return t(profile.trigger_types[s.triggerType]);
        case "triggerMode": return t(profile.trigger_modes[s.triggerMode]);
        case "edge": return t(profile.slopes[s.edge]);
        case "source": return s.digital ? line(s.logicBit) : name(s.source);
        case "level": return si(s.level * tenfold(s.channel[s.source]), "V", 3);
    }
}

const LABELS: Record<Change["what"], string> = {
    inputs: "Analog inputs", lines: "Digital lines", timeDiv: "Time scale", voltsDiv: "", offset: "Vertical position", coupling: "", threshold: "Threshold",
    position: "Horizontal position", acquire: "Acquisition", triggerType: "Trigger type", triggerMode: "Trigger mode", edge: "Slope",
    source: "Trigger source", level: "Trigger level",
};

export class RestoreCard {
    private readonly why = h("div", {});
    private readonly list = h("ul", {});
    readonly el = h("div", { class: "restore", hidden: true });

    constructor(private readonly host: {
        /** The names of an input and of a digital line. */
        input(i: number): string; line(n: number): string;
        /** The person chose. */
        answer(restore: boolean): void;
    }) {
        this.el.setAttribute("role", "dialog");
        const title = t("Restore your settings from last time?");
        this.el.setAttribute("aria-label", title);
        this.el.append(
            h("h4", { textContent: title }),
            this.why,
            h("p", { class: "note", textContent: t("Restoring would change:") }),
            this.list,
            h("div", { class: "keys" },
                h("button", { type: "button", class: "key", textContent: t("Restore mine"), onclick: () => host.answer(true) }),
                h("button", { type: "button", class: "key", textContent: t("Use the current ones"), onclick: () => host.answer(false) })));
    }

    /** The reasons as they were when the page came to the instrument. */
    explain(standing: Device["standing"], through: boolean): void {
        this.why.replaceChildren(...reasons(standing, through).map(text => h("p", { textContent: text })));
    }

    /** `changes` of the panel `now` on the screen into `theirs`; none: nothing to ask. */
    show(changes: readonly Change[] | undefined, now: Settings, theirs: Settings | undefined): void {
        this.el.hidden = !changes?.length || !theirs;
        if (this.el.hidden) return;
        this.list.replaceChildren(...changes!.map(change => {
            const { what, input } = change;
            const label = [input === undefined ? "" : this.host.input(input), LABELS[what] && t(LABELS[what])].filter(Boolean).join(" ");
            const value = (s: Settings) => valueOf(s, change, this.host.input, this.host.line);
            return h("li", {}, `${label}: `, h("span", { class: "was", textContent: value(now) }), " → ", h("b", { textContent: value(theirs!) }));
        }));
    }

    get shown(): boolean { return !this.el.hidden; }
}
