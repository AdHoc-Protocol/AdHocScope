// Messages of a line shown as a dump: the numbers on the left, the letters on the right, a row of eight bytes. A time
// is written only where a pause lies between two messages.

import { h } from "./ui";
import { moment } from "./when";

export const PAUSE_MS = 2000; // a longer silence between two messages is worth telling
const ROW = 8;
const KEPT = 1500; // rows and times: at 9600 Bd without a pause the last dozen seconds

const printable = (b: number) => b >= 0x20 && b < 0x7F ? String.fromCharCode(b) : b === 0x0A ? "↵" : "·";
const hex = (b: number) => b.toString(16).toUpperCase().padStart(2, "0");

/** The two columns of a message: its bytes as numbers and as letters, the damaged ones marked. */
export function columns(bytes: readonly number[], bad: readonly boolean[]): [HTMLElement, HTMLElement] {
    const numbers = h("span", { class: "hex" }), letters = h("span", { class: "chars" });
    for (let i = 0; i < bytes.length; i++) {
        if (i && !(i % ROW)) { numbers.append("\n"); letters.append("\n"); }
        const number = hex(bytes[i]) + (i % ROW === ROW - 1 || i === bytes.length - 1 ? "" : " "), letter = printable(bytes[i]);
        numbers.append(bad[i] ? h("em", { textContent: number }) : number);
        letters.append(bad[i] ? h("em", { textContent: letter }) : letter);
    }
    return [numbers, letters];
}

/** "12:21:30", with the length of the silence before it. */
export function stamp(at: number, before: number | undefined): (Node | string)[] {
    const clock = moment(at);
    if (before === undefined) return [clock];
    const quiet = (at - before) / 1000;
    return [clock, ` · +${quiet < 120 ? `${quiet.toFixed(quiet < 10 ? 1 : 0)} s` : `${Math.round(quiet / 60)} min`}`];
}

interface Last { key: string; count: number; at: number; counter: HTMLElement }

export class Dump {
    readonly el = h("div", { class: "dump" });
    private last: Last | undefined;
    private row: { numbers: HTMLElement; letters: HTMLElement; count: number } | undefined; // bytes that run on go here

    clear(): void {
        this.last = this.row = undefined;
        this.el.replaceChildren();
    }

    quietFor(at: number): number { return this.last ? at - this.last.at : 0; }

    /** Traffic is seen on the line: it is not silent, whether or not there is a new message to write. */
    busy(at: number): void {
        if (this.last) this.last.at = at;
    }

    /** counted: every message there was comes here ( caught off the stream ), so repeats are worth counting. */
    add(bytes: readonly number[], bad: readonly boolean[], at: number, counted: boolean): void {
        this.put(`${bytes.join(",")}/${bad.join(",")}`, at, counted, () => columns(bytes, bad));
    }

    /** What is not bytes: a reset, a remote's address and command. */
    line(text: string, at: number): void {
        this.put(text, at, false, () => [h("span", { class: "whole", textContent: text })]);
    }

    /**
     * Bytes of a line that does not pause, or of a message longer than a capture: they run on in rows of eight, a new row
     * after a pause. gaps[i]: a pause lies before byte i.
     */
    flow(bytes: readonly number[], bad: readonly boolean[], gaps: readonly boolean[], at: number): void {
        const bottom = this.atBottom();
        if (!this.last || at - this.last.at >= PAUSE_MS) {
            this.el.append(h("small", {}, ...stamp(at, this.last?.at)));
            this.row = undefined;
        }
        for (let i = 0; i < bytes.length; i++) {
            let row = this.row;
            if (!row || row.count === ROW || gaps[i]) {
                row = this.row = { numbers: h("span", { class: "hex" }), letters: h("span", { class: "chars" }), count: 0 };
                this.el.append(h("div", {}, row.numbers, row.letters, h("i")));
            }
            const number = (row.count++ ? " " : "") + hex(bytes[i]), letter = printable(bytes[i]);
            row.numbers.append(bad[i] ? h("em", { textContent: number }) : number);
            row.letters.append(bad[i] ? h("em", { textContent: letter }) : letter);
        }
        this.last = { key: "", count: 1, at, counter: h("i") };
        this.trim(bottom);
    }

    private atBottom(): boolean { // a reader higher up stays there
        return this.el.scrollHeight - this.el.scrollTop - this.el.clientHeight < 24;
    }

    private trim(bottom: boolean): void {
        while (this.el.children.length > KEPT) this.el.firstChild!.remove();
        if (bottom) this.el.scrollTop = this.el.scrollHeight;
    }

    private put(key: string, at: number, counted: boolean, cells: () => HTMLElement[]): void {
        const last = this.last, near = last !== undefined && at - last.at < PAUSE_MS;
        if (near && last.key === key) {
            last.at = at;
            if (counted) last.counter.textContent = `×${++last.count}`;
            return;
        }
        const bottom = this.atBottom();
        this.row = undefined;
        if (!near) this.el.append(h("small", {}, ...stamp(at, last?.at)));
        const counter = h("i");
        this.el.append(h("div", {}, ...cells(), counter));
        this.last = { key, count: 1, at, counter };
        this.trim(bottom);
    }
}
