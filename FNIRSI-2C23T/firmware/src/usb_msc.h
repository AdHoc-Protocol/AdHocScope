#pragma once

#include <stdint.h>

typedef enum {
    BOOT_EXPORT_OK,
    BOOT_EXPORT_BUSY,
    BOOT_EXPORT_PROTECTED,
    BOOT_EXPORT_INVALID,
    BOOT_EXPORT_STORAGE_ERROR,
    BOOT_EXPORT_NO_SPACE,
    BOOT_EXPORT_VERIFY_ERROR,
} boot_export_result_t;

typedef void (*boot_export_progress_fn_t)(uint8_t percent);

void usb_msc_init(void);
void usb_msc_set_enabled(uint8_t enabled);
void usb_msc_poll(void);
uint8_t usb_msc_storage_begin(void);
void usb_msc_storage_end(void);
// Why a capture could not be saved. The screen used to show a bare error
// for every one of these, which left "the drive is full" -- the one the
// user can actually act on -- indistinguishable from a write failure.
typedef enum {
    SCREENSHOT_SAVE_OK,
    SCREENSHOT_SAVE_BUSY,        // the host is in the middle of a transfer
    SCREENSHOT_SAVE_NO_VOLUME,   // the FAT would not mount
    SCREENSHOT_SAVE_NO_SLOT,     // the root directory has no free entry
    SCREENSHOT_SAVE_FULL,        // no free cluster left on the drive
    SCREENSHOT_SAVE_ERROR,       // the write itself failed
} screenshot_save_t;

uint8_t usb_msc_store_screenshot(void);
screenshot_save_t usb_msc_save_screenshot(void);
uint8_t usb_msc_storage_free_kb(uint32_t *free_kb, uint32_t *total_kb);
// The computer sees the drive only after the user turns it on ( Settings ); off again after power-on. Until then it is
// a removable drive with no medium in it. usb_msc_drive_show: 0 - a transfer is under way, the drive stays.
uint8_t usb_msc_drive_shown(void);
uint8_t usb_msc_drive_show(uint8_t on);

// For a client of the session ( remote.c, usb_client.inc ): capture files CAPnnnn.ADH in the root of the drive.
// A result other than DRIVE_OK is Scope.Problem.Code + 1.
typedef enum {
    DRIVE_OK, DRIVE_BUSY, DRIVE_NO_VOLUME, DRIVE_NO_SLOT, DRIVE_FULL, DRIVE_ERROR,
    DRIVE_NO_FILE = 10,
} drive_result_t;

enum { CAPTURE_MAX_BYTES = 8192 }; // MAX_CAPTURE_BYTES of the description: the generated C carries no constants

typedef void (*capture_add_fn)(uint16_t number, uint32_t size, void *ctx);
typedef uint32_t (*capture_source_fn)(void *ctx, uint8_t *dst, uint32_t room); // the next bytes of a file, 0: done

drive_result_t usb_msc_list_captures(capture_add_fn add, void *ctx);
drive_result_t usb_msc_save_capture(capture_source_fn source, void *ctx, uint16_t *number);
drive_result_t usb_msc_open_capture(uint16_t number, uint32_t *size);
drive_result_t usb_msc_read_capture(uint32_t offset, uint8_t *dst, uint32_t len); // of the file last opened
drive_result_t usb_msc_delete_capture(uint16_t number);

// A new firmware from a client, staged as the update file of the drive is. begin: DRIVE_ERROR - the update status
// says why. end: 1 - the staged image is whole and its CRC-32 is right; apply installs it, abort drops it.
drive_result_t usb_msc_update_begin(uint32_t size);
void usb_msc_update_write(const uint8_t *data, uint32_t len);
uint8_t usb_msc_update_end(uint32_t crc32);
void usb_msc_update_abort(void);
void usb_msc_update_apply(void);
boot_export_result_t usb_msc_export_bootloader(const char *version,
                                               boot_export_progress_fn_t progress);
void USB_LP_CAN1_RX0_IRQHandler(void);

// The CDC port
uint8_t usb_cdc_is_configured(void);
