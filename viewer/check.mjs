// Looks for conflicts in the files of the languages ( lang/ ), after they were edited:
//   node client-web/check.mjs
// An error stops the build of the page; a note is a word worth a second look. Node 23 or newer ( it reads the .ts ).

import "./lang/packs.ts";
import { readFileSync, readdirSync } from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { GROUPS } from "./lang/commands.ts";
import { LANGS, UI, VOICE } from "./lang/index.ts";
import { hertz, invitation, nothing, seconds, share, spoken, volt } from "./page/speak.ts";
import { VoiceCommands, contains, toWords } from "./page/voice-commands.ts";
import { SMOOTHING } from "./core/panel.ts";

const ACQUIRE = ["Sample", "Average", "Peak"]; // the modes of acquisition an instrument may have
import { MEASUREMENTS } from "./core/dsp.ts";

const root = path.dirname(fileURLToPath(import.meta.url));
const read = file => readFileSync(path.join(root, file), "utf8");
const COMMANDS = Object.values(GROUPS).flat();

/** Words that stand next to each other on the screen: two of them translated the same cannot be told apart. */
function side() {
    return {
        "sheets": ["Vertical", "Horizontal", "Trigger", "Generator", "Measurements", "Tools", "Save and open", "System"],
        "connection": ["USB", "Demo", "Disconnect"],
        "front keys": ["Run", "Single", "Auto set"],
        "trigger modes": ["Auto", "Normal", "Single"],
        "edges": ["Rising", "Falling"],
        "trigger status": ["Trig'd", "Wait", "STOP", "Roll"],
        "smoothing": [...SMOOTHING],
        "acquisition": [...ACQUIRE],
        "measurements": [...MEASUREMENTS],
        "generator": ["Output", "Frequency", "Duty"],
        "data": ["Save data", "Open file", "Save PNG"],
        "reference": ["Keep reference", "Drop reference"],
        "comparison": ["Record reference", "Compare"],
        "zone trigger": ["Must pass", "Must not pass", "Clear", "Done", "Draw zones"],
        "listening": ["Listen", "Stop"],
        "languages": ["Interface language", "Voice language"],
        "voice groups": Object.keys(GROUPS),
    };
}

/** What a recognizer that hears `phrase` would run. */
class Ear {
    static last;
    constructor() { Ear.last = this; }
    start() { this.onstart?.(); }
    abort() { this.onend?.(); }
}

