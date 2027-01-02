// Voice control: what is heard and what is said, with the phrases as they come with the page. After an edit of the
// phrases an expectation here may no longer hold: lang.test.mjs is the check of an edit.
// `node client-web/test/voice.test.mjs` ( Node 23 or newer reads the .ts ).

import assert from "node:assert/strict";
import "../lang/packs.ts";
import { GROUPS } from "../lang/commands.ts";
import { VOICE } from "../lang/index.ts";
import { spoken } from "../page/speak.ts";
import { VoiceCommands } from "../page/voice-commands.ts";

const COMMANDS = Object.values(GROUPS).flat();
let passed = 0;
const test = (name, run) => { try { run(); } catch (e) { console.error(name); throw e; } passed++; };

const id = more => ({ kind: "steady", low: 0, high: 3.3, level: 3.3, words: [], periods: 0, coarse: false, ...more });

test("said aloud", () => {
    assert.equal(spoken(id({ low: 3.3 }), undefined, "ru"), "Постоянное напряжение, 3,3 вольта");
    assert.equal(spoken(id({ level: 5.02, low: 4.9, high: 5.1 }), undefined, "ru"), "Постоянное напряжение, 5 вольт, пульсации 200 милливольт");
    assert.equal(spoken(id({ kind: "square", hz: 999.8 }), undefined, "ru"), "Меандр, 1 килогерц, 3,3 вольта");
    assert.equal(spoken(id({ kind: "square", hz: 999.8 }), undefined, "en"), "Square wave, 1 kilohertz, 3.3 volts");
    assert.equal(spoken(id({ kind: "triangle", hz: 20000, low: 0, high: 2 }), undefined, "en"), "Triangle, 20 kilohertz, swing 2 volts");
    assert.equal(spoken(id({ kind: "pwm", hz: 2200, duty: 0.21, high: 12 }), undefined, "ru"), "ШИМ, 2,2 килогерца, заполнение 21 процент, 12 вольт");
    assert.equal(spoken(id({ kind: "sine", hz: 22, low: -1, high: 1 }), undefined, "ru"), "Синус, 22 герца, размах 2 вольта");
    assert.equal(spoken(id({ kind: "uart", high: 3.28 }), { baud: 115150, parity: "n", invert: false }, "ru"), "Ю-арт, 115200 бод, 3,3 вольта");
    assert.equal(spoken(id({ kind: "servo", pulse: 1.5e-3, hz: 50 }), undefined, "ru"), "Импульс сервопривода, 1,5 миллисекунды");
    assert.equal(spoken(id({ kind: "digital", low: 1, high: 4 }), undefined, "ru"), "Цифровой сигнал, от 1 до 4 вольт");
    assert.equal(spoken(id({ kind: "digital", low: 0.6, high: 3.3 }), undefined, "ru"), "Цифровой сигнал, от 0,6 до 3,3 вольта");
    assert.equal(spoken(id({ kind: "digital", low: -5, high: 21 }), undefined, "ru"), "Цифровой сигнал, от -5 до 21 вольта");
    assert.equal(spoken(id({ kind: "digital", low: -5, high: 5 }), undefined, "en"), "Digital signal, -5 to 5 volts");
    assert.equal(spoken(id({ kind: "square", hz: 1000 }), undefined, "de"), "Rechtecksignal, 1 Kilohertz, 3,3 Volt");
    assert.equal(spoken(id({ kind: "square", hz: 2000 }), undefined, "es"), "Onda cuadrada, 2 kilohercios, 3,3 voltios");
    assert.equal(spoken(id({ kind: "pwm", hz: 50, duty: 0.075 }), undefined, "fr"), "PWM, 50 hertz, rapport 8 pour cent, 3,3 volts");
    assert.equal(spoken(id({ kind: "pwm", hz: 1000, duty: 0.2 }), undefined, "zh"), "脉宽调制，1千赫，占空比 百分之20，3.3伏");
    // a digital line: no volts
    assert.equal(spoken(id({ logic: true }), undefined, "ru"), "Постоянное напряжение");
    assert.equal(spoken(id({ kind: "square", hz: 999.8, logic: true }), undefined, "ru"), "Меандр, 1 килогерц");
    assert.equal(spoken(id({ kind: "uart", logic: true }), { baud: 115150, parity: "n", invert: false }, "ru"), "Ю-арт, 115200 бод");
});

// a recognizer that hears what it is told
class Ear {
    static last;
    constructor() { Ear.last = this; }
    start() { this.onstart?.(); }
    abort() { this.onend?.(); }
    hear(...texts) { this.onresult({ resultIndex: 0, results: texts.map(t => [{ transcript: t }]) }); }
}
globalThis.SpeechRecognition = Ear;

test("negations, punctuation, case and Chinese without spaces", () => {
    const ran = [];
    const hear = (lang, text) => {
        ran.length = 0;
        const voice = new VoiceCommands(COMMANDS.map(c => ({ phrases: VOICE[lang].commands[c], run: () => ran.push(c) })), { negations: VOICE[lang].negations, negationsAfter: VOICE[lang].negationsAfter });
        voice.listen();
        Ear.last.hear(text);
        voice.mute();
        return ran.join(" ");
    };
    assert.equal(hear("ru", "Не стоп!"), "");
    assert.equal(hear("ru", "ну всё, Стоп."), "stop");
    assert.equal(hear("en", "don't stop"), "");
    assert.equal(hear("en", "Zoom in, please"), "bigger");
    assert.equal(hear("zh", "请停止一下"), "stop");
    assert.equal(hear("zh", "不要停止"), "");
    assert.equal(hear("fr", "éteins le générateur"), "genOff");
    assert.equal(hear("ja", "ストップして"), "stop");
    assert.equal(hear("ja", "停止しないで"), "");
    assert.equal(hear("ja", "プローブ10倍にして"), "x10");
    assert.equal(hear("zh-TW", "請停止一下"), "stop");
    assert.equal(hear("ko", "발생기 켜"), "genOn");
    assert.equal(hear("pt", "não pare"), "");
    assert.equal(hear("pt", "ligar gerador"), "genOn");
    assert.equal(hear("it", "spegni il generatore"), "genOff");
    assert.equal(hear("vi", "bật máy phát"), "genOn");
    assert.equal(hear("vi", "đừng dừng"), "");
    assert.equal(hear("pl", "wyłącz generator"), "genOff");
    assert.equal(hear("pl", "Zapisz."), "save");
    // showing and taking away the hints: the longer phrase wins
    assert.equal(hear("ru", "Покажи подсказки"), "hintsOn");
    assert.equal(hear("ru", "подсказки"), "hintsOn");
    assert.equal(hear("ru", "убери подсказки"), "hintsOff");
    assert.equal(hear("en", "hide hints"), "hintsOff");
    assert.equal(hear("de", "Hinweise aus"), "hintsOff");
    assert.equal(hear("zh", "关闭提示"), "hintsOff");
});

console.log(`${passed} passed`);
