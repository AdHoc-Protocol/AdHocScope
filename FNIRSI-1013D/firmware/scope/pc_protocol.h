//----------------------------------------------------------------------------------------------------------------------------------
// pc_protocol.h - what the firmware's own code shares with its session: status codes, capability bits, byte order
// helpers and CRC-32. The link itself speaks AdHoc ( adhoc/remote.c, common/protocol/AdHocScope.cs ).
//----------------------------------------------------------------------------------------------------------------------------------

#ifndef PC_PROTOCOL_H
#define PC_PROTOCOL_H

#include <stdint.h>

//Version of the session's behaviour, part of the build identity record and of the diagnostics report
#define PC_PROTO_MAJOR            1
#define PC_PROTO_MINOR            32

#define PC_USB_PACKET             512      // high-speed bulk wMaxPacketSize

//----------------------------------------------------------------------------------------------------------------------------------
// Error codes (P-9)

#define PC_OK                     0
#define PC_E_BAD_CRC              1
#define PC_E_BAD_LEN              2
#define PC_E_UNKNOWN_CMD          3
#define PC_E_BAD_ARG              4
#define PC_E_UNSUPPORTED          5
#define PC_E_NOT_REMOTE           6
#define PC_E_BUSY                 7
#define PC_E_STATE                8
#define PC_E_FPGA                 9
#define PC_E_ABORTED              10
#define PC_E_VERSION              11
#define PC_E_OVERFLOW             12
#define PC_E_IO                   13     //1.3: SD card error; detail = driver error (negated) or 0xFFFF verify mismatch
#define PC_E_INTERNAL             255

//----------------------------------------------------------------------------------------------------------------------------------
// GET_INFO capability bits (P-8.2)

#define PC_CAP_PROG_TRIGGER_POS       (1u << 0)
#define PC_CAP_GENERATOR              (1u << 1)    //was GENERATOR_DDS; 1.27: the fractional two-step square (FPGA 0x153D)
#define PC_CAP_HOLDOFF                (1u << 2)
#define PC_CAP_EXT_TRIGGER            (1u << 3)
#define PC_CAP_TRIG_BOTH_CORES        (1u << 4)
#define PC_CAP_FORCE_TRIGGER          (1u << 5)
#define PC_CAP_SCREENSHOT             (1u << 6)
#define PC_CAP_DEVICE_AVERAGE         (1u << 7)
#define PC_CAP_DEBUG_RAW              (1u << 8)
                                                   //bit 9 reserved (was LIVE_READ, never built; retired in 1.27)
#define PC_CAP_ENTER_FEL              (1u << 10)
#define PC_CAP_READ_LAG_UNVERIFIED    (1u << 11)
#define PC_CAP_INTERLEAVE_UNVERIFIED  (1u << 12)
#define PC_CAP_SHARED_MODE            (1u << 13)   //1.3: no LOCAL/REMOTE, shared control with the UI
#define PC_CAP_SD_SECTORS             (1u << 14)   //1.3: SD_INFO / SD_READ_SECTORS / SD_STAGE / SD_WRITE_SECTORS
#define PC_CAP_DECIM                  (1u << 15)   //1.9: decimation filter, 16-bit samples (FPGA 0x1534+)
#define PC_CAP_FIR                    (1u << 16)   //1.11: CIC compensation FIR, SET_DECIM flags bit 3 (FPGA 0x1535+)
#define PC_CAP_SEQ                    (1u << 17)   //1.17: sequencer: segmented capture, hardware averaging (FPGA 0x1536+)
#define PC_CAP_ENC_CHECK              (1u << 18)   //1.19: the FPGA checks the ADC encodes per capture, read 0x33 (0x1538+)
#define PC_CAP_CAPTURE_STAGES         (1u << 19)   //1.24: per-core ADC capture stage 0x63, outlier counters 0x36 (0x153A+)
#define PC_CAP_TRIG_TYPES             (1u << 20)   //1.26: trigger types 0x5E / 0x5F / 0x60, read 0x34 / 0x37; SET_TRIGGER2 (0x153C+)
#define PC_CAP_PEAK_DETECT            (1u << 21)   //1.26 (C6): peak detect 0x56 bit 1; SET_DECIM filter 4, READ_RAW layout 3 (0x153C+)
                                                   //      (bit 2 HOLDOFF: 0x1B is the trigger hold-off in 5 ns units, 0x153C+)
#define PC_CAP_COUNTER                (1u << 22)   //1.26 (fw-c7): the hardware counter 0x61 / 0x62, read 0x35; GET_COUNTER (0x153C+)
#define PC_CAP_LOGGER                 (1u << 23)   //1.27 (D4 logger): 0x69 / 0x6A, read 0x38; LOG_START / LOG_READ / LOG_STOP (0x153D+)
                                                   //bits 24 and 27 reserved (PATTERN_GEN / PATTERN_TRIGGER of the 1.27
                                                   //      drafts, cut with 0x153D's patterns, fw-nopat)

//----------------------------------------------------------------------------------------------------------------------------------

uint32_t pc_crc32_update(uint32_t crc, const uint8_t *data, uint32_t len); //start with 0, raw ISO-HDLC chaining
uint32_t pc_crc32(const uint8_t *data, uint32_t len);                     //CRC-32/ISO-HDLC (= zlib.crc32)

//1 when a transfer of this total size needs a zero length packet after it
int      pc_frame_needs_zlp(uint32_t frame_len, uint32_t packet_size);

//Little-endian field helpers (unaligned safe)
static inline uint16_t pc_get_u16(const uint8_t *p) { return (uint16_t)(p[0] | (p[1] << 8)); }
static inline uint32_t pc_get_u32(const uint8_t *p) { return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24); }
static inline uint64_t pc_get_u64(const uint8_t *p) { return (uint64_t)pc_get_u32(p) | ((uint64_t)pc_get_u32(p + 4) << 32); }
static inline void pc_put_u16(uint8_t *p, uint16_t v) { p[0] = (uint8_t)v; p[1] = (uint8_t)(v >> 8); }
static inline void pc_put_u32(uint8_t *p, uint32_t v) { p[0] = (uint8_t)v; p[1] = (uint8_t)(v >> 8); p[2] = (uint8_t)(v >> 16); p[3] = (uint8_t)(v >> 24); }
static inline void pc_put_u64(uint8_t *p, uint64_t v) { pc_put_u32(p, (uint32_t)v); pc_put_u32(p + 4, (uint32_t)(v >> 32)); }

#endif /* PC_PROTOCOL_H */
