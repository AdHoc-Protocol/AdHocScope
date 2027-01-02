// What the page says aloud: the signal on the probe and single readings. The words, the units and the grammar of a
// language are in lang/voice/*.ts; here is how an answer is put together. Pure.
// Nothing said may hold a phrase of a command: the microphone hears the speaker ( test/lang.test.mjs ).

import type { Identity } from "./signal.ts";
import type { Setting } from "./line.ts";
import type { Unit } from "../lang/commands.ts";
import { VOICE, type Lang } from "../lang/index.ts";

const rounded = (x: number, digits: number) => Number(x.toPrecision(digits));
const number = (x: number, lang: Lang) => VOICE[lang].decimal === "." ? String(x) : String(x).split(".").join(",");

function amount(x: number, unit: Unit, lang: Lang): string {
    const said = VOICE[lang], forms = said.units[unit];
    if (unit === "percent" && said.percent) return said.percent(x);
    if (said.glued) return `${x}${forms[0]}`;
    return `${number(x, lang)} ${said.form ? said.form(x, forms) : forms.length > 1 && x !== 1 ? forms[1] : forms[0]}`;
}

export const volt = (v: number, lang: Lang): string => Math.abs(v) >= 0.95 ? amount(Math.round(v * 10) / 10, "V", lang)
    : Math.abs(v) < 0.005 ? amount(0, "V", lang) : amount(Math.round(v * 100) * 10, "mV", lang);

export function hertz(f: number, lang: Lang): string {
    const x = rounded(f, 3);
    return x >= 1e6 ? amount(rounded(x / 1e6, 3), "MHz", lang) : x >= 1e3 ? amount(rounded(x / 1e3, 3), "kHz", lang) : amount(x, "Hz", lang);
}

export const share = (x: number, lang: Lang): string => amount(Math.round(x * 100), "percent", lang);

export function seconds(s: number, lang: Lang): string {
    return s >= 1 ? amount(rounded(s, 3), "s", lang) : s >= 1e-3 ? amount(rounded(s * 1e3, 3), "ms", lang) : amount(rounded(s * 1e6, 3), "us", lang);
}

/** "from - to" in volts, the unit once. */
function range(low: number, high: number, lang: Lang): string {
    const a = Math.round(low * 10) / 10, b = Math.round(high * 10) / 10;
    return VOICE[lang].range(number(a, lang), number(b, lang), b);
}

/** A reading was asked for and there is none. */
export const nothing = (lang: Lang): string => VOICE[lang].nothing;

/** What the probe mode says when it starts. */
export const invitation = (lang: Lang): string => VOICE[lang].words.touch;

/** The answer as it is said aloud, short. */
export function spoken(id: Identity, setting: Setting | undefined, lang: Lang): string {
    const word = VOICE[lang].words, times = id.hz ? [hertz(id.hz, lang)] : [];
    // a level that starts near zero is told by its top alone
    const span = Math.abs(id.low) <= Math.max(0.2, 0.12 * Math.abs(id.high)) ? volt(id.high, lang) : range(id.low, id.high, lang);
    const say = (...rest: string[]) => [word[id.kind], ...rest].join(VOICE[lang].comma);
    const swing = () => `${word.swing} ${volt(id.high - id.low, lang)}`;
    if (id.logic) switch (id.kind) { // no volts of a digital line
        case "steady": case "onewire": case "nec": case "digital": case "irregular": return say();
        case "uart": return say(...(setting ? [amount(rounded(setting.baud, setting.baud >= 1000 ? 4 : 3), "Bd", lang)] : []), ...(setting?.invert ? [word.inverted] : []));
        case "servo": return say(seconds(id.pulse!, lang));
        case "pwm": return say(...times, `${word.duty} ${share(id.duty!, lang)}`);
        default: return say(...times);
    }
    switch (id.kind) {
        case "steady": return say(volt(id.level, lang), ...(id.high - id.low >= 0.1 ? [`${word.ripple} ${volt(id.high - id.low, lang)}`] : []));
        case "uart": return say(...(setting ? [amount(rounded(setting.baud, setting.baud >= 1000 ? 4 : 3), "Bd", lang)] : []), ...(setting?.invert ? [word.inverted] : []), span);
        case "onewire": case "nec": return say();
        case "square": return say(...times, span);
        case "pwm": return say(...times, `${word.duty} ${share(id.duty!, lang)}`, span);
        case "servo": return say(seconds(id.pulse!, lang));
        case "digital": return say(span);
        case "sine": case "triangle": case "sawtooth": case "wave": return say(...times, swing());
        case "irregular": return say(swing());
    }
}
