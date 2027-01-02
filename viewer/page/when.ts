// Dates and times as the page writes them: how the browser does, or as chosen here.

import { carried, h } from "./ui";
import { change, load } from "../core/kept.ts";

export const DATES = ["ymd", "dmy.", "dmy/", "mdy/"] as const, HOURS = ["24", "12"] as const;
export type DateForm = typeof DATES[number] | "";
export type HourForm = typeof HOURS[number] | "";

const of = <T extends string>(forms: readonly T[], value: string | undefined): T | "" => forms.find(f => f === value) ?? "";
// kept as the enum of the protocol: 0 - as the browser writes it, else the place in DATES or HOURS and one
const was = load("Page");
let date: DateForm = was?.date_hasValue ? DATES[was.date - 1] ?? "" : of(DATES, carried(2)),
    hours: HourForm = was?.hours_hasValue ? HOURS[was.hours - 1] ?? "" : of(HOURS, carried(3));

const two = (v: number) => v < 10 ? `0${v}` : `${v}`;

/** `ms` since 1970 as a day of the local zone; `form` "" - as the browser writes it. */
export function dateText(ms: number, form: DateForm = date): string {
    const at = new Date(ms);
    if (!form) return at.toLocaleDateString();
    const y = `${at.getFullYear()}`, m = two(at.getMonth() + 1), d = two(at.getDate());
    return form === "ymd" ? `${y}-${m}-${d}` : form === "dmy." ? `${d}.${m}.${y}` : form === "dmy/" ? `${d}/${m}/${y}` : `${m}/${d}/${y}`;
}

export function timeText(ms: number, form: HourForm = hours): string {
    const at = new Date(ms);
    if (!form) return at.toLocaleTimeString();
    const h = at.getHours(), rest = `:${two(at.getMinutes())}:${two(at.getSeconds())}`;
    return form === "24" ? two(h) + rest : `${h % 12 || 12}${rest} ${h < 12 ? "AM" : "PM"}`;
}

export const dateTimeText = (ms: number): string => !date && !hours ? new Date(ms).toLocaleString() : `${dateText(ms)} ${timeText(ms)}`;

/** A moment on the page: written again when the form is changed. `dated`: with its day. */
export function moment(ms: number, dated = false): HTMLSpanElement {
    const span = h("span", { textContent: dated ? dateTimeText(ms) : timeText(ms) });
    span.dataset.at = `${ms}`;
    if (dated) span.dataset.dated = "";
    return span;
}

function rewrite(): void {
    for (const span of document.querySelectorAll<HTMLElement>("[data-at]"))
        span.textContent = "dated" in span.dataset ? dateTimeText(+span.dataset.at!) : timeText(+span.dataset.at!);
}

export const chosenDate = () => date, chosenHours = () => hours;

export function chooseDate(value: string): void {
    date = of(DATES, value);
    change("Page", "", page => page.date = date ? DATES.indexOf(date) + 1 : 0);
    rewrite();
}

export function chooseHours(value: string): void {
    hours = of(HOURS, value);
    change("Page", "", page => page.hours = hours ? HOURS.indexOf(hours) + 1 : 0);
    rewrite();
}
