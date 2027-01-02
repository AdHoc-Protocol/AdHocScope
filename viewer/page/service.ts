// What an instrument does besides measuring ( device.service ): its keys, the picture of its screen, the files of its
// drive, its commands and settings, its report and its firmware. The same sections for every instrument, each there
// when the driver gives that part.

import type { Command, Device, Field, InstrumentFile, Network, ScreenPicture, Service, Setting } from "../core/device.ts";
import { download, h, holdButton, key, named, si, t, typed } from "./ui";
import { clientWords } from "./restore.ts";
import type { IconName } from "./icons";

/** A part of the system sheet: folded, under its name. */
export interface Section { name: string; symbol: IconName; title: string; content: Node[] }

export interface Cable {
    release(): Promise<void>;   // the page lets go of the running instrument
    reconnect(): void;          // and takes it again after an update
}

export interface InstrumentService {
    /** The commands, for the section of the instrument itself. */
    commands: Node[];
    /** The settings that stand with the trigger. */
    trigger: Node[];
    sections: Section[];
    /** The instrument told something: the values shown are read again. */
    refresh(): void;
}

/** The symbols of the commands, by their names. */
const SYMBOLS: Readonly<Record<string, IconName>> = { "Zero calibration": "zero", "Clear the zero calibration": "trash", "Save settings": "save", "Reset settings": "reset", "Beep": "beep", "Power off": "power", "Set the clock": "clock", "Hardware zero calibration": "zero", "5 V calibration": "zero", "Cancel the zero calibration": "close", "Reset statistics": "refresh", "Auto set in the instrument": "run", "Read the record memory": "record", "Self calibration": "zero", "Restore factory calibration": "reset" };
const note = (text: string) => h("p", { class: "note", textContent: text });

/** A key that acts when it is pressed and again and again while it is held, at the pace of the instrument's own keys. */
function repeating(b: HTMLButtonElement, act: () => void): void {
    let timer: number | undefined;
    const stop = () => { clearTimeout(timer); timer = undefined; };
    const again = (ms: number) => { timer = window.setTimeout(() => { if (b.isConnected) { act(); again(80); } }, ms); };
    b.onpointerdown = e => { if (e.button) return; stop(); act(); again(400); };
    b.onpointerup = b.onpointercancel = b.onpointerleave = stop;
    b.oncontextmenu = e => e.preventDefault(); // a held finger would open it, and the release would go there
    b.onclick = e => { if (!e.detail) act(); }; // the keyboard: a pointer has acted already
}
const words = (e: unknown) => t((e as Error).message);

/** Asks before something of the instrument is changed, `what` says what and with which values. A dialog of the page:
    the browser's own would stop the page, and the instrument with it. */
function agreed(what: string, values: readonly string[]): Promise<boolean> {
    return new Promise(answer => {
        let yes = false;
        const button = (word: string, act: () => void) => h("button", { type: "button", class: "key", textContent: t(word), onclick: () => { act(); box.close(); } });
        const box: HTMLDialogElement = h("dialog", {}, h("h4", {}, t("Change the instrument?")), note(what), ...values.map(note),
            h("div", { class: "keys" }, button("Send", () => yes = true), button("Cancel", () => { })));
        box.onclose = () => { box.remove(); answer(yes); };
        document.body.append(box);
        box.showModal();
    });
}

/** A field of a command: its row and what is in it, the value and the words for it. */
function fieldOf(f: Field): { row: HTMLElement; read(): Promise<[value: number | string | Uint8Array | undefined, said: string]> } {
    const labelled = (control: HTMLElement) => {
        named(control, t(f.name));
        return h("label", { class: "keys" }, h("span", { textContent: t(f.name) }), control);
    };
    if ("options" in f) {
        const select = h("select", {}, ...f.options.map((o, i) => h("option", { value: String(i), textContent: t(o) })));
        return { row: labelled(select), read: async () => [+select.value, t(f.options[+select.value])] };
    }
    if ("file" in f) {
        const chosen = h("input", { type: "file", accept: f.file });
        return {
            row: labelled(chosen),
            read: async () => {
                const file = chosen.files?.[0];
                if (!file) throw new Error("Choose file");
                return [new Uint8Array(await file.arrayBuffer()), `${file.name} · ${file.size}`];
            },
        };
    }
    if ("text" in f) {
        const box = h("input", { type: "text", maxLength: f.text, spellcheck: false, autocomplete: "off" });
        return { row: labelled(box), read: async () => [box.value.trim(), box.value.trim() || "—"] };
    }
    const box = h("input", { type: "number", class: "volts hz", min: String(f.min), max: String(f.max), step: "1" });
    return {
        row: labelled(box),
        read: async () => {
            const n = Number(box.value);
            if (box.value.trim() === "" || !Number.isInteger(n) || n < f.min || n > f.max) throw new Error("Wrong value");
            return [n, String(n)];
        },
    };
}

