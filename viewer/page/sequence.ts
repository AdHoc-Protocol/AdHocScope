// The memory of the instrument for many captures ( device.sequences ): segments one after another, or the mean of many.
// A block of the sheet of the horizontal settings, there for an instrument that has it.

import type { Device, Segment, SequenceWant } from "../core/device.ts";
import { field, h, key, named, segmented, si, t } from "./ui";
import { fresh, load, save } from "../core/kept.ts";

export interface SequenceBlock { el: HTMLElement; refresh(): void }

/** `device` - the one of the screen now. `clear` - the screen is made ready for a record of the memory: the captures,
    not the stream or an opened file. */
export function sequenceBlock(device: () => Device, clear: () => void, toast: (text: string, bad?: boolean) => void): SequenceBlock {
    const number = (value: string, min: number, max: number, step = "1") =>
        h("input", { type: "number", class: "volts", value, min: String(min), max: String(max), step, oninput: () => { keep(); refresh(); } });
    const value = (input: HTMLInputElement) => input.value.trim() && Number.isFinite(+input.value) ? +input.value : undefined;
    const fail = (e: unknown) => toast(t((e as Error).message), true);

    // ---- what to take

    let mean = false;
    const kind = segmented([t("Segments"), t("Average")], i => { mean = i === 1; keep(); refresh(); });
    const count = number("16", 1, 2048), records = number("16", 1, 65536), positions = number("1", 1, 50);
    const samples = number("", 80, 16382, "2"), holdoff = number("0", 0, 4000, "any");
    const round = h("input", { type: "checkbox", onchange: () => keep() });
    const most = h("span");
    const countField = field(t("Count"), count);
    countField.lastElementChild!.replaceWith(most);
    const was = load("Sequence");
    const show = (input: HTMLInputElement, v: number | undefined) => { if (v !== undefined) input.value = String(v); };
    if (was) {
        mean = was.average;
        round.checked = was.circular;
        show(count, was.segments);
        show(records, was.captures);
        show(positions, was.positions);
        samples.value = String(was.samples ?? "");
        show(holdoff, was.holdoff_ms === undefined ? undefined : +was.holdoff_ms.toPrecision(6));
    }
    function keep(): void {
        const pack = fresh("Sequence");
        const within = (input: HTMLInputElement) => {
            const v = value(input);
            return v === undefined ? undefined : Math.min(+input.max, Math.max(+input.min, Math.round(v)));
        };
        pack.average = mean;
        pack.segments = within(count);
        pack.captures = within(records);
        pack.positions = within(positions);
        pack.samples = within(samples);
        pack.holdoff_ms = value(holdoff);
        pack.circular = round.checked;
        save("Sequence", pack);
    }
    const segmentsBox = h("div", {}, countField, h("label", { class: "check" }, round, h("span", { textContent: t("Go round until Stop") })));
    const averageBox = h("div", {}, field(t("Captures summed"), records), field(t("Positions"), positions));

    async function acquire(): Promise<void> {
        const sequences = device().sequences;
        if (!sequences) return;
        const common = { samples: value(samples), holdoff_s: (value(holdoff) ?? 0) / 1000 };
        const want: SequenceWant = mean ? { ...common, average: value(records) ?? 16, positions: value(positions) ?? 1 }
            : { ...common, segments: value(count) ?? 16, circular: round.checked };
        clear();
        try { await sequences.acquire(want); }
        catch (e) { fail(e); }
    }
    const take = key("record", t("Acquire"), () => void acquire(), t("Acquire"));
    const stop = key("stop", t("Stop"), () => device().sequences?.stop(), t("Stop"));
    const waiting = h("span", { textContent: t("Wait") });

    // ---- what is held: one record at a time

    let captures: readonly Segment[] = [], at = 0;
    let wanted: number | undefined, reading = false; // a slider outruns the line: only the last place is read
    async function go(place: number): Promise<void> {
        at = Math.min(captures.length - 1, Math.max(0, place));
        say();
        wanted = at;
        if (reading) return;
        reading = true;
        try {
            while (wanted !== undefined) {
                const capture = captures[wanted];
                wanted = undefined;
                if (!capture) continue;
                clear();
                await device().sequences?.show(capture.number);
            }
        } catch (e) { fail(e); }
        reading = false;
    }
    const slider = named(h("input", { type: "range", min: "0", step: "1", oninput: () => void go(+slider.value) }), t("Segments"));
    slider.style.flex = "1";
    const previous = key("prev", t("Previous frame"), () => void go(at - 1));
    const next = key("next", t("Next frame"), () => void go(at + 1));
    const told = h("p", { class: "note" });
    const held = h("div", {}, h("div", { class: "keys" }, previous, slider, next), told);
    function say(): void {
        const capture = captures[at];
        if (!capture) return;
        slider.value = String(at);
        previous.disabled = at === 0;
        next.disabled = at === captures.length - 1;
        told.textContent = [`${at + 1} / ${captures.length}`,
            ...capture.seconds === undefined ? [] : [`+${si(capture.seconds, "s")}`],
            ...capture.triggered === undefined ? [] : [t(capture.triggered ? "Trig'd" : "Not triggered")]].join(" · ");
    }

    const el = h("div", { hidden: true }, h("h4", {}, t("Segments and averaging")), kind.el, segmentsBox, averageBox,
        field(t("Record length"), samples), field(t("Holdoff"), holdoff, "ms"),
        h("div", { class: "keys" }, take, stop, waiting), held);

    function refresh(): void {
        const now = device(), sequences = now.sequences;
        el.hidden = !sequences;
        if (!sequences) return;
        kind.show(mean ? 1 : 0);
        segmentsBox.hidden = mean;
        averageBox.hidden = !mean;
        const fits = sequences.most(value(samples));
        most.textContent = fits === undefined ? "" : `≤ ${fits}`;
        samples.placeholder = now.record ? String(now.record.length) : "";
        take.disabled = sequences.taking || !now.connected;
        stop.disabled = !sequences.taking;
        waiting.hidden = !sequences.taking;
        if (captures !== sequences.captures) { captures = sequences.captures; at = 0; }
        held.hidden = !captures.length;
        slider.max = String(captures.length - 1);
        say();
    }
    refresh();
    return { el, refresh };
}
