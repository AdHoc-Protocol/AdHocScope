// Voice control: a command is said while the hands are on the probes, what is asked for is answered aloud.
// The browser recognizes and speaks ( Web Speech API ); here is what is heard, what it does and what is said back.

import { VoiceCommands } from "./voice-commands.ts";
import { GROUPS, type Command } from "./lang/commands.ts";
import { detected, VOICE, type Lang } from "./lang/index.ts";
import { chooseVoice, h, keep, kept, key, languageSelect, lit, t, voiceChosen } from "./ui.ts";

const ALOUD = "tester.aloud";

/** The voice of the page: its language, and whether it speaks at all. */
export class Speech {
    lang: Lang = voiceChosen() ?? detected();
    private speaks = kept(ALOUD) !== "0";

    set aloud(on: boolean) {
        this.speaks = on;
        keep(ALOUD, on ? "1" : "0");
        if (!on) globalThis.speechSynthesis?.cancel();
    }

    /** Takes the language the user chose, or with `undefined` the one of the browser. */
    speak(lang: Lang | undefined): void {
        chooseVoice(lang);
        this.lang = lang ?? detected();
    }

    say(text: string): void {
        const voice = globalThis.speechSynthesis;
        if (!voice || !this.speaks || !text) return;
        voice.cancel(); // the last answer is the one that counts
        const utterance = new SpeechSynthesisUtterance(text);
        utterance.lang = VOICE[this.lang].locale;
        voice.speak(utterance);
    }
}

/** What the page does for each command; a returned text is the answer, shown and said. */
export type Acts = Record<Exclude<Command, typeof GROUPS.Voice[number]>, () => string | void>;

export class VoiceControl {
    private heard: VoiceCommands | undefined;
    listening = false;
    /** Shows or takes away the callouts at the controls. */
    hints: (on: boolean) => void = () => { };
    /** The key of the header. */
    readonly key = key("mic", t("Voice control"), () => this.toggle());
    readonly startKey = key("mic", t("Voice control"), () => this.toggle(), t("Listen"));
    private readonly selects: HTMLSelectElement[] = [];
    private readonly said = h("p", { class: "note" }); // what the browser heard last
    private readonly list = h("div", { class: "phrases" });
    readonly content: Node[];
    private readonly speech: Speech;
    private readonly acts: Acts;
    private readonly reveal: () => void;
    private readonly toast: (text: string, bad?: boolean) => void;

    constructor(speech: Speech, acts: Acts, reveal: () => void, toast: (text: string, bad?: boolean) => void) {
        this.speech = speech;
        this.acts = acts;
        this.reveal = reveal;
        this.toast = toast;
        this.content = [h("div", { class: "keys" }, this.picker(), this.startKey), this.said, this.list];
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
        if (!VoiceCommands.isSupported()) { this.toast(t("This browser does not recognize speech"), true); return; }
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
        for (const b of [this.key, this.startKey]) lit(b, this.listening);
        this.startKey.querySelector("span")!.textContent = t(this.listening ? "Stop" : "Listen");
    }

    private ear(): VoiceCommands {
        const voice = VOICE[this.speech.lang];
        const commands = (Object.keys(voice.commands) as Command[]).map(c => ({ phrases: voice.commands[c], run: () => this.obey(c) }));
        return new VoiceCommands(commands, {
            lang: voice.locale, negations: voice.negations, negationsAfter: voice.negationsAfter,
            onHeard: text => { this.said.textContent = `${t("Heard")}: ${text}`; },
            onError: code => {
                this.toast(t(code === "network" ? "Speech recognition needs the internet" : code === "not-allowed" || code === "service-not-allowed" ? "The browser does not let the page hear the microphone"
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
                const answer = this.acts[command]();
                if (answer) { this.toast(answer); this.speech.say(answer); return; }
            }
        }
        this.toast(`«${phrase}»`);
    }

    private show(): void {
        const phrases = VOICE[this.speech.lang].commands;
        this.list.replaceChildren(...Object.entries(GROUPS).map(([group, commands]) => h("div", {},
            h("small", { textContent: t(group) }),
            ...commands.map((c: Command) => h("span", { textContent: phrases[c][0], title: phrases[c].join(" · ") })))));
    }
}
