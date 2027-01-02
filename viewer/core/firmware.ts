// A new firmware for a board from the page: what a firmware of it is, how the running board comes to its boot loader,
// and that boot loader ( USB DFU: firmware/boot at the start of the flash, or the one in the ROM of the chip ).

import { install, type DfuDevice, type Flash } from "./dfu.ts";

/** The request by which a running firmware goes to the boot loader ( USB_REQ_BOOT, its usb.h ). */
const BOOT_ASK = 3;
const VENDOR = 0x1209;

/* The stand-in head of the flash of the G474 while its firmware is written: two vectors and the code that hands the chip
   over to the boot loader of the ROM, as bootloader_restart() of the firmware does. */
const RESCUE = new Uint8Array([
    0x00, 0x00, 0x02, 0x20, 0x09, 0x00, 0x00, 0x08, 0x05, 0x48, 0x01, 0x21, 0x01, 0x60, 0x02, 0x68,
    0x04, 0x48, 0x01, 0x60, 0x04, 0x48, 0x01, 0x68, 0x42, 0x68, 0x81, 0xF3, 0x08, 0x88, 0x10, 0x47,
    0x60, 0x10, 0x02, 0x40, 0x00, 0x00, 0x01, 0x40, 0x00, 0x00, 0xFF, 0x1F, 0xFF, 0xFF, 0xFF, 0xFF]);

export interface Board {
    file: string;
    running: readonly number[];                  // product ids of the firmwares that answer BOOT_ASK
    boot: { vendorId: number; productId: number };
    flash: Flash;
    room: number;                                // bytes of a firmware at most
    stacks: readonly (readonly [number, number])[]; // where the first vector may point, above .. up to
    help: readonly string[];                     // how to reach the boot loader by hand, words of the page
}

/** By the name of the instrument. The boot loader takes the start of the flash or is in ROM and stays: what was
    interrupted never starts, and the boot loader is there to write it again. The last pages keep the calibrations. */
export const BOARDS: Readonly<Record<string, Board>> = {
    "STM32F103 Blue Pill": {
        file: "bluepill.bin", running: [0x0001], boot: { vendorId: VENDOR, productId: 0x0004 },
        flash: { base: 0x08001000, page: 1024, head: 1024 }, room: 0x0800FC00 - 0x08001000, stacks: [[0x20000000, 0x20005000]],
        help: ["If the list shows no boot loader: move the BOOT1 jumper to 1 and press the reset button."],
    },
    "STM32G431": {
        file: "g431.bin", running: [0x0006], boot: { vendorId: VENDOR, productId: 0x0005 },
        flash: { base: 0x08001000, page: 2048, head: 2048 }, room: 122 * 1024, stacks: [[0x20000000, 0x20008000]],
        help: ["If the list shows no boot loader: hold K1, press and release RST, release K1."],
    },
    "STM32G474": {
        // the oscilloscope and the component tester; pages of 2 KB, or of 4 KB with one bank: the head takes both whole
        file: "g474.bin", running: [0x0002, 0x0003], boot: { vendorId: 0x0483, productId: 0xDF11 },
        flash: { base: 0x08000000, page: 2048, head: 4096, rescue: RESCUE }, room: 508 * 1024,
        stacks: [[0x20000000, 0x20020000], [0x10000000, 0x10008000]],
        help: ["If the list shows no boot loader: hold BOOT0, press and release RST, release BOOT0.",
            "The first time, Windows needs a driver for the boot loader: Device Manager, DFU in FS Mode, Update driver, Let me pick, Universal Serial Bus devices, WinUsb Device."],
    },
};

interface UsbDevice extends DfuDevice {
    controlTransferOut(setup: { requestType: "class" | "standard" | "vendor"; recipient: "interface" | "device"; request: number; value: number; index: number }, data?: Uint8Array): Promise<{ status: string; bytesWritten: number }>;
}
interface Usb {
    getDevices(): Promise<UsbDevice[]>;
    requestDevice(options: { filters: { vendorId: number; productId: number }[] }): Promise<UsbDevice>;
}
const usb = () => (navigator as unknown as { usb: Usb }).usb;

/** Whether a file is a firmware of the board: its vectors, and the USB ids it carries. */
export function fits({ flash, room, stacks, running }: Board, image: Uint8Array): boolean {
    if (image.length < 1024 || image.length > room) return false;
    const view = new DataView(image.buffer, image.byteOffset, image.byteLength);
    const stack = view.getUint32(0, true), entry = view.getUint32(4, true);
    if (!stacks.some(([above, to]) => stack > above && stack <= to)) return false;
    if (!(entry & 1) || entry < flash.base || entry >= flash.base + image.length) return false;
    for (let i = 0; i + 4 <= image.length; i++)
        if (view.getUint16(i, true) === VENDOR && running.includes(view.getUint16(i + 2, true))) return true;
    return false;
}

/** The boot loader the user has allowed before, if it is on the bus; two of them: the user is to say which. */
export async function bootLoader({ boot }: Board, wait = 0): Promise<UsbDevice | undefined> {
    for (const until = Date.now() + wait; ; await new Promise(r => setTimeout(r, 100))) {
        const found = (await usb().getDevices()).filter(d => d.vendorId === boot.vendorId && d.productId === boot.productId);
        if (found.length || Date.now() >= until) return found.length === 1 ? found[0] : undefined;
    }
}

/** Asks the user for the boot loader. */
export const pickBootLoader = ({ boot }: Board) => usb().requestDevice({ filters: [boot] });

/** Asks a running board to restart into its boot loader; false: none is there to ask. */
export async function toBootLoader({ running }: Board): Promise<boolean> {
    const device = (await usb().getDevices()).find(d => d.vendorId === VENDOR && running.includes(d.productId));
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

export const writeFirmware = ({ flash }: Board, device: DfuDevice, image: Uint8Array, progress: (share: number) => void) =>
    install(device, image, flash, progress);
