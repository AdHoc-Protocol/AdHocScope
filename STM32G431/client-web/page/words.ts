// The words caught off the line: the trace of the chosen one with its bytes under it, and the list of all of them.

import { Word } from "./decode";
import { Dump, PAUSE_MS, columns, stamp } from "./dump";
import { css } from "./screen";
import { h, t } from "./ui";

const KEPT_WORDS = 500;
const BYTE_PX = 56; // a byte of a long word is never narrower: it scrolls

export interface Heard {
    first: number;       // when it was heard first, and last
    at: number;
    bytes: number[];
    bad: boolean[];      // the bytes with a framing or parity error
    words: Word[];       // the bytes, from/to in samples of `volts`
    volts: Float64Array; // the trace of the whole word
    seconds: number;     // its length
    cut: boolean;
    count: number;       // the same bytes in a row
}

export class WordsView {
    private readonly canvas = h("canvas");
    private readonly scroll = h("div", { class: "word-trace" }, this.canvas);
    private readonly list = h("div", { class: "word-list" });
    private readonly head = h("p", { class: "note" });
    private heard: Heard[] = []; // the newest first
    private chosen: Heard | undefined; // undefined: the newest one is shown
    private waiting = false;
    private readonly run = new Dump(); // a line that does not pause

    readonly el = h("div", { class: "words" }, this.head, this.scroll, this.list, this.run.el);

    constructor() {
        new ResizeObserver(() => this.paint()).observe(this.scroll);
    }

    status(text: string): void { this.head.textContent = text; }

    clear(): void {
        this.heard = [];
        this.chosen = undefined;
        this.run.clear();
        this.el.classList.remove("running");
        this.paint();
    }

    /** A piece of a line that does not pause: its bytes run on. The panel is theirs, the trace is on the screen above. */
    flow(bytes: readonly number[], bad: readonly boolean[], gaps: readonly boolean[], at: number): void {
        this.el.classList.add("running");
        this.run.flow(bytes, bad, gaps, at);
    }

    add(word: Heard): void {
        this.el.classList.remove("running");
        const last = this.heard[0];
        if (last && word.at - last.at < PAUSE_MS && last.cut === word.cut && `${last.bytes}/${last.bad}` === `${word.bytes}/${word.bad}`) { // a repeating sender: one line, counted
            last.count++;
            last.at = word.at;
            last.volts = word.volts;
            last.words = word.words;
            last.seconds = word.seconds;
        } else {
            this.heard.unshift(word);
            if (this.heard.length > KEPT_WORDS) this.heard.pop();
        }
        if (this.waiting) return; // words may come faster than the screen is drawn
        this.waiting = true;
        requestAnimationFrame(() => { this.waiting = false; this.paint(); });
    }

    private paint(): void {
        const rows = this.heard.map((w, i) => {
            const row = this.list.children[i] as HTMLButtonElement | undefined ?? h("button", { type: "button" });
            const older = this.heard[i + 1], counter = h("i", { textContent: `${w.count > 1 ? `×${w.count}` : ""}${w.cut ? " …" : ""}` });
            // the time only where a silence lies before it
            const time = !older || w.first - older.at >= PAUSE_MS ? [h("small", { textContent: stamp(w.first, older?.at) })] : [];
            const cells = columns(w.bytes, w.bad), shown = `${time.length ? time[0].textContent : ""}|${cells[0].textContent}|${counter.textContent}`;
            if (row.dataset.shown !== shown) {
                row.dataset.shown = shown;
                row.replaceChildren(...time, ...cells, counter);
            }
            row.classList.toggle("on", w === (this.chosen ?? this.heard[0]));
            row.onclick = () => { this.chosen = i ? w : undefined; this.paint(); };
            return row;
        });
        // rows that stay are not taken out: a finger on one must still be on it when it is lifted
        while (this.list.children.length > rows.length) this.list.lastChild!.remove();
        for (const row of rows.slice(this.list.children.length)) this.list.append(row);
        this.draw(this.chosen ?? this.heard[0]);
    }

    private draw(word: Heard | undefined): void {
        const host = this.scroll.clientWidth, height = this.scroll.clientHeight;
        if (!host || !height) return;
        const width = Math.min(16000, Math.max(host, (word?.words.length ?? 0) * BYTE_PX)), ratio = devicePixelRatio || 1;
        this.canvas.width = width * ratio;
        this.canvas.height = height * ratio;
        this.canvas.style.width = `${width}px`;
        this.canvas.style.height = `${height}px`;
        const g = this.canvas.getContext("2d")!;
        g.scale(ratio, ratio);
        if (!word) return;
        const { volts, words } = word, x = (i: number) => i / volts.length * width;
        let lo = Infinity, hi = -Infinity;
        for (const v of volts) { if (v < lo) lo = v; if (v > hi) hi = v; }
        const top = 4, bottom = height - 22, y = (v: number) => bottom - (v - lo) / (hi - lo || 1) * (bottom - top);
        g.strokeStyle = css("--trace");
        g.lineWidth = 1.5;
        g.beginPath();
        // the lowest and the highest sample of each pixel: a short pulse is never dropped
        for (let px = 0, i = 0; px < width && i < volts.length; px++) {
            const end = Math.min(volts.length, Math.max(i + 1, Math.round((px + 1) / width * volts.length)));
            let a = volts[i], b = volts[i];
            for (; i < end; i++) { if (volts[i] < a) a = volts[i]; if (volts[i] > b) b = volts[i]; }
            if (!px) g.moveTo(px, y(a));
            g.lineTo(px, y(a));
            if (b !== a) g.lineTo(px, y(b));
        }
        g.stroke();
        g.font = "700 11px ui-monospace, monospace";
        g.textAlign = "center";
        g.textBaseline = "middle";
        for (const w of words) {
            const left = x(w.from), wide = Math.max(2, x(w.to) - left - 1);
            g.fillStyle = css(w.bad ? "--bad" : "--cursor");
            g.fillRect(left, height - 18, wide, 16);
            const text = [w.text, w.short ?? ""].find(s => g.measureText(s).width + 2 <= wide);
            g.fillStyle = "#000";
            if (text) g.fillText(text, left + wide / 2, height - 10);
        }
        g.fillStyle = css("--scale");
        g.textAlign = "right"; // under the quiet that ends a word
        g.fillText(`${(word.seconds * 1000).toFixed(word.seconds < 0.1 ? 2 : 0)} ${t("ms")}`, width - 4, height - 10);
    }
}
