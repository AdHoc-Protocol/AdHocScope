// Voice commands over the Web Speech API ( Chrome, Edge, Safari ), from the viewer of the DSO-510.

export interface VoiceCommand {
    /** The phrases; any of them runs the command. */
    phrases: string[];
    run: () => void;
}

export interface VoiceOptions {
    lang?: string;
    /** A phrase after one of these words is not a command. */
    negations?: string[];
    /** The same for words that follow the phrase: in Japanese the negation comes after the verb. */
    negationsAfter?: string[];
    onHeard?: (text: string) => void;
    onError?: (code: string) => void;
}

interface Recognition {
    lang: string;
    continuous: boolean;
    interimResults: boolean;
    onstart: (() => void) | null;
    onend: (() => void) | null;
    onerror: ((e: { error: string }) => void) | null;
    onresult: ((e: RecognitionEvent) => void) | null;
    start(audioTrack?: MediaStreamTrack): void;
    abort(): void;
}
interface RecognitionEvent {
    resultIndex: number;
    results: ArrayLike<ArrayLike<{ transcript: string }>>;
}

// a restart does not help after these
const FATAL = new Set(["not-allowed", "service-not-allowed", "audio-capture", "language-not-supported"]);

/** Chinese characters and kana: with no spaces between them, each is a word of its own. */
const ideograph = (c: number) => c >= 0x3041 && c <= 0x309f || c >= 0x30a1 && c <= 0x30fa || c === 0x30fc
    || c >= 0x3400 && c <= 0x4dbf || c >= 0x4e00 && c <= 0x9fff || c >= 0xf900 && c <= 0xfaff || c >= 0x20000 && c <= 0x2ffff;
const hangul = (c: number) => c >= 0x1100 && c <= 0x11ff || c >= 0x3130 && c <= 0x318f || c >= 0xac00 && c <= 0xd7af;

export function toWords(text: string): string[] {
    const words: string[] = [];
    let word = "";
    const end = () => { if (word) words.push(word); word = ""; };
    for (let c of text.normalize("NFC").toLowerCase()) {
        if (c === "ё") c = "е";
        const code = c.codePointAt(0)!;
        if (ideograph(code)) { end(); words.push(c); }
        // a letter of an alphabet has a capital of its own
        else if (c >= "0" && c <= "9" || hangul(code) || c.toUpperCase() !== c) word += c;
        else end();
    }
    end();
    return words;
}

/** Whether the phrase is among the words. "Do not start" is not a command. */
export function contains(words: string[], phrase: string[], negations: string[][] = [], after: string[][] = []): boolean {
    if (phrase.length === 0) return false;
    const at = (i: number, part: string[]) => i >= 0 && part.every((w, k) => words[i + k] === w);
    return words.some((_, i) => at(i, phrase) && !negations.some(n => at(i - n.length, n)) && !after.some(n => at(i + phrase.length, n)));
}

export class VoiceCommands {
    private readonly rec: Recognition;
    private readonly commands: { phrases: string[][]; run: () => void }[];
    private readonly negations: string[][];
    private readonly after: string[][];
    /** Which commands have run already in each fragment of the speech. */
    private fired = new Map<number, Set<number>>();
    private enabled = false;
    private failures = 0;
    private timer: ReturnType<typeof setTimeout> | undefined;
    /** The open microphone: on file:// only, see begin(). */
    private stream: MediaStream | undefined;
    private opening = false;
    private readonly opts: VoiceOptions;

    static isSupported(): boolean { return VoiceCommands.ctor() !== undefined; }

    private static ctor(): (new () => Recognition) | undefined {
        const g = globalThis as { SpeechRecognition?: new () => Recognition; webkitSpeechRecognition?: new () => Recognition };
        return g.SpeechRecognition ?? g.webkitSpeechRecognition;
    }

    constructor(commands: VoiceCommand[], opts: VoiceOptions = {}) {
        this.opts = opts;
        this.negations = (opts.negations ?? []).map(toWords);
        this.after = (opts.negationsAfter ?? []).map(toWords);
        const Ctor = VoiceCommands.ctor();
        if (!Ctor) throw new Error("no SpeechRecognition");
        this.commands = commands.map(c => ({ phrases: c.phrases.map(toWords), run: c.run }));

        const rec = (this.rec = new Ctor());
        rec.lang = opts.lang ?? "en-US";
        rec.continuous = true;
        rec.interimResults = true; // act at once, not at the end of the phrase
        rec.onstart = () => this.fired.clear();
        rec.onresult = e => this.handle(e);
        rec.onerror = e => {
            if (FATAL.has(e.error)) {
                this.enabled = false;
                this.closeMic();
            }
            if (e.error === "network") this.failures++;
            // silence and our own stop are no failures
            if (e.error !== "no-speech" && e.error !== "aborted") this.opts.onError?.(e.error);
        };
        // the browser ends a session after a silence: it is started again
        rec.onend = () => {
            if (!this.enabled) return;
            this.timer = setTimeout(() => void this.begin(), Math.min(300 * 2 ** this.failures, 10_000));
        };
    }

    /** Starts to listen. The first time from a handler of a click. */
    listen(): void {
        if (this.enabled) return;
        this.enabled = true;
        this.failures = 0;
        void this.begin();
    }

    /** Stops and frees the microphone. */
    mute(): void {
        this.enabled = false;
        clearTimeout(this.timer);
        this.rec.abort();
        this.closeMic();
    }

    private async begin(): Promise<void> {
        if (!this.enabled || this.opening) return;
        let track: MediaStreamTrack | undefined;
        // On file:// a browser may ask for the permission at every start(): the microphone is opened once and its track
        // is given to the recognizer. On Android the recognizer takes the microphone itself.
        if (globalThis.location?.protocol === "file:" && navigator.mediaDevices && !navigator.userAgent.includes("Android")) {
            track = this.stream?.getAudioTracks()[0];
            if (track?.readyState !== "live") {
                this.opening = true;
                try {
                    this.stream = await navigator.mediaDevices.getUserMedia({ audio: true });
                } catch (err) {
                    this.enabled = false;
                    this.opts.onError?.((err as DOMException).name === "NotAllowedError" ? "not-allowed" : "audio-capture");
                    return;
                } finally {
                    this.opening = false;
                }
                if (!this.enabled) return this.closeMic(); // mute() was called meanwhile
                track = this.stream.getAudioTracks()[0];
            }
        }
        try {
            if (track) this.rec.start(track);
            else this.rec.start();
        } catch {
            // the session before is still closing: its onend starts a new one
        }
    }

    private closeMic(): void {
        this.stream?.getTracks().forEach(t => t.stop());
        this.stream = undefined;
    }

    private handle(e: RecognitionEvent): void {
        this.failures = 0;
        for (let i = e.resultIndex; i < e.results.length; i++) {
            const text = e.results[i]?.[0]?.transcript ?? "";
            this.opts.onHeard?.(text);
            const words = toWords(text);
            const done = this.fired.get(i) ?? new Set<number>();
            this.fired.set(i, done);
            // "hide hints" is not "hints" as well: a phrase inside a heard phrase of another command does not count
            const heard = this.commands.map(c =>
                c.phrases.filter(p => contains(words, p, this.negations, this.after)).sort((a, b) => b.length - a.length)[0]);
            this.commands.forEach((c, id) => {
                // the interim results repeat: a command runs once
                const phrase = heard[id];
                if (!this.enabled || done.has(id) || !phrase) return;
                if (!heard.some(other => other && other.length > phrase.length && contains(other, phrase))) {
                    done.add(id);
                    c.run();
                }
            });
        }
    }
}
