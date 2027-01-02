// The instrument in a browser, over WebUSB: Chrome and Edge, on a computer and on an Android phone.

import type { Line, Port } from "./device.ts";

/** The devices of an instrument, as its driver names them. */
export type UsbIds = readonly { vendorId: number; productId: number; out?: number }[]; // out: the bulk OUT endpoint, 2 if not said
const IN = 1, OUT = 2, FLIGHT = 8, OPEN = 1, REST = 2;   // requests of the instrument ( firmware/src/usb.h )

const sleep = (ms: number) => new Promise<void>(r => setTimeout(r, ms));

// ------------------------------------------------------------------------------------------------ the browser's types

interface UsbDeviceLike {
    readonly vendorId: number; readonly productId: number; readonly serialNumber?: string; readonly configuration: unknown;
    open(): Promise<void>;
    close(): Promise<void>;
    selectConfiguration(value: number): Promise<void>;
    claimInterface(n: number): Promise<void>;
    clearHalt(direction: "in" | "out", endpoint: number): Promise<void>;
    controlTransferOut(setup: { requestType: "vendor"; recipient: "interface"; request: number; value: number; index: number }): Promise<unknown>;
    transferIn(endpoint: number, length: number): Promise<{ data?: DataView; status?: string }>;
    transferOut(endpoint: number, data: Uint8Array): Promise<unknown>;
}
interface UsbLike {
    getDevices(): Promise<UsbDeviceLike[]>;
    requestDevice(options: { filters: { vendorId: number; productId: number }[] }): Promise<UsbDeviceLike>;
}

const usb = () => (navigator as unknown as { usb?: UsbLike }).usb;

/** How this browser reaches a cable; undefined: it does not. */
export const kind = (): "usb" | undefined => usb() ? "usb" : undefined;

/** The instruments the user has allowed before and that are plugged in. */
const allowed = async (ids: UsbIds) => (await usb()!.getDevices()).filter(d => ids.some(i => i.vendorId === d.vendorId && i.productId === d.productId));

// ------------------------------------------------------------------------------------------------ the line

function usbPort(first: UsbDeviceLike, ids: UsbIds): Port {
    let device = first;
    return {
        async open(receive, gone): Promise<Line> {
            // the instrument may have left the bus and come back: it is a new object then
            device = (await allowed(ids)).find(d => d.serialNumber === device.serialNumber) ?? device;
            await device.open();
            if (!device.configuration) await device.selectConfiguration(1);
            await device.claimInterface(0);
            const out = ids.find(i => i.vendorId === device.vendorId && i.productId === device.productId)?.out ?? OUT;
            // the pipes are not reset: the system does not always turn its own packet parity back with the device's
            const ask = (request: number, value: number) => device.controlTransferOut({ requestType: "vendor", recipient: "interface", request, value, index: 0 });
            await ask(OPEN, 0);                                 // the instrument starts a session anew, whatever was left
            await sleep(30);
            await ask(OPEN, 1);                                 // the session first, the reads after it, as in tools/pipe.c

            let closed = false, resting = false, more: (() => void) | undefined, drained: (() => void) | undefined;
            const lost = (e: unknown) => { if (!closed) gone((e as Error).message); };
            // several reads wait at once, so the instrument is not held between two of them; they end in the order
            // they were asked in
            const flying: ReturnType<UsbDeviceLike["transferIn"]>[] = [];
            const fill = () => {
                while (!closed && !resting && flying.length < FLIGHT) {
                    const t = device.transferIn(IN, 4096);
                    t.catch(() => { });
                    flying.push(t);
                }
                more?.();
            };
            void (async () => {
                try {
                    fill();                                     // before the loop: it takes the oldest of the reads
                    while (!closed) {
                        if (!flying.length) {                   // a rest: all the reads have ended
                            drained?.();
                            await new Promise<void>(r => { more = r; });
                            more = undefined;
                            continue;
                        }
                        const r = await flying.shift()!;
                        if (closed) return;
                        if (r.status !== undefined && r.status !== "ok") {
                            await device.clearHalt("in", IN);   // halted by an error: both ends start anew
                            throw new Error("the USB pipe stalled");
                        }
                        fill();
                        const d = r.data;
                        if (d?.byteLength) receive(new Uint8Array(d.buffer, d.byteOffset, d.byteLength));
                    }
                } catch (e) { lost(e); }
            })();
            let tail: Promise<unknown> = Promise.resolve();     // sends and rests, one after another
            return {
                send: bytes => { tail = tail.then(() => device.transferOut(out, bytes)).catch(lost); },
                rest: ms => {
                    const done = tail.then(async () => {
                        if (closed) return;
                        resting = true;
                        try {
                            const empty = new Promise<void>(r => { drained = r; });
                            await ask(REST, ms);                // the instrument ends the reads that wait
                            await Promise.race([empty, sleep(300)]);
                            drained = undefined;
                            await sleep(ms + 15);               // it works, and is back within ms + 10
                        } finally { resting = false; fill(); }
                    });
                    tail = done.catch(lost);
                    return tail as Promise<void>;
                },
                close: () => {
                    closed = true;
                    more?.();
                    return tail.then(() => ask(OPEN, 0)).catch(() => { }).then(() => device.close()).catch(() => { });
                },
            };
        },
    };
}

// ------------------------------------------------------------------------------------------------ choosing

/** The browser's window of the boards that are plugged in; gives the one chosen. Rejects with NotFoundError when the
    window is closed. */
export async function pick(ids: UsbIds): Promise<{ vendorId: number; productId: number }> {
    return usb()!.requestDevice({ filters: ids.map(i => ({ vendorId: i.vendorId, productId: i.productId })) });
}

/** The instrument the user has allowed before, if it is plugged in. */
export async function known(ids: UsbIds): Promise<Port | undefined> {
    if (!usb()) return undefined;
    const device = (await allowed(ids))[0];
    return device && usbPort(device, ids);
}
