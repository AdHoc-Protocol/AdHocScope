// The instrument in a browser over Web Serial: Chrome and Edge on a computer. For the instruments whose cable is a
// serial port ( CDC or a USB-UART bridge ); the bytes are those of the link, nothing is added.

import type { Line, Port } from "./device.ts";

interface SerialPortLike {
    readonly readable: ReadableStream<Uint8Array> | null;
    readonly writable: WritableStream<Uint8Array> | null;
    open(options: { baudRate: number; bufferSize?: number }): Promise<void>;
    close(): Promise<void>;
    setSignals(signals: { dataTerminalReady?: boolean; break?: boolean }): Promise<void>;
    getInfo(): { usbVendorId?: number; usbProductId?: number };
}
interface SerialLike {
    getPorts(): Promise<SerialPortLike[]>;
    requestPort(options?: { filters: { usbVendorId: number; usbProductId: number }[] }): Promise<SerialPortLike>;
}

const serial = () => (navigator as unknown as { serial?: SerialLike }).serial;

export const available = (): boolean => !!serial();
/** The devices whose ports are of the instrument: another one's is not to be opened. None given: any port. */
export type Ids = readonly { vendorId: number; productId: number }[] | undefined;

const allowed = async (usb: Ids): Promise<SerialPortLike[]> => (await serial()!.getPorts()).filter(p => {
    const info = p.getInfo();
    return !usb || usb.some(u => info.usbVendorId === u.vendorId && info.usbProductId === u.productId);
});
/** Whether the user has allowed a port of the instrument. */
export const known = async (usb?: Ids): Promise<boolean> => (await allowed(usb)).length > 0;
export const pick = async (usb?: Ids): Promise<void> => {
    await serial()!.requestPort(usb && { filters: usb.map(u => ({ usbVendorId: u.vendorId, usbProductId: u.productId })) });
};

export async function serialPort(baudRate: number, usb?: Ids): Promise<Port | undefined> {
    const ports = await allowed(usb), port = ports[ports.length - 1];
    if (!port) return undefined;
    return {
        async open(receive, gone): Promise<Line> {
            const options = { baudRate, bufferSize: 1 << 16 };
            // an instrument now and then refuses the line setting for some milliseconds: open once more before telling
            await port.open(options).catch(async () => { await new Promise(r => setTimeout(r, 50)); await port.open(options); });
            let closed = false, heard = false, begun = false;
            const reader = port.readable!.getReader(), writer = port.writable!.getWriter();
            const lost = (e: unknown) => { if (!closed) gone((e as Error).message); };
            const read = (async () => {
                try {
                    for (;;) {
                        const r = await reader.read();
                        if (r.done) break;
                        if (!begun) continue; // of the session before this one
                        heard = true;
                        receive(r.value);
                    }
                } catch (e) { lost(e); }
            })();
            // The session begins anew, whatever the instrument was doing: a UART takes the end of a break for it, a
            // CDC port the terminal that gets ready. What still arrives of the former one is read away first: a plain
            // stream has no other way to find where a pack begins. The instrument waits 50 ms or more before it speaks.
            const pause = () => new Promise(r => setTimeout(r, 30));
            const restart = async () => {
                begun = false;
                await port.setSignals({ dataTerminalReady: false, break: true }).catch(() => { });
                await pause();
                await port.setSignals({ break: false }).catch(() => { });
                await pause();
                begun = true;
                await port.setSignals({ dataTerminalReady: true }).catch(() => { }); // some firmwares talk only to a ready terminal
            };
            await restart();
            // nothing heard: the instrument was starting, or missed it
            setTimeout(() => { if (!heard && !closed) void restart(); }, 1500);
            return {
                send: bytes => { writer.write(bytes).catch(lost); },
                async close(): Promise<void> {
                    closed = true;
                    await reader.cancel().catch(() => { });
                    await read;
                    reader.releaseLock();
                    writer.releaseLock();
                    await port.close().catch(() => { });
                },
            };
        },
    };
}
