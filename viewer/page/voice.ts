// Voice control: a command is said while the hands are on the probes, what is asked for is answered aloud.
// The browser recognizes and speaks ( Web Speech API ); here is what is heard, what it does and what is said back.

import { Bench } from "./bench";
import { VoiceCommands } from "./voice-commands.ts";
import { Command, GROUPS } from "../lang/commands.ts";
import { detected, VOICE, type Lang } from "../lang/index.ts";
import { chooseVoice, h, key, languageSelect, split, t, voiceChosen } from "./ui";
import { change, load } from "../core/kept.ts";


/** The voice of the page: its language, and whether it speaks at all. */
export class Speech {
    lang: Lang;
    private speaks: boolean;
    private readonly watchers: (() => void)[] = [];

    constructor() {
        this.lang = voiceChosen() ?? detected();
        const page = load("Page");
        this.speaks = !page?.say_aloud_hasValue || page.say_aloud;
    }

    get aloud(): boolean { return this.speaks; }
    set aloud(on: boolean) {
        this.speaks = on;
        change("Page", "", page => page.say_aloud = on);
        if (!on) this.hush();
        for (const told of this.watchers) told();
    }

    watch(told: () => void): void { this.watchers.push(told); }

    /** Takes the language the user chose, or with `undefined` the one of the browser. */
    speak(lang: Lang | undefined): void {
        chooseVoice(lang);
        this.lang = lang ?? detected();
        for (const told of this.watchers) told();
    }

    say(text: string): void {
        const voice = globalThis.speechSynthesis;
        if (!voice || !this.speaks) return;
        voice.cancel(); // the last answer is the one that counts
        const utterance = new SpeechSynthesisUtterance(text);
        utterance.lang = VOICE[this.lang].locale;
        voice.speak(utterance);
    }

    hush(): void { globalThis.speechSynthesis?.cancel(); }
}

/** What the page does for each command; a returned text is the answer, shown and said. */
export type Acts = Record<Exclude<Command, typeof GROUPS.Voice[number]>, () => string | void>;

export class VoiceControl {
    private heard: VoiceCommands | undefined;
    private listening = false;
    private readonly bench: Bench;
    private readonly speech: Speech;
    private readonly acts: Acts;
    private readonly reveal: () => void;
    private readonly noMicrophone: () => void;
    /** Shows or takes away the callouts at the controls ( the commands "hintsOn", "hintsOff" ). */
    hints: (on: boolean) => void = () => { };
    /** The key of the header. */
    readonly key = key("mic", t("Voice control"), () => this.toggle());
    readonly startKey = key("mic", t("Voice control"), () => this.toggle(), t("Listen"));
    private readonly selects: HTMLSelectElement[] = [];
    private readonly said = h("p", { class: "note" }); // what the browser heard last
    private readonly list = h("div", { class: "phrases" });
    readonly content: Node[];

    constructor(bench: Bench, speech: Speech, acts: Acts, reveal: () => void, noMicrophone: () => void) {
        this.noMicrophone = noMicrophone;
        this.bench = bench;
        this.speech = speech;
        this.acts = acts;
        this.reveal = reveal;
        this.content = [
            split([this.picker()], [this.startKey]), this.said, this.list,
            h("p", { class: "note", textContent: t("Say a command while your hands are on the probes. The browser recognizes the speech, Chrome, Edge and Safari on the servers of their makers: it needs the internet.") }),
        ];
        this.show();
        if (!VoiceCommands.isSupported()) this.key.hidden = true;
    }

    /** A list to choose the language of the voice with; all of them show the same choice. */
    picker(): HTMLSelectElement {
        const select = languageSelect(voiceChosen(), lang => this.language(lang), t("Voice language"));
        this.selects.push(select);
        return select;
    }

    private toggle(): void {
        if (this.listening) { this.stop(); return; }
        if (!VoiceCommands.isSupported()) { this.bench.toast(t("This browser does not recognize speech"), true); return; }
        // a page from a server over http, or a file a file manager hands over: the phone gives it no microphone
        if (!globalThis.isSecureContext || location.protocol === "content:") { this.noMicrophone(); return; }
        this.listening = true;
        this.lit();
        this.heard ??= this.ear();
        this.heard.listen();
    }

    private stop(): void {
        this.listening = false;
        this.heard?.mute();
        this.said.textContent = "";
        this.lit();
    }

    private lit(): void {
        for (const b of [this.key, this.startKey]) { b.classList.toggle("on", this.listening); b.setAttribute("aria-pressed", String(this.listening)); }
        this.startKey.querySelector("span")!.textContent = t(this.listening ? "Stop" : "Listen");
    }

    private ear(): VoiceCommands {
        const said = VOICE[this.speech.lang];
        const commands = (Object.keys(said.commands) as Command[]).map(c => ({ phrases: said.commands[c], run: () => this.obey(c) }));
        return new VoiceCommands(commands, {
            lang: said.locale, negations: said.negations, negationsAfter: said.negationsAfter,
            onHeard: text => { this.said.textContent = `${t("Heard")}: ${text}`; },
            onError: code => {
                this.bench.toast(t(code === "network" ? "Speech recognition needs the internet" : code === "not-allowed" || code === "service-not-allowed" ? "The browser does not let the page hear the microphone"
                    : code === "audio-capture" ? "No microphone" : code === "language-not-supported" ? "The browser does not recognize this language" : code), true);
                if (code !== "network") this.stop(); // the others do not pass by themselves
            },
        });
    }

    private language(lang: Lang | undefined): void {
        const was = this.listening;
        this.stop();
        this.heard = undefined;
        this.speech.speak(lang);
        for (const select of this.selects) select.value = lang ?? "";
        this.show();
        if (was) this.toggle();
    }

    private obey(command: Command): void {
        const phrase = VOICE[this.speech.lang].commands[command][0];
        switch (command) {
            case "help": this.reveal(); return;
            case "hintsOn": this.hints(true); break;
            case "hintsOff": this.hints(false); break;
            case "quiet": this.speech.aloud = false; break;
            case "aloud": this.speech.aloud = true; break;
            case "micOff": this.stop(); break;
            default: {
                if (!this.bench.device().connected) { this.bench.toast(t("Not connected"), true); return; }
                const answer = this.acts[command]();
                if (answer) { this.bench.toast(answer); this.speech.say(answer); return; }
            }
        }
        this.bench.toast(`«${phrase}»`);
    }

    private show(): void {
        const phrases = VOICE[this.speech.lang].commands;
        this.list.replaceChildren(...Object.entries(GROUPS).map(([group, commands]) => h("div", {},
            h("small", { textContent: t(group) }),
            ...commands.map((c: Command) => h("span", { textContent: phrases[c][0], title: phrases[c].join(" · ") })))));
    }
}
