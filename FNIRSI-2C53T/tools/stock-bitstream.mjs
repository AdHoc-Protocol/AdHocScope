// The firmware configures the scope's FPGA with FNIRSI's bitstream, which is not ours to publish. This takes it out of
// the firmware file of your own instrument and writes firmware/src/drivers/fpga_stock_bitstream.h:
//
//     node tools/stock-bitstream.mjs APP_2C53T_V1.2.0_251015.bin

import { createHash } from "node:crypto";
import { readFileSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";

const OFFSET = 0x4ad19, SIZE = 115638; // in APP_2C53T_V1.2.0_251015.bin
const SHA256 = "5a0e73384e496bdb3b3d591b852bec2e806e70cbc71439c9829695324efd5c3b";

const file = process.argv[2];
if (!file) {
    console.error("usage: node tools/stock-bitstream.mjs <APP_2C53T_V1.2.0 .bin>");
    process.exit(2);
}
const table = readFileSync(file).subarray(OFFSET, OFFSET + SIZE);
const sum = createHash("sha256").update(table).digest("hex");
if (table.length !== SIZE || sum !== SHA256) {
    console.error(`${file}: the bitstream is not there ( ${table.length} bytes at 0x${OFFSET.toString(16)}, sha256 ${sum} ). Stock firmware V1.2.0 is wanted.`);
    process.exit(1);
}

const lines = [];
for (let at = 0; at < SIZE; at += 16)
    lines.push("    " + Array.from(table.subarray(at, at + 16), b => "0x" + b.toString(16).toUpperCase().padStart(2, "0")).join(", ") + ",");

const target = new URL("../firmware/src/drivers/fpga_stock_bitstream.h", import.meta.url);
writeFileSync(target, `/* Written by tools/stock-bitstream.mjs from the firmware of your instrument. FNIRSI's data: do not publish it. */
#define FPGA_H2_CAL_TABLE_SIZE  ${SIZE}u

/* weak, not static: two files include this header, one copy goes into the image */
__attribute__((weak)) const uint8_t fpga_h2_cal_table[FPGA_H2_CAL_TABLE_SIZE] = {
${lines.join("\n")}
};
`);
console.log(fileURLToPath(target));
