// The colour of the beam of an analog input. Whatever draws an input takes its pen --a<n> ( seriesPen in screen.ts ): by
// itself one of the eight pens --d0 … --d7, or the colour the user chose for it, kept in this browser for this
// instrument ( KeptBeams ). The pens stand in a style element, which a window of the browser takes with the other styles
// of the page ( zoom.ts ).

import Uint32List from "../../common/typescript/protocol/Viewer/lib/collections/Uint32List";
import { INPUTS, profile } from "../core/panel.ts";
import { fresh, load, save } from "../core/kept.ts";
import { h, named, t } from "./ui";

/** The colours offered, pens of style.css: apart from each other on the dark screen, and from what other colours mean
    there - the math trace, the trigger, the cursor lines, the reference. */
const OFFERED = [
    ["--d0", "Yellow"], ["--d1", "Cyan"], ["--d3", "Green"], ["--d2", "Pink"], ["--beam-blue", "Blue"], ["--d7", "White"],
] as const;

export const beamPen = (input: number): string => `--a${input}`;
/** The pen an input has by itself: a lasting one for every input, A1 - the first one - yellow. */
const ownPen = (input: number): string => `--d${(input + 7) % 8}`;

const INSTRUMENT = profile.instrument.INSTRUMENT;
/** By input, 0xRRGGBB; 0 - the colour it has by itself. */
const chosen = new Array<number>(INPUTS).fill(0);

const style = h("style", { id: "beams" });
const written = (rgb: number): string => `#${rgb.toString(16).padStart(6, "0")}`;
const colourOf = (pen: string): number => parseInt(getComputedStyle(document.documentElement).getPropertyValue(pen).trim().slice(1), 16);

function write(): void {
    style.textContent = `:root{${chosen.map((rgb, i) => `${beamPen(i)}:${rgb ? written(rgb) : `var(${ownPen(i)})`}`).join(";")}}`;
}

const kept = load("Beams", INSTRUMENT)?.colors;
kept?.array().subarray(0, Math.min(kept.size, INPUTS)).forEach((rgb, i) => chosen[i] = rgb & 0xFF_FFFF);
write();
document.head.append(style);

function choose(input: number, rgb: number): void {
    chosen[input] = rgb === colourOf(ownPen(input)) ? 0 : rgb;
    write();
    const pack = fresh("Beams");
    pack.instrument = INSTRUMENT;
    pack.colors = Uint32List.RW.from(chosen.slice(0, chosen.findLastIndex(c => c) + 1));
    save("Beams", pack);
}

/** The swatches of the input the knobs are on: the colours offered and, where its own is none of them, its own before
    them. `changed` - another colour was chosen. */
export function beamControl(input: () => number, changed: () => void): { el: HTMLElement; show(): void } {
    const dots = h("div", { class: "dots" });
    const el = h("div", { class: "beam-colors" }, h("span", { textContent: t("Beam color") }), dots);
    let listed: number | undefined; // the input the dots are of
    let swatches: { b: HTMLButtonElement; rgb: number }[] = [];
    function show(): void {
        const of = input();
        if (of !== listed) {
            listed = of;
            const own = colourOf(ownPen(of));
            const offered: { rgb: number; name: string }[] = OFFERED.map(([pen, name]) => ({ rgb: colourOf(pen), name }));
            if (!offered.some(o => o.rgb === own)) offered.unshift({ rgb: own, name: "Default color" });
            swatches = offered.map(({ rgb, name }) => {
                const b = named(h("button", { type: "button", onclick: () => { choose(of, rgb); show(); changed(); } }), t(name));
                b.style.setProperty("--swatch", written(rgb));
                return { b, rgb };
            });
            dots.replaceChildren(...swatches.map(s => s.b));
        }
        const now = chosen[of] || colourOf(ownPen(of));
        for (const { b, rgb } of swatches) {
            b.classList.toggle("on", rgb === now);
            b.setAttribute("aria-pressed", String(rgb === now));
        }
    }
    return { el, show };
}
