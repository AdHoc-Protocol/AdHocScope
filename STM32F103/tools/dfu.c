/* Writes a firmware through the boot loader of the Blue Pill ( firmware/boot/boot.c, 1209:0004 ) on the WinUSB driver
   of Windows, with nothing else. The driver comes by itself.

     dfu firmware.bin        erase, write, read back, start; the file is linked at 0x08001000
     dfu --backup file.bin   read the whole flash of 64 KB into a file
     dfu file.bin            a file of 64 KB, as --backup makes it: its firmware is written back

   Both may stand in one line: the flash is read first. A running oscilloscope firmware ( 1209:0001 ) is asked to
   restart into the boot loader: no button is needed. Else set the BOOT1 jumper to 1 and press reset.

   Only the firmware is written: the boot loader and the page of the calibration stay ( the boot loader refuses to touch
   them ). The head of the firmware, which holds the vectors, is erased first and written last, the vectors after all:
   what was interrupted never starts, and the board stays in the boot loader. */
#define WIN32_LEAN_AND_MEAN
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <initguid.h>
#include <setupapi.h>
#include <winusb.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

DEFINE_GUID(GUID_USB_DEVICE, 0xA5DCBF10, 0x6530, 0x11D2, 0x90, 0x1F, 0x00, 0xC0, 0x4F, 0xB9, 0x51, 0xED);

#define FLASH_AT    0x08000000u
#define APP_BASE    0x08001000u                  /* firmware/boot/boot.h */
#define APP_END     0x0800FC00u                  /* the page of the calibration */
#define FLASH_END   0x08010000u
#define PAGE_BYTES  1024u
#define FIRMWARE    "vid_1209&pid_0001"
#define LOADER      "vid_1209&pid_0004"

enum { DFU_DNLOAD = 1, DFU_UPLOAD = 2, DFU_GETSTATUS = 3, DFU_CLRSTATUS = 4, DFU_ABORT = 6 };
enum { STATE_IDLE = 2, STATE_DNLOAD_IDLE = 5, STATE_ERROR = 10 };

static HANDLE file = INVALID_HANDLE_VALUE;
static WINUSB_INTERFACE_HANDLE usb;
static uint32_t transfer = PAGE_BYTES;

static __declspec(noreturn) void fail(const char *what) {
    fprintf(stderr, "%s ( Windows error %lu )\n", what, GetLastError());
    exit(1);
}

