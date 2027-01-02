// What the page says aloud: what was found and single readings. The words and the units of a language are in
// lang/voice/*.ts; here is how an answer is put together. Pure.
// Nothing said may hold a phrase of a command: the microphone hears the speaker ( ../check.mjs ).

import type { Found } from "../core/semi.ts";
import { figures, type Quantity } from "../core/format.ts";
import { UI, VOICE, type Lang } from "./lang/index.ts";
import type { Unit } from "./lang/commands.ts";
import { Writer } from "./text.ts";

export function amount(x: number, unit: Unit, lang: Lang): string {
    const voice = VOICE[lang], forms = voice.units[unit];
    if (unit === "percent" && voice.percent) return voice.percent(x);
    if (voice.glued) return `${x}${forms[0]}`;
    const number = voice.decimal === "." ? String(x) : String(x).split(".").join(",");
    return `${number} ${voice.form ? voice.form(x, forms) : forms.length > 1 && x !== 1 ? forms[1] : forms[0]}`;
}

/** A value of the tester, said, with the figures of the screen, so both round it the same way: "< 0.05 Ω" → "below
    0.05 ohms". "" - the voice has no such unit, or there is no number. */
export function quantity(v: Quantity, lang: Lang): string {
    const [x, prefix] = figures(v), unit = prefix + v.unit, n = Number(x);
    if (!Object.hasOwn(VOICE[lang].units, unit) || !Number.isFinite(n)) return "";
    return (v.is === "below" ? VOICE[lang].words.below + " " : "") + amount(n, unit as Unit, lang);
}

/** The kinds whose pins are told: which lead is which is what was asked. */
const PINNED = new Set(["capacitor", "diode", "bjt", "mosfet", "jfet", "thyristor", "triac", "potentiometer"]);

/** What identify() found, short. */
export function answer(found: readonly Found[], lang: Lang): string {
    const voice = VOICE[lang], tx = new Writer(lang, UI[lang]);
    return found.map(f => {
        if (f.kind === "none") return voice.words.none;
        const parts = [tx.title(f)];
        const first = f.items[0]?.value.of, main = typeof first === "object" ? first : undefined;
        if (f.kind === "bjt") {
            if (main && Number.isFinite(main.x)) parts.push(`${voice.words.gain} ${Math.round(main.x)}`);
        } else if (f.kind !== "jfet" && main) {
            const value = quantity(main, lang);
            if (value) parts.push(value);
        }
        if (PINNED.has(f.kind)) for (const pin of f.pins) parts.push(`${tx.role(pin.role)} TP${pin.probe + 1}`);
        return parts.join(voice.comma);
    }).join(". ");
}
