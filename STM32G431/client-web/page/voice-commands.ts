// Voice commands over the Web Speech API (Chrome, Edge, Safari).

export interface VoiceCommand {
  /** The phrases; any of them runs the command. */
  phrases: string[];
  run: () => void;
}

export interface VoiceOptions {
  /** The language to recognize, "ru-RU" by default. */
  lang?: string;
  /** A phrase after one of these words is not a command; by default the Russian "not". */
  negations?: string[];
  /** The same for words that follow the phrase: in Japanese the negation comes after the verb. */
  negationsAfter?: string[];
  /** All that the browser has heard. Handy for debugging. */
  onHeard?: (text: string) => void;
  /** Whether it listens now. Handy for a microphone indicator. */
  onStateChange?: (listening: boolean) => void;
  /** An error code of the Web Speech API, "not-allowed" for example. */
  onError?: (code: string) => void;
}

// The least of the types: some versions of lib.dom have no constructor of SpeechRecognition.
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

// A restart does not help after these errors.
const FATAL = new Set([
  "not-allowed",
  "service-not-allowed",
  "audio-capture",
  "language-not-supported",
]);

// \b of a RegExp does not work with Cyrillic, so the words are compared.
// Chinese and Japanese have no spaces: each character and each kana there is a word of its own.
export const toWords = (s: string): string[] =>
  s.normalize("NFC").toLowerCase().replace(/ё/g, "е").match(/[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}ー]|(?:(?![\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}ー])[\p{L}\p{N}])+/gu) ?? [];

/** Whether the phrase is among the words. "Do not start" is not a command. */
export function contains(words: string[], phrase: string[], negations: string[][] = [["не"]], after: string[][] = []): boolean {
  if (phrase.length === 0) return false;
  const at = (i: number, part: string[]) => i >= 0 && part.every((w, k) => words[i + k] === w);
  return words.some(
    (_, i) => at(i, phrase) && !negations.some((n) => at(i - n.length, n)) && !after.some((n) => at(i + phrase.length, n)),
  );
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
  /** The open microphone. Used on file:// only, see begin(). */
  private stream: MediaStream | undefined;
  private opening = false;

  static isSupported(): boolean {
    return VoiceCommands.ctor() !== undefined;
  }

  private static ctor(): (new () => Recognition) | undefined {
    const g = globalThis as any;
    return g.SpeechRecognition ?? g.webkitSpeechRecognition;
  }

  private readonly opts: VoiceOptions;

  constructor(commands: VoiceCommand[], opts: VoiceOptions = {}) {
    this.opts = opts;
    this.negations = (opts.negations ?? ["не"]).map(toWords);
    this.after = (opts.negationsAfter ?? []).map(toWords);
    const Ctor = VoiceCommands.ctor();
    if (!Ctor) throw new Error("The browser does not support SpeechRecognition");

    this.commands = commands.map((c) => ({
      phrases: c.phrases.map(toWords),
      run: c.run,
    }));

    const rec = (this.rec = new Ctor());
    rec.lang = opts.lang ?? "ru-RU";
    rec.continuous = true;
    rec.interimResults = true; // act at once, not at the end of the phrase

    rec.onstart = () => {
      this.fired.clear();
      this.opts.onStateChange?.(true);
    };
    rec.onresult = (e) => this.handle(e);
    rec.onerror = (e) => {
      if (FATAL.has(e.error)) {
        this.enabled = false;
        this.closeMic();
      }
      if (e.error === "network") this.failures++;
      // "no-speech" and "aborted" are ordinary, not failures.
      if (e.error !== "no-speech" && e.error !== "aborted") {
        this.opts.onError?.(e.error);
      }
    };
    // The browser ends a session by itself after a silence, so it is started again.
    rec.onend = () => {
      this.opts.onStateChange?.(false);
      if (!this.enabled) return;
      const delay = Math.min(300 * 2 ** this.failures, 10_000);
      this.timer = setTimeout(() => void this.begin(), delay);
    };
  }

  /** Start to listen. The first time call it from a click handler. */
  listen(): void {
    if (this.enabled) return;
    this.enabled = true;
    this.failures = 0;
    void this.begin();
  }

  /** Stop listening and free the microphone. */
  mute(): void {
    this.enabled = false;
    clearTimeout(this.timer);
    this.rec.abort();
    this.closeMic();
  }

  private async begin(): Promise<void> {
    if (!this.enabled || this.opening) return;
    let track: MediaStreamTrack | undefined;

    // On file:// a browser may not remember the permission and ask for it at
    // every start(), that is after every pause. So the microphone is opened
    // once and its track is given to the recognizer.
    // On Android the track is not given: the recognizer takes the microphone itself there, and ours would get in its way.
    if (globalThis.location?.protocol === "file:" && navigator.mediaDevices && !navigator.userAgent.includes("Android")) {
      track = this.stream?.getAudioTracks()[0];
      if (track?.readyState !== "live") {
        this.opening = true;
        try {
          this.stream = await navigator.mediaDevices.getUserMedia({ audio: true });
        } catch (err) {
          this.enabled = false;
          const denied = (err as DOMException).name === "NotAllowedError";
          this.opts.onError?.(denied ? "not-allowed" : "audio-capture");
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
      // The session before is still closing: its onend starts a new one.
    }
  }

  private closeMic(): void {
    this.stream?.getTracks().forEach((t) => t.stop());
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

      // "Hide hints" is not "hints" as well: a phrase inside a heard phrase of another command does not count.
      const heard = this.commands.map((c) =>
        c.phrases.filter((p) => contains(words, p, this.negations, this.after)).sort((a, b) => b.length - a.length)[0]);

      this.commands.forEach((c, id) => {
        // Interim results repeat: a command runs once.
        const phrase = heard[id];
        if (!this.enabled || done.has(id) || !phrase) return;
        if (!heard.some((other) => other && other.length > phrase.length && contains(other, phrase, []))) {
          done.add(id);
          c.run();
        }
      });
    }
  }
}