export function check() {
    const errors = [], notes = [];
    const was = globalThis.SpeechRecognition;
    globalThis.SpeechRecognition = Ear;
    const sides = side();

    // every word the sources ask for stands in the reference list of them
    const reference = UI.ru;
    for (const file of readdirSync(path.join(root, "page")).filter(f => f.endsWith(".ts")))
        for (const m of read("page/" + file).matchAll(/(?<![\w.])t\(("(?:[^"\\]|\\.)*")[,)]/g)) {
            const word = JSON.parse(m[1]);
            if (reference && !(word in reference)) errors.push(`page/${file}: "${word}" is not in lang/ui/ru.ts, the list the other languages are made from`);
        }

    for (const lang of LANGS) {
        const voice = VOICE[lang], file = `lang/voice/${lang}.ts`;
        const bad = text => errors.push(`${file}: ${text}`);

        for (const c of COMMANDS)
            if (!voice.commands[c]?.length || voice.commands[c].some(p => !toWords(p).length)) bad(`the command "${c}" has no phrase`);
        for (const c of Object.keys(voice.commands))
            if (!COMMANDS.includes(c)) bad(`there is no command "${c}": the name on the left is not to be changed`);
        const phrases = c => voice.commands[c] ?? [];

        // "show hints" lies in "hide hints"-like phrases on purpose: the longer one wins
        for (const a of COMMANDS)
            for (const b of COMMANDS)
                if (a !== b && !(a === "hintsOn" && b === "hintsOff"))
                    for (const inner of phrases(a))
                        for (const outer of phrases(b))
                            if (contains(toWords(outer), toWords(inner), [])) {
                                const equal = toWords(inner).join(" ") === toWords(outer).join(" ");
                                if (!equal) bad(`"${inner}" of "${a}" is a part of "${outer}" of "${b}": saying the second would run both`);
                                else if (a < b) bad(`"${inner}" is given to two commands, "${a}" and "${b}"`); // once, not from both sides
                            }

        // each phrase, said alone, runs its command and no other ( a word of negation may silence it )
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
        const signal = more => ({ kind: "steady", low: 0, high: 3.3, level: 3.3, words: [], periods: 0, coarse: false, ...more });
        const signals = [signal({}), signal({ level: 5, low: 4.9, high: 5.1 }), signal({ low: -1, high: -0.5, level: -0.7 }),
            ...["square", "pwm", "sine", "triangle", "sawtooth", "wave", "irregular", "digital", "uart", "onewire", "nec", "servo"].flatMap(kind =>
                [1, 2, 5, 21, 1000, 2.5e6].map(hz => signal({ kind, hz, duty: 0.21, pulse: 1.5e-3, low: 0.6, high: 3.3 }))),
            signal({ kind: "digital", low: 0, high: 1 })];
        const said = new Set([invitation(lang), nothing(lang), share(0.5, lang), volt(1, lang), volt(0.2, lang), hertz(50, lang), seconds(2, lang),
            ...signals.flatMap(a => [spoken(a, undefined, lang), spoken(a, { baud: 115200, parity: "n", invert: true }, lang)])]);
        const told = new Set();
        for (const text of said)
            for (const c of COMMANDS)
                for (const phrase of phrases(c))
                    if (!told.has(phrase) && contains(toWords(text), toWords(phrase), [])) {
                        told.add(phrase);
                        bad(`the answer "${text}" holds "${phrase}" of "${c}": the instrument would obey itself`);
                    }

        // the words of the page
        const ui = UI[lang], uiFile = `lang/ui/${lang}.ts`;
        if (!reference) continue;
        for (const word of Object.keys(ui))
            if (!(word in reference)) errors.push(`${uiFile}: "${word}" is not a word of the page: the English on the left is not to be changed`);
        if (lang === "en") continue;
        const missing = Object.keys(reference).filter(word => !ui[word]);
        if (missing.length) notes.push(`${uiFile}: ${missing.length} words are not translated and show in English: "${missing.slice(0, 5).join('", "')}"${missing.length > 5 ? " …" : ""}`);

        const fold = text => text.trim().toLocaleLowerCase(voice.locale);
        const clash = new Set();
        for (const [name, words] of Object.entries(sides)) {
            const seen = new Map();
            for (const word of words) {
                const mine = fold(ui[word] ?? word), other = seen.get(mine);
                if (other !== undefined && other !== word) {
                    errors.push(`${uiFile}: "${other}" and "${word}" are both "${ui[word] ?? word}", and they stand side by side ( ${name} )`);
                    clash.add(other).add(word);
                }
                seen.set(mine, word);
            }
        }
        const same = new Map();
        for (const [word, text] of Object.entries(ui))
            if (word.toLowerCase() !== text.toLowerCase()) same.set(fold(text), [...same.get(fold(text)) ?? [], word]);
        for (const [, words] of same)
            if (new Set(words.map(w => w.toLowerCase())).size > 1 && !words.some(w => clash.has(w)))
                notes.push(`${uiFile}: one word "${ui[words[0]]}" for "${words.join('", "')}"`);
    }
    globalThis.SpeechRecognition = was;
    return { errors, notes };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    const { errors, notes } = check();
    for (const note of notes) console.log("note   " + note);
    for (const error of errors) console.log("error  " + error);
    console.log(`${LANGS.length} languages: ${errors.length} errors, ${notes.length} notes`);
    process.exitCode = errors.length ? 1 : 0;
}
