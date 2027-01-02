// Words and the few controls the page is made of ( from the viewer of the DSO-510, what a tester needs of it ).

import { icon, type IconName } from "./icons.ts";
import { detected, language, LANGS, UI, VOICE, type Lang } from "./lang/index.ts";
import { Writer } from "./text.ts";

// the language of the page: chosen by the user, else what the browser asks for
const UI_CHOICE = "tester.ui", VOICE_CHOICE = "tester.voice.lang", CARRIED = "tester-lang";

export const kept = (name: string): string | undefined => { try { return localStorage.getItem(name) ?? undefined; } catch { return undefined; } };
export const keep = (name: string, value: string) => { try { localStorage.setItem(name, value); } catch { /* storage may be closed */ } };

/** A choice of a language: the one made here ( "" - leave it to the browser ), else the one the saved app was given. */
function choice(name: string, carried: number): Lang | undefined {
    const given = document.querySelector<HTMLMetaElement>(`meta[name="${CARRIED}"]`)?.content.split(",")[carried];
    return language(kept(name) ?? given);
}
export const uiChosen = (): Lang | undefined => choice(UI_CHOICE, 0);
export const voiceChosen = (): Lang | undefined => choice(VOICE_CHOICE, 1);
export const chooseVoice = (lang: Lang | undefined) => keep(VOICE_CHOICE, lang ?? "");
/** The page is built in one language: another one is taken by loading it again. */
export function chooseUi(lang: Lang | undefined): void {
    keep(UI_CHOICE, lang ?? "");
    location.reload();
}
/** The choices as a saved app carries them: what its own storage does not know yet. */
export const carriedChoices = (): HTMLMetaElement => h("meta", { name: CARRIED, content: `${uiChosen() ?? ""},${voiceChosen() ?? ""}` });

export const uiLang: Lang = uiChosen() ?? detected();
const WORDS = UI[uiLang];
export function t(text: string): string { return WORDS[text] ?? text; }
/** What ../core says, in the language of the page. */
export const tx = new Writer(uiLang, WORDS);

/** A list of the languages, each by its own name; the first line leaves the choice to the browser. */
export function languageSelect(chosen: Lang | undefined, change: (lang: Lang | undefined) => void, title: string): HTMLSelectElement {
    const select = h("select", {}, h("option", { value: "", textContent: `${t("Auto")} · ${VOICE[detected()].name}` }),
        ...LANGS.map(l => h("option", { value: l, textContent: VOICE[l].name })));
    select.value = chosen ?? "";
    select.onchange = () => change(language(select.value));
    return named(select, title);
}

type Child = Node | string | undefined | false;
export function h<K extends keyof HTMLElementTagNameMap>(tag: K, props: Partial<HTMLElementTagNameMap[K]> & { class?: string } = {}, ...children: Child[]): HTMLElementTagNameMap[K] {
    const el = document.createElement(tag);
    for (const [k, v] of Object.entries(props)) {
        if (k === "class") el.className = v as string;
        else (el as unknown as Record<string, unknown>)[k] = v;
    }
    for (const c of children) if (c !== undefined && c !== false) el.append(c);
    return el;
}

/** Writes a text, unless it is there already. */
export function write(el: Node, text: string): void { if (el.textContent !== text) el.textContent = text; }

/** A short buzz under the finger, where the device has one. */
export function detent(): void { navigator.vibrate?.(4); }

/** Names an element for the pointer, a long press and a screen reader: a key with a symbol has no words on it. */
export function named<E extends HTMLElement>(el: E, title: string): E {
    el.title = title;
    el.setAttribute("aria-label", title);
    return el;
}

/** A key of the panel: a symbol, under it at most a word. */
export function key(symbol: IconName, title: string, act?: () => void, caption?: string, cls = ""): HTMLButtonElement {
    const b = h("button", { type: "button", class: "key " + cls, onclick: act ?? null }, icon(symbol), caption !== undefined && h("span", { textContent: caption }));
    return named(b, title);
}

export const lit = (b: HTMLButtonElement, on: boolean) => { b.classList.toggle("on", on); b.setAttribute("aria-pressed", String(on)); };

/** Soft keys, one of them lit. */
export function segmented(labels: readonly string[], change: (index: number) => void): { el: HTMLElement; buttons: HTMLButtonElement[]; show(value: number): void } {
    const buttons = labels.map((label, i) => h("button", { type: "button", textContent: label, onclick: () => { show(i); detent(); change(i); } }));
    const el = h("div", { class: "segmented" }, ...buttons);
    const show = (value: number) => buttons.forEach((b, i) => lit(b, i === value));
    return { el, buttons, show };
}

/** Does `act` only when held: nothing that interrupts the instrument happens by a stray touch. */
export function holdButton(symbol: IconName, title: string, act: () => void, caption?: string, ms = 700): HTMLButtonElement {
    const b = key(symbol, `${title} · ${t("Hold")}`, undefined, caption, "hold");
    b.style.setProperty("--hold", `${ms}ms`);
    let timer: number | undefined;
    const stop = () => { clearTimeout(timer); timer = undefined; b.classList.remove("holding"); };
    const start = () => {
        if (timer !== undefined) return;
        b.classList.add("holding");
        timer = window.setTimeout(() => { stop(); act(); }, ms);
    };
    b.onpointerdown = start;
    b.onpointerup = b.onpointerleave = b.onpointercancel = stop;
    b.onkeydown = e => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); e.stopPropagation(); if (!e.repeat) start(); } };
    b.onkeyup = stop;
    b.oncontextmenu = e => e.preventDefault(); // a long press is the holding
    return b;
}

/** A part of the control deck: its name as printed on a front panel, its controls. */
export function sheet(name: string, symbol: IconName, title: string, close: () => void, ...content: Child[]): HTMLElement {
    const s = h("section", { class: "sheet" },
        h("h2", {}, icon(symbol), h("span", { textContent: title }), key("close", t("Close"), close, undefined, "shut")), ...content);
    s.dataset.sheet = name;
    return s;
}

export function download(name: string, data: BlobPart, type = "application/octet-stream"): void {
    const url = URL.createObjectURL(new Blob([data], { type }));
    h("a", { href: url, download: name }).click();
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
