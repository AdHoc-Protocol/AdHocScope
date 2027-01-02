// "Firmware" of the System sheet: a file is chosen, and a held key writes it into the board over the USB cable. The
// first time the browser asks which device the boot loader is: a key of its own, when the held one cannot ask.

import { fits, bootLoader, pickBootLoader, toBootLoader, writeFirmware, type Board } from "../core/firmware.ts";
import { h, key, holdButton, t } from "./ui";

export interface Cable {
    release(): Promise<void>;   // the page lets go of the running board
    reconnect(): void;          // and takes it again after the update
}

export function firmwareUpdate(board: Board, cable: Cable, toast: (text: string, bad?: boolean) => void): Node[] {
    let image: Uint8Array | undefined, busy = false;
    const chosen = h("input", { type: "file", accept: ".bin", hidden: true });
    const chosenText = h("p", { class: "note" });
    const progress = h("progress", { max: 1, value: 0, hidden: true });
    const update = holdButton("upload", t("Update the instrument…"), () => void start(), t("Update the instrument…"));
    const boot = key("usb", t("Choose the boot loader"), () => void choose(), t("Choose the boot loader"));
    const bootRow = h("div", { class: "keys end", hidden: true }, boot);
    const ready = () => { update.disabled = busy || !image; boot.disabled = busy || !image; };
    ready();

    chosen.onchange = async () => {
        const file = chosen.files?.[0];
        if (!file) return;
        const bytes = new Uint8Array(await file.arrayBuffer());
        chosen.value = ""; // the same name again, built anew, is a change too
        image = fits(board, bytes) ? bytes : undefined;
        chosenText.textContent = image ? `${file.name} · ${bytes.length}` : "";
        if (!image) toast(t("This is not a firmware of this board"), true);
        ready();
    };

    async function write(device: Parameters<typeof writeFirmware>[1]): Promise<void> {
        busy = true;
        ready();
        progress.hidden = false;
        progress.value = 0;
        try {
            await writeFirmware(board, device, image!, share => progress.value = share);
            bootRow.hidden = true;
            toast(t("Installing: the instrument restarts"));
            cable.reconnect();
        } catch (e) {
            bootRow.hidden = false;
            toast(`${t("The update failed")}: ${(e as Error).message}`, true);
        }
        busy = false;
        ready();
        setTimeout(() => progress.hidden = !busy, 2000);
    }

    async function choose(): Promise<void> {
        if (busy) return;
        let device;
        try { device = await pickBootLoader(board); }
        catch (e) {
            // the list was closed, or the hold of a finger does not count as a press: the key stays
            const name = (e as Error).name;
            if (name !== "NotFoundError" && name !== "SecurityError") toast((e as Error).message, true);
            return;
        }
        await write(device);
    }

    async function start(): Promise<void> {
        if (!image || busy) return;
        if (!("usb" in navigator)) { toast(t("This browser has no WebUSB: use Chrome or Edge"), true); return; }
        busy = true;
        ready();
        // the running board first: a boot loader that is on the bus already may belong to another one
        await cable.release();
        const asked = await toBootLoader(board);
        const device = await bootLoader(board, asked ? 2000 : 0);
        busy = false;
        ready();
        if (device) await write(device);
        else {
            bootRow.hidden = false;
            await choose();
        }
    }

    const note = (text: string) => h("p", { class: "note", textContent: text });
    return [
        note(`${t("Choose the firmware file. The update goes over the USB cable of this computer.")} (${board.file})`),
        h("div", { class: "keys" }, key("open", t("Choose file"), () => chosen.click(), t("Choose file")), update),
        chosen, chosenText, progress, bootRow,
        ...board.help.filter(text => !text.startsWith("The first time, Windows") || /Windows/.test(navigator.userAgent)).map(text => note(t(text))),
    ];
}