/** `device` - the one of the screen now: it is made anew for each connection, what it can is that of its instrument. */
export function instrumentService(device: () => Device, cable: Cable, toast: (text: string, bad?: boolean) => void): InstrumentService {
    const service = device().service, sections: Section[] = [], commands: Node[] = [], trigger: Node[] = [], shown: (() => void)[] = [];
    if (!service) return { commands, trigger, sections, refresh() { } };
    /** The part of the instrument that is there now; the demonstration has none. */
    const now = <K extends keyof Service>(part: K): NonNullable<Service[K]> => {
        const it = device().service?.[part];
        if (!it) throw new Error("Disconnected");
        return it as NonNullable<Service[K]>;
    };

    /** One job at a time of a key; a refusal is said, `done` too. */
    async function run(button: HTMLButtonElement, job: () => Promise<void> | void, done?: string): Promise<void> {
        button.disabled = true;
        try {
            await job();
            if (done) toast(t(done));
        } catch (e) {
            toast(words(e), true);
        }
        button.disabled = false;
    }

    // ---- commands

    if (service.actions?.length) {
        const meanwhile: Node[] = []; // what is said while an action that takes long runs
        const keys = service.actions.map((a, i) => {
            const symbol = SYMBOLS[a.name] ?? "tools";
            let act = () => now("actions")[i]!.run();
            const running = a.running;
            if (running) {
                const progress = h("progress", { max: 1 }), box = h("div", { hidden: true }, note(t(running)), progress);
                meanwhile.push(box);
                act = async () => {
                    progress.removeAttribute("value"); // no share of it is known yet
                    box.hidden = false;
                    toast(t(running));
                    try { await now("actions")[i]!.run(share => progress.value = share); }
                    finally { box.hidden = true; }
                };
            }
            const b: HTMLButtonElement = a.hold
                ? holdButton(symbol, t(a.name), () => void run(b, act, "Done"), t(a.name))
                : key(symbol, t(a.name), () => void run(b, act, "Done"), t(a.name));
            return b;
        });
        commands.push(h("div", { class: "keys" }, ...keys), ...meanwhile, ...service.actions.flatMap(a => a.note ? [note(t(a.note))] : []));
    }

    // ---- the keys of the instrument

    const front = service.keys;
    if (front) {
        const keys = front.names.map((name, i) => {
            const b = named(h("button", { type: "button", class: "key", textContent: name }), name);
            const press = (long: boolean) => { try { now("keys").press(i, long); } catch (e) { toast(words(e), true); } };
            if (front.repeats?.has(i)) repeating(b, () => press(false));
            else if (!front.long) b.onclick = () => press(false);
            else {
                let timer: number | undefined, held = false;
                const end = () => { clearTimeout(timer); timer = undefined; };
                b.onpointerdown = () => { held = false; timer = window.setTimeout(() => { held = true; b.classList.add("holding"); press(true); }, 700); };
                b.onpointerup = b.onpointercancel = b.onpointerleave = () => { end(); b.classList.remove("holding"); };
                b.onclick = () => { if (!held) press(false); }; // the keyboard comes here too
            }
            return b;
        });
        sections.push({
            name: "keys", symbol: "keys", title: t("Instrument keys"),
            content: [h("div", { class: "keys" }, ...keys), ...front.long ? [note(t("Keep a key down for its long press."))] : []],
        });
    }

    // ---- the picture of its screen

    if (service.screen) {
        const canvas = h("canvas", { class: "instrument-screen", hidden: true });
        const save = key("download", t("Save"), () => canvas.toBlob(blob => { if (blob) download("instrument-screen.png", blob, "image/png"); }), t("Save"));
        save.hidden = true;
        const draw = async (picture: ScreenPicture) => {
            const c = canvas.getContext("2d")!;
            if ("file" in picture) {
                const image = await createImageBitmap(new Blob([picture.file as BlobPart], { type: picture.type }));
                canvas.width = image.width;
                canvas.height = image.height;
                c.drawImage(image, 0, 0);
            } else {
                const { width, height, rgb565 } = picture;
                canvas.width = width;
                canvas.height = height;
                const data = c.createImageData(width, height), out = data.data;
                for (let i = 0, o = 0; i < width * height; i++, o += 4) {
                    const p = rgb565[i]!;
                    out[o] = (p >> 11) * 527 + 23 >> 6;
                    out[o + 1] = (p >> 5 & 63) * 259 + 33 >> 6;
                    out[o + 2] = (p & 31) * 527 + 23 >> 6;
                    out[o + 3] = 255;
                }
                c.putImageData(data, 0, 0);
            }
            canvas.hidden = save.hidden = false;
        };
        const take = key("camera", t("Take a picture"), () => void run(take, async () => draw(await now("screen")())), t("Take a picture"));
        sections.push({ name: "screen", symbol: "camera", title: t("Instrument screen"), content: [h("div", { class: "keys" }, take, save), canvas] });
    }

    // ---- the files of its drive

    const files = service.files;
    if (files) {
        const list = h("div", { class: "instrument-files" }), free = note("");
        const show = async () => {
            const told = await now("files").list();
            list.replaceChildren(...told.files.map(row), ...told.files.length ? [] : [note(t("No files"))],
                ...told.older ? [note(t("There are older files"))] : []);
            free.textContent = told.free === undefined ? "" : `${t("Free")}: ${si(told.free, "B", 3)}`;
        };
        const row = (file: InstrumentFile) => {
            const get: HTMLButtonElement | undefined = files.read && key("download", `${t("Download")}: ${file.name}`,
                () => void run(get!, async () => download(file.name, await now("files").read!(file) as BlobPart)));
            const drop: HTMLButtonElement = holdButton("trash", `${t("Delete")}: ${file.name}`,
                () => void run(drop, async () => { await now("files").remove(file); await show(); }));
            return h("div", { class: "keys" }, h("span", { textContent: file.name }), h("span", { class: "gap" }),
                h("output", { textContent: si(file.bytes, "B", 3) }), ...get ? [get] : [], drop);
        };
        const refresh = key("refresh", t("Refresh the list"), () => void run(refresh, show), t("Refresh the list"));
        const saves = (files.save ?? []).map((s, i) => {
            const b: HTMLButtonElement = key("save", `${t("Save to the instrument")}: ${t(s.name)}`, () => void run(b, async () => { await now("files").save![i]!.run(); await show(); }, "Done"), t(s.name));
            return b;
        });
        sections.push({
            name: "files", symbol: "drive", title: t("Files on the instrument"),
            content: [...saves.length ? [note(t("Save to the instrument")), h("div", { class: "keys" }, ...saves)] : [], h("div", { class: "keys" }, refresh), list, free],
        });
    }

    // ---- its own screen, sound and power

    if (service.settings) {
        const host = h("div"), beside = h("div"), built = new Map<string, (s: Setting) => void>();
        const build = (s: Setting) => {
            let told = s, control: HTMLInputElement | HTMLSelectElement, show: (s: Setting) => void;
            const row = h("div"), why = note("");
            (s.place === "trigger" ? beside : host).append(row);
            /** What every kind of setting shows of its state. */
            const state = (v: Setting) => {
                told = v;
                row.hidden = !!v.hidden;
                why.textContent = v.why ? t(v.why) : "";
            };
            if ("entry" in s) {
                const box = typed(t(s.name), s.entry, v => told.set(v));
                row.append(box.el, why);
                built.set(s.name, v => { state(v); box.show(v.value); });
                return;
            }
            if ("options" in s) {
                const select = h("select", {}, ...s.options.map((o, i) => h("option", { value: String(i), textContent: t(o) })));
                select.onchange = () => told.set(+select.value);
                show = v => { select.value = v.value === undefined ? "" : String(v.value); };
                control = select;
                const options = [...select.options];
                built.set(`${s.name} off`, v => options.forEach((o, i) => o.disabled = !!v.off?.includes(i)));
            } else if ("toggle" in s) {
                const box = h("input", { type: "checkbox" });
                box.onchange = () => told.set(box.checked ? 1 : 0);
                show = v => { box.checked = !!v.value; };
                control = box;
            } else {
                const range = h("input", { type: "range", min: String(s.min), max: String(s.max), step: "1" }), said = h("output");
                const say = () => { said.textContent = `${range.value}${s.unit ?? ""}`; };
                range.oninput = () => { say(); told.set(+range.value); };
                show = v => { range.value = String(v.value ?? s.min); say(); if (v.value === undefined) said.textContent = "—"; };
                control = range;
                row.append(h("label", { class: "keys" }, h("span", { textContent: t(s.name) }), range, said));
            }
            if (!("min" in s)) row.append(h("label", { class: "keys" }, h("span", { textContent: t(s.name) }), control));
            row.append(why);
            named(control, t(s.name));
            built.set(s.name, v => {
                state(v);
                built.get(`${s.name} off`)?.(v);
                control.disabled = v.value === undefined;
                if (document.activeElement !== control) show(v);
            });
        };
        shown.push(() => {
            for (const s of device().service?.settings?.() ?? []) {
                if (!built.has(s.name)) build(s);
                built.get(s.name)!(s);
            }
        });
        sections.push({ name: "settings", symbol: "brightness", title: t("Instrument settings"), content: [host] });
        trigger.push(beside);
    }

    // ---- its LAN

    const lan = service.network;
    if (lan) {
        const dotted = (v: number) => [v >>> 24, v >>> 16 & 255, v >>> 8 & 255, v & 255].join(".");
        const address = (text: string): number | undefined => {
            const parts = text.trim().split(".");
            return parts.length === 4 && parts.every(p => /^\d{1,3}$/.test(p) && +p < 256) ? parts.reduce((a, p) => a * 256 + +p, 0) : undefined;
        };
        const field = (name: string) => {
            const box = h("input", { type: "text", spellcheck: false, autocomplete: "off" });
            named(box, t(name));
            return { box, row: h("label", { class: "keys" }, h("span", { textContent: t(name) }), box) };
        };
        const ip = field("IP address"), mask = field("Netmask"), gate = field("Default gateway"), port = field("Port"), mac = field("MAC address");
        const enabled = h("input", { type: "checkbox" });
        named(enabled, "LAN");
        // the rows an instrument does not tell are hidden: a name, DHCP and a web server are not of every LAN
        const owner = field("Name in the network");
        owner.box.maxLength = 63; // the instrument keeps 63 bytes of UTF-8, cuts the rest and tells what it kept
        const check = (name: string) => {
            const box = h("input", { type: "checkbox" });
            named(box, t(name));
            return { box, row: h("label", { class: "check" }, box, h("span", { textContent: t(name) })) };
        };
        const dhcp = check("Address from the DHCP server"), web = check("Web server: the viewer page and WebSocket");
        const webAt = note("");
        const inEffect = note(""), foundAs = note(""), others = note("");
        const macText = (m: Uint8Array) => [...m].map(b => b.toString(16).padStart(2, "0")).join(":");
        let edited = false;
        for (const c of [ip.box, mask.box, gate.box, port.box, mac.box, enabled, dhcp.box, web.box]) c.oninput = () => { edited = true; };
        // the instrument takes a name at once, unlike the rest: Enter or leaving the field sends it, without Apply
        owner.box.onchange = () => {
            const told = now("network").told(), name = owner.box.value.trim();
            if (told?.name === undefined || name === told.name) return;
            try { now("network").set({ name }); toast(t("Sent")); }
            catch (e) { toast(words(e), true); }
        };
        const apply = holdButton("save", t("Apply"), () => {
            try {
                const want: Network = { enabled: enabled.checked, address: address(ip.box.value), mask: address(mask.box.value), gateway: address(gate.box.value), port: +port.box.value };
                const bytes = mac.box.value.trim().split(/[:-]/);
                if (bytes.length !== 6 || !bytes.every(b => /^[0-9a-f]{2}$/i.test(b)) || want.address === undefined || want.mask === undefined
                    || want.gateway === undefined || !Number.isInteger(want.port) || want.port! < 1 || want.port! > 65535) throw new Error("Wrong value");
                want.mac = Uint8Array.from(bytes, b => parseInt(b, 16));
                const told = now("network").told()!;
                if (told.name !== undefined) want.name = owner.box.value.trim();
                if (told.dhcp !== undefined) want.dhcp = dhcp.box.checked;
                if (told.web !== undefined) want.web = web.box.checked;
                // the name and the web server are taken at once, the rest by the next start
                const later = want.enabled !== (told.enabled !== false) || want.address !== told.address || want.mask !== told.mask
                    || want.gateway !== told.gateway || want.port !== told.port || want.dhcp !== told.dhcp
                    || macText(want.mac) !== (told.mac ? macText(told.mac) : "");
                now("network").set(want);
                edited = false;
                toast(later ? t("Takes effect after a restart of the instrument.") : t("Sent"));
            } catch (e) { toast(words(e), true); }
        }, t("Apply"));
        shown.push(() => {
            const n = device().service?.network?.told();
            apply.disabled = !n;
            // who else is connected is shown whatever is being edited above
            const who = n?.others;
            others.hidden = who === undefined;
            others.textContent = !who ? "" : !who.length ? t("No other connection to the instrument")
                : `${t("Other connections to the instrument")}: ${who.map(clientWords).join(" · ")}`;
            if (!n || edited) return;
            const put = (box: HTMLInputElement, v: string) => { if (document.activeElement !== box) box.value = v; };
            put(ip.box, n.address === undefined ? "" : dotted(n.address));
            put(mask.box, n.mask === undefined ? "" : dotted(n.mask));
            put(gate.box, n.gateway === undefined ? "" : dotted(n.gateway));
            put(port.box, n.port === undefined ? "" : String(n.port));
            put(mac.box, n.mac ? macText(n.mac) : "");
            enabled.checked = n.enabled !== false;
            owner.row.hidden = n.name === undefined;
            dhcp.row.hidden = n.dhcp === undefined;
            web.row.hidden = n.web === undefined;
            put(owner.box, n.name ?? "");
            dhcp.box.checked = n.dhcp === true;
            web.box.checked = n.web === true;
            // where the two are served, while they are
            const served = n.web === true ? n.now?.address ?? n.address : undefined;
            webAt.hidden = served === undefined;
            if (served !== undefined) webAt.textContent = `http://${dotted(served)}/ · WebSocket: ws://${dotted(served)}/i`;
            const is = n.now;
            const from = is?.origin === "dhcp" ? t("from the DHCP server")
                : is?.origin === "fallback" ? t("the stored one: no DHCP server answered") : t("the stored one");
            inEffect.hidden = is?.origin === undefined;
            inEffect.textContent = is?.origin === undefined ? "" : is.link === false ? t("The network cable is not connected")
                : !is.address ? t("Asking the DHCP server for an address…")
                : [`${t("Address in use")}: ${dotted(is.address)}`, ...is.mask ? [`${t("Netmask")} ${dotted(is.mask)}`] : [],
                    ...is.gateway ? [`${t("Default gateway")} ${dotted(is.gateway)}`] : [], from].join(" · ");
            foundAs.hidden = !is?.hostname;
            foundAs.textContent = is?.hostname ? `${t("Found in the network as")} ${is.hostname}.local` : "";
        });
        sections.push({
            name: "network", symbol: "chip", title: `${t("Network")} · WebSocket`,
            content: [h("label", { class: "keys" }, h("span", { textContent: "LAN" }), enabled), owner.row, web.row, webAt, dhcp.row, ip.row, mask.row, gate.row,
                port.row, mac.row, h("div", { class: "keys end" }, apply), inEffect, foundAs, others,
                note(t("Takes effect after a restart of the instrument."))],
        });
    }

    // ---- its report

    if (service.report) {
        const text = h("pre", { class: "dump", hidden: true });
        const save = key("download", t("Save"), () => download("instrument-report.txt", text.textContent!, "text/plain"), t("Save"));
        save.hidden = true;
        const take = key("info", t("Diagnostics report"), () => void run(take, async () => {
            text.textContent = await now("report")();
            text.hidden = save.hidden = false;
        }), t("Diagnostics report"));
        sections.push({ name: "report", symbol: "info", title: t("Diagnostics report"), content: [h("div", { class: "keys" }, take, save), text] });
    }

    // ---- files made of what it holds

    if (service.downloads?.length) {
        const progress = h("progress", { max: 1, value: 0, hidden: true });
        const rows = service.downloads.flatMap((d, i) => {
            const get: HTMLButtonElement = key("download", `${t("Download")}: ${t(d.name)}`, () => void run(get, async () => {
                progress.value = 0;
                progress.hidden = false;
                try { download(d.file, await now("downloads")[i]!.run(share => progress.value = share) as BlobPart); }
                finally { progress.hidden = true; }
            }));
            return [h("div", { class: "keys" }, h("span", { textContent: t(d.name) }), h("span", { class: "gap" }), get), ...d.note ? [note(t(d.note))] : []];
        });
        sections.push({ name: "downloads", symbol: "download", title: t("Copies from the instrument"), content: [...rows, progress] });
    }

    // ---- the factory adjustment, apart from the rest

    const factory = service.factory;
    if (factory) {
        const stands = note("");
        const blocks = factory.commands.map((c: Command, i) => {
            const fields = (c.fields ?? []).map(fieldOf);
            const send: HTMLButtonElement = key("upload", t(c.name), () => void run(send, async () => {
                const read = await Promise.all(fields.map(f => f.read()));
                if (c.changes && !await agreed(t(c.changes), read.map(([, said], k) => `${t(c.fields![k].name)}: ${said}`))) return;
                await now("factory").commands[i]!.run(read.map(([value]) => value));
                toast(t("Sent"));
            }), t(c.name));
            return fields.length
                ? h("details", { class: "fold" }, h("summary", { textContent: t(c.name) }), ...fields.map(f => f.row), h("div", { class: "keys end" }, send))
                : h("div", { class: "keys" }, send);
        });
        shown.push(() => { stands.textContent = (device().service?.factory?.told?.() ?? []).map(t).join(" "); });
        sections.push({
            name: "factory", symbol: "tools", title: t("Factory adjustment"),
            content: [note(t("These change the calibration of the instrument. Download the calibration first.")), ...blocks, stands],
        });
    }

    // ---- a new firmware over the link

    const firmware = service.firmware;
    if (firmware) {
        let image: Uint8Array | undefined, busy = false;
        const chosen = h("input", { type: "file", accept: ".bin", hidden: true }), chosenText = note("");
        const progress = h("progress", { max: 1, value: 0, hidden: true });
        const update = holdButton("upload", t("Update the instrument…"), () => void start(), t("Update the instrument…"));
        const ready = () => { update.disabled = busy || !image; };
        ready();
        const said = h("div");
        shown.push(() => {
            const lines = device().service?.firmware?.notes?.() ?? [];
            said.replaceChildren(...lines.map(l => note(l.bytes === undefined ? t(l.say) : `${t(l.say)}: ${si(l.bytes, "B")}`)));
        });
        chosen.onchange = async () => {
            const file = chosen.files?.[0];
            if (!file) return;
            const bytes = new Uint8Array(await file.arrayBuffer());
            chosen.value = ""; // the same name again, built anew, is a change too
            const why = device().service?.firmware?.refuse(bytes);
            image = why === undefined ? bytes : undefined;
            const kind = image && device().service?.firmware?.kind?.(image);
            chosenText.textContent = image ? [file.name, ...kind ? [t(kind)] : [], bytes.length].join(" · ") : "";
            if (why !== undefined) toast(t(why), true);
            ready();
        };
        async function start(): Promise<void> {
            if (!image || busy) return;
            busy = true;
            ready();
            progress.hidden = false;
            progress.value = 0;
            try {
                const writing = now("firmware").writing;
                const after = await now("firmware").send(image, share => {
                    if (share >= 1 && progress.value < 1 && writing) toast(t(writing));
                    progress.value = share;
                });
                if (after?.keeps) toast(t("Written and read back"));
                else {
                    toast(t("Installing: the instrument restarts"));
                    await cable.release();
                    setTimeout(() => cable.reconnect(), after?.back ?? 3000);
                }
            } catch (e) {
                toast(`${t("The update failed")}: ${words(e)}`, true);
            }
            busy = false;
            ready();
            progress.hidden = true;
        }
        sections.push({
            name: "firmware", symbol: "chip", title: t("Firmware"),
            content: [note(`${t("Choose the firmware file. The update goes over the link to the instrument.")} (${firmware.file})`),
                said, h("div", { class: "keys" }, key("open", t("Choose file"), () => chosen.click(), t("Choose file")), update), chosen, chosenText, progress],
        });
    }

    return { commands, trigger, sections, refresh: () => { for (const show of shown) show(); } };
}
