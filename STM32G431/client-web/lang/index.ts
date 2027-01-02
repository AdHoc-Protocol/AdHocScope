// The languages the page carries. Each has its files to edit: voice/<code>.ts - the commands and what is said aloud,
// ui/<code>.ts - the words of the page, hand/<code>.css - the hand of the callouts, where the Latin one lacks letters.
// The built page holds each language as a block of its own, so that a page for the instrument can leave some out. Pure.

import type { VoicePack } from "./commands.ts";

// in the order of the lists: by how many of those who build electronics speak them
export const ORDER = ["en", "zh", "ja", "de", "zh-TW", "ko", "ru", "es", "pt", "fr", "it", "vi", "pl"] as const;
export type Lang = typeof ORDER[number];
export interface Pack { voice: VoicePack; ui: Record<string, string> }
declare global { var SCOPE_LANG: Partial<Record<Lang, Pack>> | undefined }

const packs = globalThis.SCOPE_LANG ?? {}; // the blocks of the languages run before the page's own code
/** The languages of this page. */
export const LANGS: readonly Lang[] = ORDER.filter(l => packs[l]);
export const VOICE = Object.fromEntries(LANGS.map(l => [l, packs[l]!.voice])) as Record<Lang, VoicePack>;
export const UI = Object.fromEntries(LANGS.map(l => [l, packs[l]!.ui])) as Record<Lang, Record<string, string>>;

/** The language of the page for a code of the browser or of the storage: `pt-BR` is "pt", Chinese is told by its script. */
export function language(code: string | undefined): Lang | undefined {
    const low = code?.toLowerCase() ?? "";
    const wanted = /^zh[-_](tw|hk|mo|hant)/.test(low) ? ["zh-TW", "zh"] : /^zh\b/.test(low) ? ["zh", "zh-TW"] : [low.split(/[-_]/)[0]];
    return wanted.map(w => LANGS.find(l => l === w)).find(l => l !== undefined);
}

/** What the browser asks for: the first of its languages the page has. */
export const detected = (): Lang => (navigator.languages ?? [navigator.language]).map(language).find(l => l !== undefined)
    ?? language("en") ?? LANGS[0];
