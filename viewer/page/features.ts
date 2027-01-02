// What an instrument keeps and tests of itself: a history of its captures ( device.service.history ) and a test of every
// record against a mask made around the trace ( device.service.mask ). A block of the sheet of the horizontal settings
// and the body of a section of the tools, shown where the instrument has them.

import type { Device } from "../core/device.ts";
import { field, h, key, named, si, t } from "./ui";
import { fresh, load, save } from "../core/kept.ts";

export interface Block { el: HTMLElement; refresh(): void }

/** `device` - the one of the screen now. `clear` - the screen is made ready for a capture of the history: the captures,
    not the stream or an opened file. */
export function historyBlock(device: () => Device, clear: () => void, toast: (text: string, bad?: boolean) => void): Block {
    let records = 0, at = 0, age_ms = 0; // kept, and the one on the screen: so many before the newest, so much older
    let wanted: number | undefined, reading = false; // a slider outruns the line: only the last place is read
    async function go(back: number): Promise<void> {
        const history = device().service?.history;
        if (!history || !records) return;
        wanted = at = Math.min(records - 1, Math.max(0, back));
        say();
        if (reading) return;
        reading = true;
        try {
            while (wanted !== undefined) {
                const next = wanted;
                wanted = undefined;
                clear();
                age_ms = await history.show(next);
                if (wanted === undefined) at = next;
            }
        } catch (e) {
            wanted = undefined;
            toast(t((e as Error).message), true);
        }
        reading = false;
        refresh();
    }

    const keep = h("input", { type: "checkbox", onchange: () => device().service?.history?.set(keep.checked) });
    const count = h("span");
    const slider = named(h("input", { type: "range", min: "0", step: "1", oninput: () => void go(records - 1 - +slider.value) }), t("History of captures"));
    slider.style.flex = "1";
    const older = key("prev", t("Older capture"), () => void go(device().service?.history?.shown === undefined ? 0 : at + 1));
    const newer = key("next", t("Newer capture"), () => void go(at - 1));
    const live = key("live", t("Back to the live signal"), () => { wanted = undefined; device().service?.history?.live(); refresh(); });
    const told = h("p", { class: "note" });
    const browse = h("div", {}, h("div", { class: "keys" }, older, slider, newer, live), told);
    const el = h("div", { hidden: true }, h("h4", {}, t("History of captures")),
        h("label", { class: "check" }, keep, h("span", { textContent: t("Keep the captures") })), h("p", { class: "note" }, count), browse);

    function say(): void {
        const shown = device().service?.history?.shown !== undefined || reading;
        slider.max = String(Math.max(0, records - 1));
        slider.value = String(records - 1 - (shown ? at : 0));
        older.disabled = shown && at >= records - 1;
        newer.disabled = !shown || at === 0;
        live.disabled = !shown;
        told.textContent = !shown ? "" : `${records - at} / ${records}` + (reading || !at ? "" : ` · −${si(age_ms / 1000, "s", 3)}`);
    }
    function refresh(): void {
        const history = device().service?.history, now = history?.told();
        el.hidden = !now;
        if (!history || !now) return;
        keep.checked = !!now.on;
        records = now.records ?? 0;
        count.textContent = `${t("Captures kept")}: ${records}`;
        browse.hidden = !records;
        at = history.shown ?? (reading ? at : 0);
        say();
    }
    refresh();
    return { el, refresh };
}

/** How far around the trace the limits of a mask are made, divisions of the screen. */
const VERTICAL = [0.1, 0.2, 0.5, 1], HORIZONTAL = [0, 0.1, 0.2, 0.5];

/** `instrument` - whose margins are kept. */
export function maskBlock(device: () => Device, instrument: string, toast: (text: string, bad?: boolean) => void): Block {
    const was = load("Mask", instrument);
    const margin = (steps: number[], chosen: number) => {
        const select = h("select", { onchange: () => remember() }, ...steps.map(v => h("option", { value: String(v), textContent: String(v) })));
        select.value = String(steps.reduce((best, v) => Math.abs(v - chosen) < Math.abs(best - chosen) ? v : best));
        return select;
    };
    const vertical = margin(VERTICAL, was?.vertical_div ?? 0.2), horizontal = margin(HORIZONTAL, was?.horizontal_div ?? 0.1);
    function remember(): void {
        const pack = fresh("Mask");
        pack.instrument = instrument;
        pack.vertical_div = +vertical.value;
        pack.horizontal_div = +horizontal.value;
        save("Mask", pack);
    }
    const make = key("limitAbove", t("Make from the screen"), () => {
        try { device().service?.mask?.make(+vertical.value, +horizontal.value); }
        catch (e) { toast(t((e as Error).message), true); }
    }, t("Make from the screen"));
    const clear = key("trash", t("Clear"), () => device().service?.mask?.clear(), t("Clear"));
    const on = h("input", { type: "checkbox", onchange: () => device().service?.mask?.set({ on: on.checked }) });
    const stop = h("input", { type: "checkbox", onchange: () => device().service?.mask?.set({ stopOnFail: stop.checked }) });
    const counts = h("p", { class: "note" });
    const el = h("div", {},
        field(t("Above and below"), vertical, "div"), field(t("Left and right"), horizontal, "div"),
        h("div", { class: "keys" }, make, clear),
        h("label", { class: "check" }, on, h("span", { textContent: t("Test every record") })),
        h("label", { class: "check" }, stop, h("span", { textContent: t("Stop on a failure") })),
        counts);

    function refresh(): void {
        const mask = device().service?.mask, now = mask?.told();
        if (!mask || !now) return;
        on.checked = !!now.on;
        stop.checked = !!now.stopOnFail;
        make.disabled = !device().connected;
        const made = !!(mask.limits(0) || mask.limits(1));
        clear.disabled = !made && !now.on;
        counts.textContent = !now.on && !now.tested ? "" : `${t("Records tested")}: ${now.tested ?? 0} · ${t("failed")}: ${now.failed ?? 0}` +
            (made ? "" : ` · ${t("No mask is drawn: make one from the screen")}`);
        counts.classList.toggle("bad", !!now.failed);
    }
    refresh();
    return { el, refresh };
}
