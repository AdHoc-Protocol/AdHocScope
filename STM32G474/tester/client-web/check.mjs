// Looks for conflicts in the files of the languages ( page/lang/ ), and for a word the page asks for that they lack:
//   node tester/client-web/check.mjs
// An error stops the build of the page. That every key of the client has a word in every language the types say too
// ( page/text.ts, lang/index.ts ), for tsc; this asks the same while there is only Node. Node 23 or newer ( it reads
// the .ts ).

import { readFileSync, readdirSync } from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { GROUPS } from "./page/lang/commands.ts";
import { LANGS, UI, VOICE } from "./page/lang/index.ts";
import { answer, quantity, amount } from "./page/speak.ts";
import { KEYS } from "./page/text.ts";
import { VoiceCommands, contains, toWords } from "./page/voice-commands.ts";

const root = path.dirname(fileURLToPath(import.meta.url));
const COMMANDS = Object.values(GROUPS).flat();

const cyrillic = text => [...text].some(c => c >= "Ѐ" && c <= "ӿ");

/** The words, the strings and the marks of a source, its comments left out. A template is one string with `1` for every
    ${…}; the strings inside those are told after it. */
function tokens(source) {
    const out = [], name = c => c === "_" || c === "$" || c >= "0" && c <= "9" || c.toLowerCase() !== c.toUpperCase();
    let i = 0;
    const quoted = end => {
        let text = "";
        for (i++; i < source.length && source[i] !== end; i++) {
            if (source[i] === "\\") { text += source[++i] === "n" ? "\n" : source[i]; continue; }
            if (end === "`" && source[i] === "$" && source[i + 1] === "{") {
                i += 2;
                const before = out.length;
                code("}");
                const inner = out.splice(before);
                out.later.push(...inner);
                text += "1";
                continue;
            }
            text += source[i];
        }
        out.push({ string: text });
    };
    const code = until => {
        for (let depth = 0; i < source.length; i++) {
            const c = source[i];
            if (c === "/" && source[i + 1] === "/") { while (i < source.length && source[i] !== "\n") i++; }
            else if (c === "/" && source[i + 1] === "*") { i = source.indexOf("*/", i + 2) + 1; }
            else if (c === '"' || c === "'" || c === "`") quoted(c);
            else if (name(c)) {
                let word = c;
                while (i + 1 < source.length && name(source[i + 1])) word += source[++i];
                out.push({ word });
            } else if (c > " ") {
                if (c === "{") depth++;
                if (c === "}" && until === "}" && depth-- === 0) return;
                out.push({ mark: c });
            }
        }
    };
    out.later = [];
    code();
    return out.concat(out.later);
}

/** The keys a source asks of t(): the strings that stand in its parentheses as they are, or as a branch of a choice. */
function asked(source) {
    const list = tokens(source), keys = [];
    for (let i = 0; i + 1 < list.length; i++) {
        if (list[i].word !== "t" || list[i + 1].mark !== "(" || list[i - 1]?.mark === ".") continue;
        for (let j = i + 2, depth = 1; j < list.length && depth; j++) {
            const x = list[j], before = list[j - 1].mark;
            if (x.mark === "(") depth++;
            else if (x.mark === ")") depth--;
            else if (depth === 1 && x.string !== undefined && (before === "(" || before === "?" || before === ":")) keys.push(x.string);
        }
    }
    return keys;
}

/** What a recognizer that hears `phrase` would run. */
class Ear {
    static last;
    constructor() { Ear.last = this; }
    start() { this.onstart?.(); }
    abort() { this.onend?.(); }
}

/** Parts as ../core finds them, one of every kind, for what is said about them. */
function samples() {
    const pins = (...roles) => roles.map((role, probe) => ({ probe, role }));
    const part = (kind, title, roles, x, unit, more = {}) =>
        ({ kind, title, pins: pins(...roles), items: [{ name: "", value: { of: { x, unit, ...more } } }], notes: [] });
    const diode = ["anode", "cathode"];
    return [
        part("none", "nothing", [], 0, "V"),
        part("capacitor", "capacitor", ["+", "−"], 1e-6, "F"),
        part("resistor", "jumper", ["lead", "lead"], 0.05, "ohm", { prefix: "", is: "below" }),
        part("resistor", "resistor", ["lead", "lead"], 4700, "ohm"),
        part("inductor", "inductor", ["lead", "lead"], 1e-3, "H"),
        part("potentiometer", "potentiometer", ["wiper", "end", "end"], 2000, "ohm"),
        part("resistors", "resistors", [], 10e6, "ohm"),
        part("diode", "led", diode, 2.1, "V"),
        part("diode", "schottky", diode, 0.21, "V"),
        part("diode", "silicon", diode, 0.71, "V"),
        { ...part("diode", "diode", diode, 1, "V"), number: 2 },
        part("bjt", "npn", ["base", "collector", "emitter"], 250, ""),
        part("mosfet", "mosfetP", ["gate", "drain", "source"], 1.8, "V"),
        part("jfet", "jfetN", ["gate", "drainSource", "sourceDrain"], 1.8, "V"),
        part("thyristor", "thyristor", ["control", "anode", "cathode"], 0.9, "V"),
        part("triac", "triac", ["control", "T1", "T2"], 0.9, "V"),
    ];
}

