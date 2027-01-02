// A new firmware for this board from the page: what a firmware of it is, how the running board comes to its own boot
// loader, and that boot loader ( firmware/boot: USB DFU, at the start of the flash ).

import { install, type DfuDevice, type Flash } from "./dfu.ts";
import { PRODUCT, VENDOR } from "./usb.web.ts";

export const FILE = "g431.bin";
const BOOT = { vendorId: 0x1209, productId: 0x0005 };
/** The request by which the running firmware goes to the boot loader ( USB_REQ_BOOT, firmware/src/usb.h ). */
const BOOT_ASK = 3;

/* The boot loader takes the first 4 KB and stays: what was interrupted never starts, and the boot loader is there to
   write it again. The last page keeps the calibrations. */
const FLASH: Flash = { base: 0x08001000, page: 2048, head: 2048 };
const ROOM = 122 * 1024;

interface UsbDevice extends DfuDevice {
    controlTransferOut(setup: { requestType: "class" | "standard" | "vendor"; recipient: "interface" | "device"; request: number; value: number; index: number }, data?: Uint8Array): Promise<{ status: string; bytesWritten: number }>;
}
interface Usb {
    getDevices(): Promise<UsbDevice[]>;
    requestDevice(options: { filters: { vendorId: number; productId: number }[] }): Promise<UsbDevice>;
}
const usb = () => (navigator as unknown as { usb: Usb }).usb;

/** Whether a file is a firmware of this board: its vectors, and the USB ids it carries. */
export function fits(image: Uint8Array): boolean {
    if (image.length < 1024 || image.length > ROOM) return false;
    const view = new DataView(image.buffer, image.byteOffset, image.byteLength);
    const stack = view.getUint32(0, true), entry = view.getUint32(4, true);
    if (!(stack > 0x20000000 && stack <= 0x20008000)) return false;
    if (!(entry & 1) || entry < FLASH.base || entry >= FLASH.base + image.length) return false;
    for (let i = 0; i + 4 <= image.length; i++)
        if (view.getUint16(i, true) === VENDOR && view.getUint16(i + 2, true) === PRODUCT) return true;
    return false;
}

/** The boot loader the user has allowed before, if it is on the bus; two of them: the user is to say which. */
export async function bootLoader(wait = 0): Promise<UsbDevice | undefined> {
    for (const until = Date.now() + wait; ; await new Promise(r => setTimeout(r, 100))) {
        const found = (await usb().getDevices()).filter(d => d.vendorId === BOOT.vendorId && d.productId === BOOT.productId);
        if (found.length || Date.now() >= until) return found.length === 1 ? found[0] : undefined;
    }
}

/** Asks the user for the boot loader. */
export const pickBootLoader = () => usb().requestDevice({ filters: [BOOT] });

/** Asks a running board to restart into its boot loader; false: none is there to ask. */
export async function toBootLoader(): Promise<boolean> {
    const device = (await usb().getDevices()).find(d => d.vendorId === VENDOR && d.productId === PRODUCT);
    if (!device) return false;
    try {
        await device.open();
        if (!device.configuration) await device.selectConfiguration(1);
        await device.claimInterface(0);
        await device.controlTransferOut({ requestType: "vendor", recipient: "interface", request: BOOT_ASK, value: 0, index: 0 });
        return true;
    } catch {
        return false; // another program holds it
    } finally {
        await device.close().catch(() => { });
    }
}

export const writeFirmware = (device: DfuDevice, image: Uint8Array, progress: (share: number) => void) =>
    install(device, image, FLASH, progress);
