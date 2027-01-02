// Puts the firmware on the instrument's microSD card. Node only.
//   node sdcard.mjs CARD FIRMWARE [--loader PACKAGE] [--write]
//   CARD      the card as a device ( \\.\PhysicalDrive3, /dev/sdX; needs administrator rights ) or an image of it
//   FIRMWARE  build/fnirsi_1013d.bin
//   PACKAGE   the SD package of the open firmware, for a card that has no boot loader yet
// Without --write it only says what it would do.
//
// Card layout ( 512 byte sectors ): 0 partition table, 16..79 boot loader, 80..707 updater, 708..710 calibration,
// settings and display setup, 750.. the firmware, 16384.. the first partition. Only the loader and firmware areas are
// written: never the partition table, never the calibration and settings.
import { closeSync, fsyncSync, openSync, readFileSync, readSync, writeFileSync, writeSync } from "node:fs";

const SECTOR = 512, PARTITION_FROM = 16384, LOADER = 16, UPDATER = 80, CALIBRATION = 708, FIRMWARE = 750;

const args = process.argv.slice(2);
const write = args.includes("--write");
const at = args.indexOf("--loader");
const loaderFile = at < 0 ? undefined : args[at + 1];
const [card, firmwareFile] = args.filter((a, i) => a !== "--write" && (at < 0 || i !== at && i !== at + 1));
if (!card || !firmwareFile) fail("usage: node sdcard.mjs CARD FIRMWARE [--loader PACKAGE] [--write]");

function fail(message) {
    console.error(message);
    process.exit(1);
}

/** `data` padded to whole sectors; `magic` must stand at its byte 4 as in every boot image. */
function image(data, magic, what, sectors) {
    if (data.subarray(4, 12).toString("latin1") !== magic) fail(`${what}: no ${magic} header`);
    if (data.length > sectors * SECTOR) fail(`${what}: ${data.length} bytes, the area holds ${sectors * SECTOR}`);
    const padded = Buffer.alloc(Math.ceil(data.length / SECTOR) * SECTOR);
    data.copy(padded);
    return padded;
}

const parts = [{ what: "firmware", sector: FIRMWARE, data: image(readFileSync(firmwareFile), "eGON.EXE", firmwareFile, PARTITION_FROM - FIRMWARE) }];
if (loaderFile) {
    // A package is the card from sector 16 on
    const pack = readFileSync(loaderFile);
    const from = (sector) => (sector - LOADER) * SECTOR;
    parts.unshift(
        { what: "boot loader", sector: LOADER, data: image(pack.subarray(0, from(UPDATER)), "eGON.BT0", loaderFile, UPDATER - LOADER) },
        { what: "updater", sector: UPDATER, data: image(pack.subarray(from(UPDATER), from(CALIBRATION)), "eGON.EXE", loaderFile, CALIBRATION - UPDATER) });
}

const file = openSync(card, write ? "r+" : "r");
const read = (sector, length) => {
    const buffer = Buffer.alloc(length);
    if (readSync(file, buffer, 0, length, sector * SECTOR) !== length) fail(`${card}: short read at sector ${sector}`);
    return buffer;
};

// A partition table whose partitions all start at 8 MiB or later: the card prepared for this firmware, and no
// computer's own disk
const table = read(0, SECTOR);
if (table.readUInt16LE(510) !== 0xAA55) fail(`${card}: no MBR partition table`);
const partitions = [0, 1, 2, 3].map((i) => ({ type: table[446 + i * 16 + 4], start: table.readUInt32LE(446 + i * 16 + 8) }))
    .filter((p) => p.type !== 0);
if (partitions.length === 0) fail(`${card}: no partition`);
if (partitions.some((p) => p.type === 0xEE)) fail(`${card}: a GPT card, the instrument needs an MBR one`);
if (partitions.some((p) => p.start < PARTITION_FROM)) fail(`${card}: a partition starts before sector ${PARTITION_FROM} ( 8 MiB )`);

for (const p of parts) console.log(`${p.what.padEnd(12)}sectors ${p.sector}..${p.sector + p.data.length / SECTOR - 1}`);
if (!write) {
    console.log("nothing written: add --write");
} else {
    const backup = `sdcard-before-${new Date().toISOString().replaceAll(":", "-")}.bin`;
    const end = Math.max(...parts.map((p) => p.sector + p.data.length / SECTOR));
    writeFileSync(backup, read(LOADER, (end - LOADER) * SECTOR));
    console.log(`previous sectors ${LOADER}..${end - 1} saved to ${backup}`);
    for (const p of parts) writeSync(file, p.data, 0, p.data.length, p.sector * SECTOR);
    fsyncSync(file);
    for (const p of parts)
        if (!read(p.sector, p.data.length).equals(p.data)) fail(`${p.what}: read back differs, the card is not to be trusted`);
    console.log("written and read back");
}
closeSync(file);
