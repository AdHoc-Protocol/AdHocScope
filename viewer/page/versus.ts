// The two records side by side: the reference over what is on the probe now, run against run, what differs lit in both.
// A pulse is drawn as wide as it lasts, between the narrowest that can be seen and the widest that keeps the rest in
// sight; so a silence of a second does not push everything away, and its length is written on it.

import { bare } from "../core/marks.ts";
import { fixed } from "./fixed.ts";
import { Diff, Shape } from "./compare.ts";
import { css } from "./screen";
import { h, si, t } from "./ui";

const NARROW = 6, WIDE = 120; // px of a run
const LABELLED = 36;          // and of a run whose length is written on it, where the two differ
const LEAD = 24;
const LISTED = 200;

interface Run { x: number; w: number; high: boolean; seconds: number; label: boolean }
interface Span { x: number; w: number; at: number } // where they differ, and when from the first edge

const count = (s: Shape) => s.times.length;
const lasts = (s: Shape, i: number) => (i + 1 < count(s) ? s.times[i + 1] : s.seconds) - s.times[i];
const level = (s: Shape, i: number) => s.first !== (i % 2 === 1);
const time = (s: number) => si(s, "s", 2);
const some = (s: Shape, from: number, to: number) => {
    const n = to - from, shown = Array.from({ length: Math.min(4, n) }, (_, k) => time(lasts(s, from + k))).join(", ");
    return n > 4 ? `${shown} … ( ${n} )` : shown || "—";
};

export class CompareView {
    summary = "";
    private readonly head = h("p", { class: "note" });
    private readonly spacer = h("i");
    private readonly canvas = h("canvas");
    private readonly scroll = h("div", { class: "compare-trace" }, this.spacer, this.canvas);
    private readonly list = h("div", { class: "compare-list" });
    readonly el = h("div", { class: "compare" }, this.head, this.scroll, this.list);
    private rows: { name: string; shape: Shape; runs: Run[] }[] = [];
    private spans: Span[] = [];
    private width = 0;

    constructor() {
        new ResizeObserver(() => this.draw()).observe(this.scroll);
        this.scroll.onscroll = () => this.draw();
    }

    show(name: string, reference: Shape, here?: Shape, diff?: Diff): void {
        this.layout(name, reference, here, diff);
        this.describe(reference, here, diff);
        this.head.textContent = this.summary;
        this.spacer.style.width = `${this.width}px`;
        this.scroll.scrollLeft = this.spans.length ? Math.max(0, this.spans[0].x - 60) : 0;
        this.draw();
    }

    /** Places the runs: those that agree in one column, those that do not side by side in a span of their own. */
    private layout(name: string, reference: Shape, here: Shape | undefined, diff: Diff | undefined): void {
        const widths = Array.from({ length: Math.max(0, count(reference) - 1) }, (_, i) => lasts(reference, i)).sort((a, b) => a - b);
        const short = widths[Math.floor(widths.length / 10)] ?? reference.seconds / 20;
        const px = 10 / Math.max(short, 1e-6);
        const size = (seconds: number, least = NARROW) => Math.min(WIDE, Math.max(least, seconds * px));
        const top: Run[] = [], bottom: Run[] = [];
        this.rows = [{ name: `${t("Known good")} · ${name}`, shape: reference, runs: top }];
        if (here) this.rows.push({ name: t("Here"), shape: here, runs: bottom });
        this.spans = [];
        let x = LEAD;
        const run = (s: Shape, i: number, at: number, w: number, label: boolean): Run =>
            ({ x: at, w, high: level(s, i), seconds: lasts(s, i), label: label || w >= WIDE });
        /** Runs of one record after another, from `at`; answers where they end. */
        const along = (s: Shape, out: Run[], from: number, to: number, at: number, least: number, label: boolean) => {
            for (let i = from; i < to; i++) {
                const w = size(lasts(s, i), least);
                out.push(run(s, i, at, w, label));
                at += w;
            }
            return at;
        };
        if (!here || !diff) {
            x = along(reference, top, 0, count(reference), x, NARROW, false);
        } else {
            let i = 0, j = along(reference, top, 0, diff.refStart, x, NARROW, false) && diff.refStart;
            if (top.length) x = top[top.length - 1].x + top[top.length - 1].w;
            const pairs = (to: number) => {
                for (; j < to && i < count(here); i++, j++) {
                    const w = Math.max(size(lasts(reference, j)), size(lasts(here, i)));
                    top.push(run(reference, j, x, w, false));
                    bottom.push(run(here, i, x, w, false));
                    x += w;
                }
            };
            const apart = (refTo: number, liveTo: number, lit: boolean) => {
                if (j >= refTo && i >= liveTo) return;
                const a = along(reference, top, j, refTo, x, lit ? LABELLED : NARROW, lit);
                const b = along(here, bottom, i, liveTo, x, lit ? LABELLED : NARROW, lit);
                const w = Math.max(a, b) - x;
                if (lit) this.spans.push({ x, w, at: j < count(reference) ? reference.times[j] : here.times[i] });
                x += w;
                j = refTo; i = liveTo;
            };
            for (const r of diff.regions) {
                pairs(r.refFrom);
                apart(r.refTo, r.liveTo, true);
            }
            pairs(diff.refEnd);
            apart(count(reference), count(here), diff.tailRef > 0 || diff.tailLive > 0);
        }
        this.width = Math.max(...this.rows.map(r => r.runs.length ? r.runs[r.runs.length - 1].x + r.runs[r.runs.length - 1].w : LEAD), 0) + LEAD;
    }

