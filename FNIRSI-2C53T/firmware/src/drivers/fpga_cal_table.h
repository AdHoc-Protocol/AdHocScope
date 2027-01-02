/* FPGA configuration bitstream (Gowin GW1N-2 family, IDCODE 0x0120681B)
 * extracted from stock firmware V1.2.0.
 * Flash address: 0x08051D19 = FILE offset 0x4AD19 in APP_2C53T_V1.2.0_251015.bin
 * (APP is linked at 0x08007000 — the prior extraction wrongly used the flash
 *  address as a file offset, yielding garbage from 0x7000 too far in.)
 * Size: 115638 bytes (0x1C3B6). Uploaded via SPI3 opcodes 0x3B (start) / 0x3A (end).
 * Byte-exact verified against a Saleae capture of a stock boot (issue #18,
 * reverse_engineering/captures/SPI3_2C53T.sal, win4 MOSI payload).
 * sha256: 5a0e73384e496bdb3b3d591b852bec2e806e70cbc71439c9829695324efd5c3b
 */

#ifndef FPGA_CAL_TABLE_H
#define FPGA_CAL_TABLE_H

#include <stdint.h>

/* ── Alternate-payload selector (2026-08-16) ─────────────────────────────────
 * Building with -DFPGA_ALT_BITSTREAM=1 swaps the compiled-in configuration
 * payload for fpga_bitstream_alt.h, which exports the SAME two names
 * (FPGA_H2_CAL_TABLE_SIZE / fpga_h2_cal_table), so every consumer —
 * fpga.c's bit-bang and hardware-SPI upload loops, usb_debug.c's h2txdiag,
 * attic/scopediag.c — is untouched and the default build is byte-identical.
 *
 * Regenerate the alternate header from a Gowin .fs with scripts/fs2header.py;
 * see the guest-debugclk target in the Makefile for the exact command.
 *
 * NOTE the alternate image is NOT the stock scope design: it configures the
 * fabric with something else entirely, so scope capture, the meter path and
 * every calibration assumption are off the table for that build. */
#if defined(FPGA_ALT_BITSTREAM)
/* FPGA_ALT_BITSTREAM_HEADER picks WHICH alternate payload (a quoted file name,
 * e.g. -DFPGA_ALT_BITSTREAM_HEADER='"fpga_bitstream_own.h"'); without it
 * the debugclk image in fpga_bitstream_alt.h is used, as before. */
#if defined(FPGA_ALT_BITSTREAM_HEADER)
#include FPGA_ALT_BITSTREAM_HEADER
#else
#include "fpga_bitstream_alt.h"
#endif
#else

/* FNIRSI's bitstream is not part of this repository. tools/stock-bitstream.mjs writes it into
 * fpga_stock_bitstream.h from the firmware file of your own instrument. */
#if !__has_include("fpga_stock_bitstream.h")
#error "no fpga_stock_bitstream.h: node tools/stock-bitstream.mjs <APP_2C53T_V1.2.0 .bin>, or build: make guest-ownfpga-coldtrace"
#endif
#include "fpga_stock_bitstream.h"

#endif /* !FPGA_ALT_BITSTREAM */

#endif /* FPGA_CAL_TABLE_H */
