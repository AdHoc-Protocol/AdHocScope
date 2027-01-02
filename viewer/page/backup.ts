// What this browser keeps: written into one settings file, and read from such a file of another browser. An import
// shows what it replaces and adds before it does it; the page is then loaded anew.

import { apply, collect, plan, type Plan } from "../core/backup.ts";
import { Refused, canSeal, freeze, isSealed, ofWhat, readSettings, writeSettings, type Group, type Kind } from "../core/kept.ts";
import { screenOf } from "../core/persist.ts";
import * as library from "./library";
import { download, field, h, key, named, t } from "./ui";

const WORDS: Record<Kind, string> = {
    Page: "Languages and layout", Gateways: "Gateway", Instrument: "Instrument", Panel: "Front panel", Voltmeter: "Voltmeter",
    Watchdog: "Voltage watchdog", Live: "Live data in Excel", Analysis: "Analysis", Sources: "Analysis", Math: "Math trace",
    XY: "XY view", View: "View", Decoder: "Signal", Wave: "Drawn waveform", Bode: "Frequency response",
    BodeReference: "Frequency response", Recorders: "Long recorder", Sequence: "Segments and averaging",
    LanKey: "Encryption keys", Reference: "Known good", Record: "Known good", Zoom: "Zoom windows", Mask: "Mask test", Beams: "Beam color",
};
/** The kinds whose groups are of one instrument each: its name is told with them. */
const OF_INSTRUMENT: readonly Kind[] = ["Panel", "Sources", "Math", "XY", "View", "Decoder", "Wave", "Zoom", "Mask", "Beams"];

/** The groups in words: every kind once, with the instruments it is of. */
function told(groups: readonly Group[]): string {
    const words = new Map<string, Set<string>>();
    for (const g of groups) {
        // the persistence of the screen is kept as a pack of the XY view, of "<instrument>:screen" ( core/persist.ts )
        const name = g.kind === "XY" && ofWhat(g.kind, g.pack) === screenOf(ofWhat(g.kind, g.pack).split(":")[0]) ? "Persistence" : WORDS[g.kind];
        const word = t(name), of = words.get(word) ?? new Set<string>();
        if (OF_INSTRUMENT.includes(g.kind)) of.add(ofWhat(g.kind, g.pack).split(":")[0]);
        words.set(word, of);
    }
    return [...words].map(([word, of]) => of.size ? `${word} (${[...of].join(", ")})` : word).join(", ");
}

/** A question in a window of its own; false - it was closed otherwise than by `yes`. */
function ask(title: string, yes: string, content: Node[]): Promise<boolean> {
    return new Promise(answered => {
        let taken = false;
        const form = h("form", {}, ...content, h("div", { class: "keys" },
            h("button", { type: "submit", class: "key", textContent: yes }),
            h("button", { type: "button", class: "key", textContent: t("Cancel"), onclick: () => box.close() })));
        const box = h("dialog", {}, h("h4", {}, title), form);
        form.onsubmit = e => { e.preventDefault(); taken = true; box.close(); };
        box.onclose = () => { box.remove(); answered(taken); };
        document.body.append(box);
        box.showModal();
    });
}

export function backupBlock(toast: (text: string, bad?: boolean) => void): Node[] {
    const keys = h("input", { type: "checkbox" });
    const warning = h("p", { class: "note", hidden: true, textContent: t("Whoever has the file can reach your instruments: set a password") });
    keys.onchange = () => { warning.hidden = !keys.checked; };
    const password = named(h("input", { type: "password", class: "wanted", autocomplete: "new-password", disabled: !canSeal() }), t("Password"));

    async function write(): Promise<void> {
        const groups = await collect(library, keys.checked).catch(() => collect(undefined, keys.checked)); // storage of the records may be closed
        const bytes = await writeSettings(groups, password.value || undefined);
        download(`adhocscope-settings-${new Date().toISOString().slice(0, 10)}.adh`, bytes);
    }

    async function read(file: File): Promise<void> {
        const bytes = new Uint8Array(await file.arrayBuffer());
        let secret: string | undefined;
        if (isSealed(bytes)) {
            const input = named(h("input", { type: "password", class: "wanted", required: true }), t("Password"));
            if (!await ask(t("The file has a password"), t("Open"), [field(t("Password"), input)])) return;
            secret = input.value;
        }
        const taken: Plan = await plan(await readSettings(bytes, secret), library);
        const line = (title: string, text: string) => h("p", { class: "note", textContent: `${t(title)}: ${text}` });
        const lines = [
            ...taken.replaced.length ? [line("Replaced", told(taken.replaced))] : [],
            ...taken.added.length ? [line("Added", told(taken.added))] : [],
            ...taken.references.length ? [line("Known good", taken.references.map(r => r.entry.name).join(", "))] : [],
            ...taken.unknown ? [line("Left out, unknown to this version", `${taken.unknown}`)] : [],
        ];
        if (!taken.replaced.length && !taken.added.length && !taken.references.length) { toast(t("Nothing to change")); return; }
        if (!await ask(t("Settings of this viewer"), t("Import"), lines)) return;
        const all = await apply(taken, library);
        freeze(); // what this page holds must not be written over what was taken
        if (!all) { toast(t("Not all was taken: this browser keeps no more"), true); setTimeout(() => location.reload(), 4000); }
        else location.reload();
    }

    const fail = (e: unknown) => toast(t((e as Error).message), true);
    const picker = h("input", { type: "file", accept: ".adh,.ADH", hidden: true });
    picker.onchange = () => {
        const file = picker.files?.[0];
        picker.value = ""; // the same file opens again
        if (file) void read(file).catch(e => e instanceof Refused ? fail(e) : toast((e as Error).message, true));
    };
    return [
        h("label", { class: "check" }, keys, h("span", { textContent: t("With the keys of gateways and encryption") })),
        warning,
        field(t("Password"), password),
        h("p", { class: "note", hidden: canSeal(), textContent: t("No password here: the browser allows it only on localhost, https and a page opened from a file") }),
        h("div", { class: "keys" },
            key("save", t("Export"), () => void write().catch(fail), t("Export")),
            key("open", t("Import"), () => picker.click(), t("Import"))),
        picker,
    ];
}
