// The instrument in a browser, over WebUSB: Chrome and Edge, on a computer and on an Android phone.

import type { Line, Port } from "./link.ts";

/** Kept equal in firmware/src/usb.h, client-web/usb_pipe.c and tools/dfu.c. */
export const VENDOR = 0x1209, PRODUCT = 0x0003;
const IN = 1, OUT = 2, FLIGHT = 8, OPEN = 1;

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
    transferOut(endpoint: number, data: Uint8Array): Promise<{ status?: string }>;
}
interface UsbLike {
    getDevices(): Promise<UsbDeviceLike[]>;
    requestDevice(options: { filters: { vendorId: number; productId: number }[] }): Promise<UsbDeviceLike>;
}

const usb = () => (navigator as unknown as { usb?: UsbLike }).usb;

/** How this browser reaches a cable; undefined: it does not. */
export const kind = (): "usb" | undefined => usb() ? "usb" : undefined;

/** The instruments the user has allowed before and that are plugged in. */
const allowed = async () => (await usb()!.getDevices()).filter(d => d.vendorId === VENDOR && d.productId === PRODUCT);

// ------------------------------------------------------------------------------------------------ the line

function usbPort(first: UsbDeviceLike): Port {
    let device = first;
    return {
        async open(receive, gone): Promise<Line> {
            // the instrument may have left the bus and come back: it is a new object then
            device = (await allowed()).find(d => d.serialNumber === device.serialNumber) ?? device;
            await device.open();
            if (!device.configuration) await device.selectConfiguration(1);
            await device.claimInterface(0);
            // the pipes are not cleared here: see usb_pipe.c, the packet parity of the two ends would part
            const ask = (request: number, value: number) => device.controlTransferOut({ requestType: "vendor", recipient: "interface", request, value, index: 0 });
            await ask(OPEN, 0);                                 // the instrument starts a session anew, whatever was left
            await sleep(30);
            await ask(OPEN, 1);                                 // the session first, the reads after it, as in usb_pipe.c

            let closed = false;
            const lost = (e: unknown) => { if (!closed) gone((e as Error).message); };
            // several reads wait at once, so the instrument is not held between two of them; they end in the order
            // they were asked in
            const flying: ReturnType<UsbDeviceLike["transferIn"]>[] = [];
            const fill = () => {
                while (!closed && flying.length < FLIGHT) {
                    const t = device.transferIn(IN, 4096);
                    t.catch(() => { });
                    flying.push(t);
                }
            };
            fill();                                             // the loop below takes the oldest: there must be one
            void (async () => {
                try {
                    while (!closed) {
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
            let sent: Promise<unknown> = Promise.resolve();     // the last send: the transfers of an endpoint go in order
            return {
                // transferOut copies the bytes before it returns ( WebUSB ), so the link may fill them again
                send: bytes => {
                    sent = device.transferOut(OUT, bytes).then(r => {
                        if (r.status !== undefined && r.status !== "ok")
                            return device.clearHalt("out", OUT).then(() => { throw new Error("the USB pipe stalled"); });
                    }).catch(lost);
                },
                close: () => {
                    closed = true;
                    // an instrument that does not take bytes any more is not waited for: closing drops what is under way
                    const told = sent.then(() => ask(OPEN, 0)).catch(() => { });
                    return Promise.race([told, sleep(500)]).then(() => device.close()).catch(() => { });
                },
            };
        },
    };
}

// ------------------------------------------------------------------------------------------------ choosing

/** Asks the user for the instrument. Rejects with NotFoundError when the list is closed. */
export async function pick(): Promise<void> {
    await usb()!.requestDevice({ filters: [{ vendorId: VENDOR, productId: PRODUCT }] });
}

/** The instrument the user has allowed before, if it is plugged in. */
export async function known(): Promise<Port | undefined> {
    if (!usb()) return undefined;
    const device = (await allowed())[0];
    return device && usbPort(device);
}
