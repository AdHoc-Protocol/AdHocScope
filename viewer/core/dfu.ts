// A new firmware over WebUSB by DfuSe, the protocol the boot loader in the ROM of an STM32 speaks ( AN3156 ). The
// boot loader of the Blue Pill page speaks it too: this file is the same in both.
//
// The order of the writing keeps a board that can be updated again. The head of the firmware, which holds the vectors,
// is erased first and written last, the vectors after all: what was interrupted never starts. A chip whose boot loader is in its ROM gets a
// stand-in head meanwhile ( `rescue` ), which starts that boot loader by itself.

export interface DfuDevice {
    readonly vendorId: number; readonly productId: number; readonly serialNumber?: string;
    readonly configuration: unknown;
    open(): Promise<void>;
    close(): Promise<void>;
    selectConfiguration(value: number): Promise<void>;
    claimInterface(n: number): Promise<void>;
    selectAlternateInterface(n: number, alternate: number): Promise<void>;
    controlTransferOut(setup: Setup, data?: Uint8Array): Promise<{ status: string; bytesWritten: number }>;
    controlTransferIn(setup: Setup, length: number): Promise<{ status?: string; data?: DataView }>;
}
type Setup = { requestType: "class" | "standard" | "vendor"; recipient: "interface" | "device"; request: number; value: number; index: number };

export interface Flash {
    base: number;              // where the firmware is written
    page: number;              // the smallest unit that is erased
    head: number;              // written last
    rescue?: Uint8Array;       // stands at `base` while the rest is written
}

const DNLOAD = 1, UPLOAD = 2, GETSTATUS = 3, CLRSTATUS = 4, ABORT = 6;
const IDLE = 2, DNLOAD_IDLE = 5, ERROR = 10;
const SET_ADDRESS = 0x21, ERASE = 0x41;

const sleep = (ms: number) => new Promise<void>(r => setTimeout(r, ms));

class Loader {
    private readonly device: DfuDevice;
    transfer = 2048;
    constructor(device: DfuDevice) { this.device = device; }

    private setup(request: number, value: number): Setup {
        return { requestType: "class", recipient: "interface", request, value, index: 0 };
    }
    private async out(request: number, value: number, data?: Uint8Array): Promise<void> {
        const r = await this.device.controlTransferOut(this.setup(request, value), data);
        if (r.status !== "ok") throw new Error("the boot loader refused a request");
    }
    private async status(): Promise<{ code: number; wait: number; state: number }> {
        const r = await this.device.controlTransferIn(this.setup(GETSTATUS, 0), 6);
        const d = r.data;
        if (!d || d.byteLength < 6) throw new Error("the boot loader does not answer");
        return { code: d.getUint8(0), wait: d.getUint32(0, true) >>> 8, state: d.getUint8(4) };
    }

    async idle(): Promise<void> {
        for (let i = 0; i < 10; i++) {
            const { state } = await this.status();
            if (state === IDLE) return;
            await this.out(state === ERROR ? CLRSTATUS : ABORT, 0);
        }
        throw new Error("the boot loader does not come to idle");
    }

    private async download(block: number, data: Uint8Array): Promise<void> {
        await this.out(DNLOAD, block, data);
        for (;;) {
            const s = await this.status();
            if (s.state === DNLOAD_IDLE) return;
            if (s.state === ERROR) throw new Error(`the boot loader reports error ${s.code} ( a protected chip refuses )`);
            await sleep(s.wait || 1);
        }
    }

    private command(code: number, address: number): Promise<void> {
        const c = new Uint8Array(5);
        c[0] = code;
        new DataView(c.buffer).setUint32(1, address, true);
        return this.download(0, c);
    }

    async erase(from: number, to: number, page: number, done: (bytes: number) => void): Promise<void> {
        await this.idle();
        for (let at = from; at < to; at += page) { await this.command(ERASE, at); done(page); }
    }

    /** Writes and reads back. */
    async write(address: number, data: Uint8Array, done: (bytes: number) => void): Promise<void> {
        await this.idle();
        await this.command(SET_ADDRESS, address);
        for (let at = 0, block = 2; at < data.length; at += this.transfer, block++) {
            const part = data.subarray(at, at + this.transfer);
            await this.download(block, part);
            done(part.length);
        }
        await this.idle();
        await this.command(SET_ADDRESS, address);
        await this.idle();
        for (let at = 0, block = 2; at < data.length; at += this.transfer, block++) {
            const n = Math.min(this.transfer, data.length - at);
            const r = await this.device.controlTransferIn(this.setup(UPLOAD, block), n);
            const back = r.data;
            if (!back || back.byteLength !== n) throw new Error("the flash cannot be read back");
            for (let i = 0; i < n; i++) if (back.getUint8(i) !== data[at + i]) throw new Error("what is read back differs");
            done(n);
        }
        await this.idle();
    }

    /** Starts the firmware: the boot loader leaves the bus. */
    async leave(address: number): Promise<void> {
        await this.idle();
        await this.command(SET_ADDRESS, address);
        await this.idle();
        try {
            await this.out(DNLOAD, 0);
            await this.status();
        } catch { /* it may be gone already */ }
    }

    /** wTransferSize of the DFU functional descriptor. */
    async readTransferSize(): Promise<void> {
        const r = await this.device.controlTransferIn({ requestType: "standard", recipient: "device", request: 6, value: 0x0200, index: 0 }, 512);
        const d = r.data;
        if (!d) return;
        for (let i = 0; i + 7 <= d.byteLength && d.getUint8(i); i += d.getUint8(i))
            if (d.getUint8(i + 1) === 0x21 && d.getUint8(i) >= 7) this.transfer = d.getUint16(i + 5, true) || this.transfer;
    }
}

/** Writes `image` through the boot loader `device` and starts it. `progress` goes from 0 to 1. */
export async function install(device: DfuDevice, image: Uint8Array, flash: Flash, progress: (share: number) => void): Promise<void> {
    const { base, page, head, rescue } = flash;
    // the ROM writes 8 bytes at a time
    const whole = new Uint8Array(image.length + 7 & ~7).fill(0xFF);
    whole.set(image);
    const top = whole.subarray(0, Math.min(head, whole.length)), rest = whole.subarray(top.length);

    await device.open();
    try {
        if (!device.configuration) await device.selectConfiguration(1);
        await device.claimInterface(0);
        await device.selectAlternateInterface(0, 0);
        const loader = new Loader(device);
        await loader.readTransferSize();

        let work = 0;
        const total = head + rest.length + 2 * whole.length;
        const done = (bytes: number) => progress(Math.min(1, (work += bytes) / total));

        await loader.erase(base, base + head, page, done);
        if (rescue) await loader.write(base, rescue, () => { });
        await loader.erase(base + head, base + whole.length, page, done);
        if (rest.length) await loader.write(base + head, rest, done);
        if (rescue) await loader.erase(base, base + head, page, () => { });
        // the vectors at its very start are written when all the rest is there
        await loader.write(base + 8, top.subarray(8), done);
        await loader.write(base, top.subarray(0, 8), done);
        progress(1);
        await loader.leave(base);
    } finally {
        await device.close().catch(() => { });
    }
}