/* The path of the first USB device whose path holds `id` ( lower case ), 0 - none. */
static int find_device(const char *id, char *path, size_t room) {
    HDEVINFO set = SetupDiGetClassDevsA(&GUID_USB_DEVICE, NULL, NULL, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (set == INVALID_HANDLE_VALUE) return 0;
    int found = 0;
    SP_DEVICE_INTERFACE_DATA data = {sizeof data};
    for (DWORD i = 0; !found && SetupDiEnumDeviceInterfaces(set, NULL, &GUID_USB_DEVICE, i, &data); i++) {
        union { SP_DEVICE_INTERFACE_DETAIL_DATA_A d; char bytes[600]; } detail;
        detail.d.cbSize = sizeof detail.d;
        if (!SetupDiGetDeviceInterfaceDetailA(set, &data, &detail.d, sizeof detail, NULL, NULL)) continue;
        char low[600];
        strncpy(low, detail.d.DevicePath, sizeof low - 1);
        low[sizeof low - 1] = 0;
        CharLowerA(low);
        if (strstr(low, id)) {
            strncpy(path, detail.d.DevicePath, room - 1);
            path[room - 1] = 0;
            found = 1;
        }
    }
    SetupDiDestroyDeviceInfoList(set);
    return found;
}

static int control(uint8_t type, uint8_t request, uint16_t value, void *data, uint16_t length) {
    WINUSB_SETUP_PACKET setup = {type, request, value, 0, length};
    ULONG got = 0;
    return WinUsb_ControlTransfer(usb, setup, data, length, &got, NULL) ? (int)got : -1;
}

static void get_status(uint8_t s[6]) {
    if (control(0xA1, DFU_GETSTATUS, 0, s, 6) != 6) fail("DFU_GETSTATUS");
}

static void idle(void) {
    for (int i = 0; i < 10; i++) {
        uint8_t s[6];
        get_status(s);
        if (s[4] == STATE_IDLE) return;
        control(0x21, s[4] == STATE_ERROR ? DFU_CLRSTATUS : DFU_ABORT, 0, NULL, 0);
    }
    fprintf(stderr, "the boot loader does not come to idle\n");
    exit(1);
}

/* A download block and the wait for it to be done. */
static void download(uint16_t block, const void *data, uint16_t length) {
    if (control(0x21, DFU_DNLOAD, block, (void *)data, length) != length) fail("DFU_DNLOAD");
    for (;;) {
        uint8_t s[6];
        get_status(s);
        if (s[4] == STATE_DNLOAD_IDLE) return;
        if (s[4] == STATE_ERROR) {
            fprintf(stderr, "the boot loader reports error %u\n", s[0]);
            control(0x21, DFU_CLRSTATUS, 0, NULL, 0);
            exit(1);
        }
        Sleep(1);
    }
}

static void command(uint8_t code, uint32_t address) {
    const uint8_t c[5] = {code, (uint8_t)address, (uint8_t)(address >> 8), (uint8_t)(address >> 16), (uint8_t)(address >> 24)};
    download(0, c, 5);
}

static void write_flash(uint32_t address, const uint8_t *from, uint32_t bytes) {
    idle();
    command(0x21, address);
    uint16_t block = 2;
    for (uint32_t at = 0; at < bytes; at += transfer, block++)
        download(block, from + at, (uint16_t)(bytes - at < transfer ? bytes - at : transfer));
}

static void read_flash(uint32_t address, uint8_t *to, uint32_t bytes) {
    idle();
    command(0x21, address);
    idle();
    uint16_t block = 2;
    for (uint32_t at = 0; at < bytes; at += transfer, block++) {
        const uint16_t n = (uint16_t)(bytes - at < transfer ? bytes - at : transfer);
        if (control(0xA1, DFU_UPLOAD, block, to + at, n) != n) fail("DFU_UPLOAD");
    }
    idle();
}

/* Out of the boot loader, to the firmware. */
static void leave(void) {
    idle();
    command(0x21, APP_BASE);
    if (control(0x21, DFU_DNLOAD, 0, NULL, 0) < 0) fail("leaving the boot loader");
    uint8_t s[6];
    control(0xA1, DFU_GETSTATUS, 0, s, 6);
}

/* The firmware takes the vendor request 3 of its interface ( USB_REQ_BOOT, firmware/src/usb.h ): 1 - it was asked. */
static int ask_firmware(void) {
    char path[600];
    if (!find_device(FIRMWARE, path, sizeof path)) return 0;
    const HANDLE h = CreateFileA(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING,
                                 FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OVERLAPPED, NULL);
    if (h == INVALID_HANDLE_VALUE) {
        fprintf(stderr, "the oscilloscope is held by another program: close the viewer\n");
        exit(1);
    }
    WINUSB_INTERFACE_HANDLE u;
    int asked = 0;
    if (WinUsb_Initialize(h, &u)) {
        const WINUSB_SETUP_PACKET setup = {0x41, 3, 0, 0, 0};
        ULONG got = 0;
        asked = WinUsb_ControlTransfer(u, setup, NULL, 0, &got, NULL) != 0;
        WinUsb_Free(u);
    }
    CloseHandle(h);
    return asked;
}

static void open_loader(void) {
    char path[600];
    if (!find_device(LOADER, path, sizeof path)) {
        if (ask_firmware()) printf("the firmware restarts into the boot loader\n");
        else printf("waiting for the boot loader: set the BOOT1 jumper to 1 and press reset\n");
        fflush(stdout);
        for (int i = 0; i < 600 && !find_device(LOADER, path, sizeof path); i++) Sleep(100);
        if (!find_device(LOADER, path, sizeof path)) {
            fprintf(stderr, "no boot loader ( 1209:0004 ) in a minute\n");
            exit(1);
        }
        Sleep(500);
    }
    for (int i = 0; i < 30 && file == INVALID_HANDLE_VALUE; i++) {
        file = CreateFileA(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OVERLAPPED, NULL);
        if (file == INVALID_HANDLE_VALUE) Sleep(100);
    }
    if (file == INVALID_HANDLE_VALUE) fail("cannot open the boot loader");
    if (!WinUsb_Initialize(file, &usb)) fail("no WinUSB driver on the boot loader");
    idle();
}

/* A firmware of this board: its vectors. */
static int fits(const uint8_t *image, uint32_t bytes) {
    uint32_t stack = 0, entry = 0;
    if (bytes < 8) return 0;
    memcpy(&stack, image, 4);
    memcpy(&entry, image + 4, 4);
    return stack - 0x20000001u < 0x5000u && entry - APP_BASE < bytes;
}

int main(int argc, char **argv) {
    const char *image = NULL, *backup = NULL;
    for (int i = 1; i < argc; i++) {
        if (!strcmp(argv[i], "--backup") && i + 1 < argc) backup = argv[++i];
        else image = argv[i];
    }
    if (!image && !backup) {
        fprintf(stderr, "dfu firmware.bin | dfu --backup file.bin [firmware.bin]\n");
        return 2;
    }

    static uint8_t input[FLASH_END - FLASH_AT + 1], data[APP_END - APP_BASE], back[FLASH_END - FLASH_AT];
    uint32_t bytes = 0;
    if (image) {                                             /* all that can be wrong with it, before the board is touched */
        FILE *f = fopen(image, "rb");
        if (!f) { fprintf(stderr, "cannot open %s\n", image); return 1; }
        bytes = (uint32_t)fread(input, 1, sizeof input, f);
        fclose(f);
        const uint8_t *from = input;
        if (bytes == FLASH_END - FLASH_AT) {                 /* the whole flash: the firmware in it */
            from = input + (APP_BASE - FLASH_AT);
            for (bytes = APP_END - APP_BASE; bytes && from[bytes - 1] == 0xFF; bytes--) { }
            printf("%s: the whole flash, its firmware is written back\n", image);
        }
        if (bytes > APP_END - APP_BASE || !fits(from, bytes)) {
            fprintf(stderr, "%s: not a firmware linked at 0x%08X\n", image, APP_BASE);
            return 1;
        }
        memset(data, 0xFF, sizeof data);
        memcpy(data, from, bytes);
        bytes = (bytes + 7u) & ~7u;
    }

    open_loader();
    if (backup) {
        read_flash(FLASH_AT, back, FLASH_END - FLASH_AT);
        FILE *f = fopen(backup, "wb");
        if (!f || fwrite(back, 1, FLASH_END - FLASH_AT, f) != FLASH_END - FLASH_AT || fclose(f)) {
            fprintf(stderr, "cannot write %s\n", backup);
            return 1;
        }
        printf("the flash is in %s\n", backup);
    }
    if (image) {
        static uint8_t calibration[FLASH_END - APP_END], after[FLASH_END - APP_END];
        read_flash(APP_END, calibration, sizeof calibration);
        const uint32_t head = bytes < PAGE_BYTES ? bytes : PAGE_BYTES;
        idle();
        command(0x41, APP_BASE);                             /* from here on the old firmware does not start */
        for (uint32_t at = PAGE_BYTES; at < bytes; at += PAGE_BYTES) command(0x41, APP_BASE + at);
        if (bytes > head) write_flash(APP_BASE + head, data + head, bytes - head);
        if (head > 8) write_flash(APP_BASE + 8, data + 8, head - 8);
        write_flash(APP_BASE, data, 8);
        printf("written %lu bytes\n", (unsigned long)bytes);
        read_flash(APP_BASE, back, bytes);
        if (memcmp(back, data, bytes)) { fprintf(stderr, "what is read back differs\n"); return 1; }
        printf("read back: the same\n");
        read_flash(APP_END, after, sizeof after);
        if (memcmp(calibration, after, sizeof after)) { fprintf(stderr, "the page of the calibration has changed\n"); return 1; }
        printf("the page of the calibration: as it was\n");
    }
    leave();
    printf("started\n");
    WinUsb_Free(usb);
    CloseHandle(file);
    return 0;
}