export function check() {
    const errors = [];
    const was = globalThis.SpeechRecognition;
    globalThis.SpeechRecognition = Ear;
    const reference = UI.ru;

    // every word the page asks for stands in the reference list of them
    const wanted = new Map(KEYS.map(k => [k, "page/text.ts"]));
    for (const group of Object.keys(GROUPS)) wanted.set(group, "page/lang/commands.ts");
    for (const file of readdirSync(path.join(root, "page")).filter(f => f.endsWith(".ts")))
        for (const key of asked(readFileSync(path.join(root, "page", file), "utf8"))) wanted.set(key, "page/" + file);
    for (const [key, file] of wanted)
        if (!(key in reference)) errors.push(`${file}: "${key}" is not in page/lang/ui/ru.ts, the list the other languages are made from`);


    for (const lang of LANGS) {
        const voice = VOICE[lang], file = `page/lang/voice/${lang}.ts`;
        const bad = text => errors.push(`${file}: ${text}`);
        const phrases = c => voice.commands[c] ?? [];

        for (const c of COMMANDS)
            if (!phrases(c).length || phrases(c).some(p => !toWords(p).length)) bad(`the command "${c}" has no phrase`);
        for (const c of Object.keys(voice.commands))
            if (!COMMANDS.includes(c)) bad(`there is no command "${c}": the name on the left is not to be changed`);

        // "show hints" lies in "hide hints"-like phrases on purpose: the longer one wins
        for (const a of COMMANDS)
            for (const b of COMMANDS)
                if (a !== b && !(a === "hintsOn" && b === "hintsOff"))
                    for (const inner of phrases(a))
                        for (const outer of phrases(b))
                            if (contains(toWords(outer), toWords(inner))) bad(`"${inner}" of "${a}" is a part of "${outer}" of "${b}": saying the second would run both`);

        // each phrase, said alone, runs its command
        const ran = [];
        const heard = new VoiceCommands(COMMANDS.map(c => ({ phrases: phrases(c), run: () => ran.push(c) })), { negations: voice.negations, negationsAfter: voice.negationsAfter });
        heard.listen();
        for (const c of COMMANDS)
            for (const phrase of phrases(c)) {
                ran.length = 0;
                Ear.last.start();
                Ear.last.onresult({ resultIndex: 0, results: [[{ transcript: phrase }]] });
                if (!ran.includes(c)) bad(`saying "${phrase}" does not run "${c}": is one of the negations in it?`);
            }
        heard.mute();

        // the microphone hears the speaker: what is said aloud must hold no command
        const words = voice.words, comma = voice.comma;
        const said_ = new Set([...samples().map(f => answer([f], lang)), ...Object.values(words),
            ...["ohm", "F", "H", "Hz"].flatMap(unit => [2e-11, 4.7e-7, 0.0021, 1, 2, 5, 21, 4700, 2.5e6].map(x => quantity({ x, unit }, lang))),
            `ESR ${quantity({ x: 0.5, unit: "ohm" }, lang)}`, `${words.duty} ${amount(50, "percent", lang)}`, `${words.deviation} ${amount(-1.2, "percent", lang)}`,
            `TP1${comma}TP2`]);
        const told = new Set();
        for (const text of said_)
            for (const c of COMMANDS)
                for (const phrase of phrases(c))
                    if (!told.has(phrase) && contains(toWords(text), toWords(phrase))) {
                        told.add(phrase);
                        bad(`the answer "${text}" holds "${phrase}" of "${c}": the page would obey itself`);
                    }
        for (const text of said_) if (lang !== "ru" && cyrillic(text)) bad(`the answer "${text}" is partly in Russian`);

        // the words of the page
        const ui = UI[lang], uiFile = `page/lang/ui/${lang}.ts`;
        for (const word of Object.keys(ui))
            if (!(word in reference)) errors.push(`${uiFile}: "${word}" is not a word of the page: the English on the left is not to be changed`);
        if (lang === "en") continue;
        for (const word of Object.keys(reference)) {
            if (!ui[word]) errors.push(`${uiFile}: "${word}" is not translated`);
            else if (ui[word].split("{}").length !== word.split("{}").length) errors.push(`${uiFile}: "${ui[word]}" has not the {} of "${word}"`);
            else if (lang !== "ru" && cyrillic(ui[word])) errors.push(`${uiFile}: "${ui[word]}" has Cyrillic letters`);
        }
    }
    globalThis.SpeechRecognition = was;
    return { errors };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    const { errors } = check();
    for (const error of errors) console.log("error  " + error);
    console.log(`${LANGS.length} languages: ${errors.length} errors`);
    process.exitCode = errors.length ? 1 : 0;
}