    private describe(reference: Shape, here: Shape | undefined, diff: Diff | undefined): void {
        const m = count(reference);
        const volts = (s: Shape) => m || count(s) ? `${bare(fixed(s.low, 2))} … ${bare(fixed(s.high, 2))}` : `${bare(fixed(s.high, 2))}`;
        this.list.replaceChildren();
        if (!here || !diff) {
            this.summary = m
                ? `${t("Recorded")}: ${m} ${t("edges")} · ${time(reference.seconds)} · ${volts(reference)}`
                : `${t("No edges: a level of")} ${bare(fixed(reference.high, 2))}`;
            return;
        }
        const items: [string, number?][] = []; // what to say, and the span it is about
        if (!m && count(here)) items.push([t("The reference does not change, this one does")]);
        else if (m && !count(here)) items.push([t("No pulses here at all")]);
        else diff.regions.forEach((r, k) => items.push([
            `${t("at")} ${time(this.spans[k].at)}: ${t("known good")} ${some(reference, r.refFrom, r.refTo)} → ${t("here")} ${some(here, r.liveFrom, r.liveTo)}`, k]));
        const last = this.spans.length - 1;
        if (diff.tailRef && count(here)) items.push([`${t("after")} ${time(reference.times[diff.refEnd])} ${t("this one is silent, the reference has more edges")}: ${diff.tailRef}`, last]);
        if (diff.tailLive && m) items.push([`${t("after")} ${time(here.times[diff.liveEnd])} ${t("this one goes on, the reference does not, edges")}: ${diff.tailLive}`, last]);
        const found = items.length + (diff.low ? 1 : 0) + (diff.high ? 1 : 0);
        if (diff.high) items.unshift([`${t("The level of a one")}: ${bare(fixed(here.high, 2))} ${t("instead of")} ${bare(fixed(reference.high, 2))}`]);
        if (diff.low) items.unshift([`${t("The level of a zero")}: ${bare(fixed(here.low, 2))} ${t("instead of")} ${bare(fixed(reference.low, 2))}`]);
        if (Math.abs(diff.speed) > 0.02) items.push([`${t(diff.speed > 0 ? "The pulses are longer by" : "The pulses are shorter by")} ${Math.abs(diff.speed * 100).toFixed(1)} %`]);
        this.summary = diff.same
            ? `${t("No differences")}: ${m ? `${m} ${t("edges")}` : volts(here)}`
            : `${t("Differences")}: ${found}`;
        this.list.append(...items.slice(0, LISTED).map(([text, span], n) => h("button", {
            type: "button", textContent: `${n + 1} · ${text}`,
            onclick: () => { if (span !== undefined && this.spans[span]) this.scroll.scrollLeft = Math.max(0, this.spans[span].x - 60); },
        })));
    }

    /** Draws what is in sight: the records may be far longer than any canvas. */
    private draw(): void {
        const width = this.scroll.clientWidth, height = this.scroll.clientHeight - 2;
        if (!width || height <= 0 || !this.rows.length) return;
        const left = this.scroll.scrollLeft, ratio = devicePixelRatio || 1;
        this.canvas.width = width * ratio;
        this.canvas.height = height * ratio;
        this.canvas.style.width = `${width}px`;
        this.canvas.style.height = `${height}px`;
        this.canvas.style.left = `${left}px`;
        const g = this.canvas.getContext("2d")!;
        g.scale(ratio, ratio);

        g.globalAlpha = 0.28;
        g.fillStyle = css("--bad");
        for (const s of this.spans) if (s.x + s.w >= left && s.x <= left + width) g.fillRect(s.x - left, 0, Math.max(2, s.w), height);
        g.globalAlpha = 1;

        // one voltage scale for both: a weak level is seen lower
        const low = Math.min(0, ...this.rows.map(r => r.shape.low)), high = Math.max(0.5, ...this.rows.map(r => r.shape.high));
        const each = height / this.rows.length;
        g.font = "700 11px ui-monospace, monospace";
        g.textBaseline = "alphabetic";
        this.rows.forEach((row, n) => {
            const top = n * each + 18, bottom = (n + 1) * each - 16;
            const y = (volt: number) => bottom - (volt - low) / (high - low) * (bottom - top);
            const s = row.shape, of = (one: boolean) => y(one ? s.high : s.low);
            g.strokeStyle = css(n ? "--trace" : "--reference");
            g.lineWidth = 1.5;
            g.beginPath();
            const runs = row.runs;
            if (!runs.length) { g.moveTo(0, of(true)); g.lineTo(width, of(true)); }
            else {
                g.moveTo(-left, of(!runs[0].high));
                g.lineTo(runs[0].x - left, of(!runs[0].high));
                let i = 0;
                while (i < runs.length - 1 && runs[i].x + runs[i].w < left) i++;
                if (i) g.moveTo(runs[i].x - left, of(runs[i].high));
                for (; i < runs.length && runs[i].x <= left + width; i++) {
                    g.lineTo(runs[i].x - left, of(runs[i].high));
                    g.lineTo(runs[i].x + runs[i].w - left, of(runs[i].high));
                }
            }
            g.stroke();
            g.fillStyle = css("--scale");
            g.textAlign = "center";
            let free = 0; // a label is written where the one before it has left room
            for (const r of runs) {
                if (!r.label || r.x + r.w < left || r.x > left + width) continue;
                const text = time(r.seconds), wide = g.measureText(text).width, from = r.x + r.w / 2 - left - wide / 2;
                if (from < free) continue;
                g.fillText(text, from + wide / 2, bottom + 12);
                free = from + wide + 6;
            }
            g.textAlign = "left";
            g.fillText(`${row.name} · ${bare(fixed(s.low, 1))} … ${bare(fixed(s.high, 1))}`, 6, n * each + 12);
        });
    }
}
