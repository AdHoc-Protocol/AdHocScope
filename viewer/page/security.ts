// The encryption of the LAN link of an instrument that can ( Service.security ): how the link is now, one press that makes
// keys and turns it on ( the viewer makes its secret, the instrument its own; only public keys cross the link, so it may
// be the network as well as the USB cable ), turning it off, and the key file that carries the key to another computer.

import type { LinkSecurity } from "../core/device.ts";
import { dropKey, fingerprint, fromKeyFile, keyFile, keyFor, newSecret, publicOf, ready, same, storeKey, storedKeys, type LanKey } from "../core/keys.ts";
import { hex } from "../core/kept.ts";
import { download, h, holdButton, key, t } from "./ui";

export interface SecurityBlock { content: Node[]; refresh(): void }

/** Failures that do not say what the instrument did with the keys. */
const UNKNOWN = ["The instrument does not answer", "Disconnected", "Asked again"];

const told = (print: Uint8Array) => hex(print).match(/.{4}/g)!.join(" ");

/** A page that came over plain http from elsewhere ( an instrument that serves it ) can have been changed on its way,
    and a changed page can take the key that is given to it. */
export function exposedNote(): HTMLParagraphElement {
    const here = ["localhost", "127.0.0.1", "[::1]"].includes(location.hostname);
    return h("p", { class: "note", hidden: location.protocol !== "http:" || here, textContent: t("This page came over the network unprotected: on a network you do not trust, give the key to a copy of the viewer opened from a file") });
}

/** The key file the command line tool reads. */
export function saveKeyFile(of: LanKey): void {
    download(`vds3102-key-${hex(fingerprint(of.instrument)).slice(0, 8)}.json`, keyFile(of), "application/json");
}

/** Takes a key file into this browser; `done` - it is kept now. */
export function keyPicker(toast: (text: string, bad?: boolean) => void, done: (of: LanKey) => void): { el: HTMLInputElement; pick(): void } {
    const el = h("input", { type: "file", accept: ".json", hidden: true });
    el.onchange = async () => {
        const file = el.files?.[0];
        el.value = ""; // the same file opens again
        if (!file) return;
        try {
            await ready();
            const of = fromKeyFile(await file.text());
            if (!storeKey(of)) throw new Error("This browser keeps nothing: the key can not be kept here");
            toast(t("The key is kept in this browser"));
            done(of);
        } catch (e) { toast(t((e as Error).message), true); }
    };
    return { el, pick: () => el.click() };
}

/** `changed` - the keys of the instrument were changed over the network: its link is from now on encrypted or open, and
    the instrument drops the line this viewer is on. */
export function securityBlock(security: () => LinkSecurity | undefined, toast: (text: string, bad?: boolean) => void,
    changed: (encrypted: boolean) => void): SecurityBlock {
    const state = h("p", { class: "note" }), prints = h("p", { class: "note" }), here = h("p", { class: "note" });
    const howNote = h("p", { class: "note", textContent: t("Turning it on makes the keys: there is nothing to type. This browser keeps its key; the buttons below carry it to another computer") });
    const openNote = h("p", { class: "note", textContent: t("On a network you do not trust, someone who can change its traffic could slip in keys of their own: compare the fingerprints over the USB cable") });
    const overLanNote = h("p", { class: "note", textContent: t("These keys were made over the network: updates over the network are refused until keys are made over the USB cable") });
    let working = false;

    async function job(work: () => Promise<void>): Promise<void> {
        if (working) return;
        working = true;
        refresh();
        try { await work(); }
        catch (e) { toast(t((e as Error).message), true); }
        working = false;
        refresh();
    }

    /** New keys for the instrument and this browser. They are kept here before the instrument takes them: it is never
        left with keys nobody holds. */
    const turnOn = () => job(async () => {
        const link = security(), was = link?.told()?.instrument, cable = link?.told()?.cable;
        if (!link) return;
        await ready();
        const secret = newSecret(), instrument = await link.offer(publicOf(secret));
        const made = { secret, instrument, made: Date.now() };
        if (!storeKey(made)) throw new Error("This browser keeps nothing: the key can not be kept here");
        try { await link.commit(instrument); }
        catch (e) {
            if (!UNKNOWN.includes((e as Error).message)) dropKey(made); // refused: the instrument has not got it
            else if (!cable) changed(true);
            throw e;
        }
        const now = link.told()?.instrument;
        if (!now || !same(now, fingerprint(instrument))) throw new Error("The instrument tells of other keys");
        const old = was && keyFor(was);
        if (old) dropKey(old);
        toast(t("Encryption is on: this browser holds the key"));
        if (!cable) changed(true);
    });

    const turnOff = () => job(async () => {
        const link = security(), was = link?.told()?.instrument, cable = link?.told()?.cable;
        if (!link) return;
        await link.clear();
        await ready();
        const old = was && keyFor(was);
        if (old) dropKey(old);
        toast(t("Encryption is off"));
        if (!cable) changed(false);
    });

    const on = key("lock", t("Turn encryption on"), () => void turnOn(), t("Turn encryption on"));
    const anew = holdButton("lock", t("New keys"), () => void turnOn(), t("New keys"));
    const off = holdButton("unlock", t("Turn encryption off"), () => void turnOff(), t("Turn encryption off"));
    const exported = key("save", t("Export the key"), () => {
        const print = security()?.told()?.instrument, of = print ? keyFor(print) : storedKeys()[0];
        if (of) saveKeyFile(of);
    }, t("Export the key"));
    const picker = keyPicker(toast, () => refresh());
    const imported = key("open", t("Import a key"), () => picker.pick(), t("Import a key"));

    const content: Node[] = [state, howNote, prints, here,
        h("div", { class: "keys" }, on, anew, off),
        openNote,
        overLanNote,
        h("div", { class: "keys" }, exported, imported),
        exposedNote(),
        picker.el];

    let loaded = false;
    void ready().then(() => { loaded = true; refresh(); }); // what tells a fingerprint comes with a module of the runtime

    function refresh(): void {
        if (!loaded) return;
        const link = security(), now = link?.told();
        const held = now?.instrument ? keyFor(now.instrument) : undefined;
        state.textContent = !now ? t("Connect the instrument to see how its LAN link is")
            : t(now.lan === "open" ? "LAN link: not encrypted" : now.lan === "encrypted" ? "LAN link: encrypted" : "LAN link: closed, its keys are damaged");
        prints.hidden = !now?.instrument;
        if (now?.instrument) prints.textContent = `${t("Key of the instrument")}: ${told(now.instrument)}`
            + (now.viewer ? ` · ${t("Key of the viewer")}: ${told(now.viewer)}` : "");
        here.hidden = !now?.instrument;
        here.textContent = t(held ? "This browser holds the key" : "This browser has no key of this instrument");
        // whoever is connected may change them: an open network is for everyone on it anyway, an encrypted one is
        // here by its key, and the cable is in the hand
        on.hidden = !now || now.lan === "encrypted";
        anew.hidden = off.hidden = !now || now.lan === "open";
        howNote.hidden = now !== undefined && now.lan !== "open";
        openNote.hidden = !(now?.lan === "open" && !now.cable);
        overLanNote.hidden = !(now?.lan === "encrypted" && now.madeOverLan);
        on.disabled = anew.disabled = off.disabled = working;
        exported.disabled = now?.instrument ? !held : !storedKeys().length;
    }
    return { content, refresh };
}
