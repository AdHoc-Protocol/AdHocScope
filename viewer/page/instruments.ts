// Which instrument the screen is of: the one it served last, else the one of the drivers' first link. The screen is
// built of that instrument's constants before anything connects, so another one answering - or a file another one
// wrote - loads the page anew as its screen.
// Imported before everything else of the page: what it names is read while the other modules are made.

import { drivers } from "../core/drivers/index.ts";
import { useProfile } from "../core/panel.ts";
import { instruments, instrumentOf, type Instrument } from "../../common/typescript/core/instrument.ts";
import type { Device, Driver, Line, Port } from "../core/device.ts";
import { h } from "./ui";
import { fresh, load, save } from "../core/kept.ts";

const linkIds: number[] = drivers.flatMap(d => [...d.links]);
const driverOf = (link: number): Driver => drivers.find(d => d.links.includes(link))!;

function saved(): number {
    const asked = new URLSearchParams(location.search).get("instrument"); // a link to the screen of one
    if (asked) {
        const found = linkIds.find(id => instrumentOf(id)?.INSTRUMENT.toLowerCase() === asked.toLowerCase());
        if (found !== undefined) return found;
    }
    const kept = load("Instrument")?.instrument, last = linkIds.find(id => instrumentOf(id)?.INSTRUMENT === kept);
    if (last !== undefined) return last;
    return linkIds.find(id => instrumentOf(id)?.INSTRUMENT === "STM32G431") ?? linkIds[0];
}

/** The link of the screen. */
export const current = saved();

/** A device of the screen's instrument, not connected. */
export const create = (): Device => driverOf(current).create(current);

export const first: Device = create();
useProfile(first.profile);

/** How the screen's instrument is reached besides the gateway. */
export const usbOf = () => { const list = driverOf(current).usb?.filter(u => u.link === undefined || u.link === current); return list?.length ? list : undefined; };
export const serialOf = () => driverOf(current).serial;

/** The boards of every instrument that has a USB cable of its own, with the link of each: what the USB key asks for. */
export const usbBoards = drivers.flatMap(d => (d.usb ?? []).map(u => ({ vendorId: u.vendorId, productId: u.productId, link: u.link ?? d.links[0] })));

export const nameOfLink = (id: number): string | undefined => linkIds.includes(id) ? instrumentOf(id)?.INSTRUMENT : undefined;

export const linkOfInstrument = (instrument: Instrument): number => linkIds.find(id => instrumentOf(id) === instrument) ?? current;

// ------------------------------------------------------------------------------------------------ switching

const DB = "adhocscope", STORE = "carried";

function database(): Promise<IDBDatabase> {
    return new Promise((opened, failed) => {
        const request = indexedDB.open(DB, 1);
        request.onupgradeneeded = () => request.result.createObjectStore(STORE);
        request.onsuccess = () => opened(request.result);
        request.onerror = () => failed(request.error);
    });
}

async function transaction<T>(act: (store: IDBObjectStore) => IDBRequest<T>): Promise<T> {
    const db = await database();
    try {
        return await new Promise<T>((done, failed) => {
            const t = db.transaction(STORE, "readwrite"), request = act(t.objectStore(STORE));
            t.oncomplete = () => done(request.result);
            t.onerror = () => failed(t.error);
        });
    } finally { db.close(); }
}

/** Makes the screen that of another instrument: the page is loaded anew. `file` - a data file it then opens. */
export function switchTo(link: number, file?: Uint8Array): void {
    if (link === current) return;
    void (async () => {
        const pack = fresh("Instrument");
        pack.instrument = instrumentOf(link)!.INSTRUMENT;
        if (!save("Instrument", pack)) return; // without it the page would come back as it was, and switch again
        if (file) await transaction(store => store.put(file, "file")).catch(() => { });
        const url = new URL(location.href);
        url.searchParams.delete("instrument");
        location.replace(url);
    })();
}

/** The file the screen was switched for, once. */
export async function carried(): Promise<Uint8Array | undefined> {
    try {
        const file = await transaction<Uint8Array | undefined>(store => store.get("file"));
        if (file) await transaction(store => store.delete("file"));
        return file;
    } catch { return undefined; }
}

/** `port` with an ear for the greeting: the first byte names the link, and another instrument than the screen's takes
    the screen over. */
export function sniffing(port: Port): Port {
    return {
        greets: port.greets,
        async open(receive, gone): Promise<Line> {
            let heard = false;
            return port.open(bytes => {
                if (!heard && bytes.length) {
                    heard = true;
                    const id = bytes[0];
                    if (id !== current && linkIds.includes(id)) { switchTo(id); return; }
                }
                receive(bytes);
            }, gone);
        },
    };
}

/** The list of instruments, for the screen that has none connected. */
export function chooser(title: string): HTMLSelectElement {
    const select = h("select", { title, ariaLabel: title },
        ...instruments.map(([Link, of]) => h("option", { value: String(new Link().id), textContent: of.INSTRUMENT })));
    for (const option of select.options) option.hidden = !linkIds.includes(+option.value);
    select.value = String(current);
    select.onchange = () => switchTo(+select.value);
    return select;
}
