// The languages of the page. Each has its files to edit: voice/<code>.ts - the commands and what is said aloud,
// ui/<code>.ts - the words of the page ( the English one on the left is the key ). Pure.

import type { VoicePack } from "./commands.ts";
import enVoice from "./voice/en.ts";
import enUi from "./ui/en.ts";
import zhVoice from "./voice/zh.ts";
import zhUi from "./ui/zh.ts";
import jaVoice from "./voice/ja.ts";
import jaUi from "./ui/ja.ts";
import deVoice from "./voice/de.ts";
import deUi from "./ui/de.ts";
import zhTWVoice from "./voice/zh-TW.ts";
import zhTWUi from "./ui/zh-TW.ts";
import koVoice from "./voice/ko.ts";
import koUi from "./ui/ko.ts";
import ruVoice from "./voice/ru.ts";
import ruUi from "./ui/ru.ts";
import esVoice from "./voice/es.ts";
import esUi from "./ui/es.ts";
import ptVoice from "./voice/pt.ts";
import ptUi from "./ui/pt.ts";
import frVoice from "./voice/fr.ts";
import frUi from "./ui/fr.ts";
import itVoice from "./voice/it.ts";
import itUi from "./ui/it.ts";
import viVoice from "./voice/vi.ts";
import viUi from "./ui/vi.ts";
import plVoice from "./voice/pl.ts";
import plUi from "./ui/pl.ts";

// in the order of the lists: by how many of those who build electronics speak them
export const LANGS = ["en", "zh", "ja", "de", "zh-TW", "ko", "ru", "es", "pt", "fr", "it", "vi", "pl"] as const;
export type Lang = typeof LANGS[number];

export const VOICE: Record<Lang, VoicePack> = {
    en: enVoice, zh: zhVoice, ja: jaVoice, de: deVoice, "zh-TW": zhTWVoice, ko: koVoice, ru: ruVoice,
    es: esVoice, pt: ptVoice, fr: frVoice, it: itVoice, vi: viVoice, pl: plVoice,
};
/** A word of the page: its English, as lang/ui/ru.ts lists them. */
export type Word = keyof typeof ruUi;

// by the types every language has every word; English is the key itself
export const UI: Record<Exclude<Lang, "en">, Record<Word, string>> & { en: Partial<Record<Word, string>> } & Record<Lang, Record<string, string>> = {
    en: enUi, zh: zhUi, ja: jaUi, de: deUi, "zh-TW": zhTWUi, ko: koUi, ru: ruUi,
    es: esUi, pt: ptUi, fr: frUi, it: itUi, vi: viUi, pl: plUi,
};

/** The language of the page for a code of the browser or of the storage: `pt-BR` is "pt", Chinese is told by its script. */
export function language(code: string | undefined): Lang | undefined {
    const low = (code ?? "").toLowerCase().split("_").join("-");
    const parts = low.split("-");
    const traditional = parts[0] === "zh" && ["tw", "hk", "mo", "hant"].includes(parts[1]);
    const wanted = traditional ? "zh-TW" : parts[0];
    return LANGS.find(l => l === wanted);
}

/** What the browser asks for: the first of its languages the page has. */
export const detected = (): Lang => (navigator.languages ?? [navigator.language]).map(language).find(l => l !== undefined) ?? "en";
