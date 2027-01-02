/* A flasher for the USB bootloader in the ROM of an STM32 ( DfuSe, 0483:df11 ) on the WinUSB driver of Windows,
   with nothing else.

     dfu firmware.bin        erase, write, read back, start
     dfu --backup file.bin   read the whole flash of 512 KB into a file
     dfu file.bin            a file of 512 KB, as --backup makes it: its program is written back, the calibrations
                             of the last 8 KB stay as they are on the board

   A running AdHoc G474 tester ( 1209:0003 ) is first asked over its own USB interface to go to the bootloader: no button. The bootloader needs the WinUSB driver once: Device Manager, "DFU in FS Mode", Update driver, Browse,
   Let me pick, Universal Serial Bus devices, WinUsb Device.

   Build:  clang -O2 -o dfu.exe dfu.c -lwinusb -lsetupapi -ladvapi32 */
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
/* the class the instrument names in its Microsoft descriptor, see firmware/src/usb.c */
DEFINE_GUID(GUID_INSTRUMENT, 0xF7E9A4EE, 0x4E0E, 0x457B, 0x89, 0x58, 0x21, 0xE9, 0x88, 0xD2, 0x63, 0xAC);
#define USB_REQ_BOOT 3

#define FLASH_BASE_AT 0x08000000u
#define FLASH_BYTES   (512u * 1024u)
#define PAGE_BYTES    2048u
#define KEPT_AT       0x7E000u   /* from here on the calibrations of the oscilloscope and of the tester ( src/store.c ) */

enum { DFU_DNLOAD = 1, DFU_UPLOAD = 2, DFU_GETSTATUS = 3, DFU_CLRSTATUS = 4, DFU_ABORT = 6 };
enum { STATE_IDLE = 2, STATE_BUSY = 4, STATE_DNLOAD_IDLE = 5, STATE_ERROR = 10 };

static HANDLE file = INVALID_HANDLE_VALUE;
static WINUSB_INTERFACE_HANDLE usb;
static uint32_t transfer = 2048;

static __declspec(noreturn) void fail(const char *what) {
    fprintf(stderr, "%s ( Windows error %lu )\n", what, GetLastError());
    exit(1);
}

/* The path of the first device of a class whose id holds `id` ( lower case ), 0 - none. */
static int find_device(const GUID *class, const char *id, char *path, size_t room) {
    HDEVINFO set = SetupDiGetClassDevsA(class, NULL, NULL, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (set == INVALID_HANDLE_VALUE) return 0;
    int found = 0;
    SP_DEVICE_INTERFACE_DATA data = {sizeof data};
    for (DWORD i = 0; !found && SetupDiEnumDeviceInterfaces(set, NULL, class, i, &data); i++) {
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

/* Asks a running instrument for the bootloader, 0 - there is none. */
static int ask_instrument(void) {
    char path[600];
    if (!find_device(&GUID_INSTRUMENT, "vid_1209&pid_0003", path, sizeof path)) return 0;
    HANDLE f = CreateFileA(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OVERLAPPED, NULL);
    WINUSB_INTERFACE_HANDLE face;
    if (f == INVALID_HANDLE_VALUE || !WinUsb_Initialize(f, &face))
        fail("the instrument is busy: close the program or the page that holds it");
    WINUSB_SETUP_PACKET setup = {0x41, USB_REQ_BOOT, 0, 0, 0};
    ULONG got = 0;
    if (!WinUsb_ControlTransfer(face, setup, NULL, 0, &got, NULL)) fail("the instrument does not answer");
    WinUsb_Free(face);
    CloseHandle(f);
    return 1;
}

static int control(uint8_t type, uint8_t request, uint16_t value, void *data, uint16_t length) {
    WINUSB_SETUP_PACKET setup = {type, request, value, 0, length};
    ULONG got = 0;
    return WinUsb_ControlTransfer(usb, setup, data, length, &got, NULL) ? (int)got : -1;
}

static int status(uint32_t *poll_ms) {
    uint8_t s[6];
    if (control(0xA1, DFU_GETSTATUS, 0, s, 6) != 6) fail("DFU_GETSTATUS");
    if (poll_ms) *poll_ms = s[1] | (uint32_t)s[2] << 8 | (uint32_t)s[3] << 16;
    if (s[0] && s[4] == STATE_ERROR) {
        fprintf(stderr, "the bootloader reports error %u ( a read-protected chip refuses to be read )\n", s[0]);
        control(0x21, DFU_CLRSTATUS, 0, NULL, 0);
        exit(1);
    }
    return s[4];
}

static void idle(void) {
    for (int i = 0; i < 10; i++) {
        uint8_t s[6];
        if (control(0xA1, DFU_GETSTATUS, 0, s, 6) != 6) fail("DFU_GETSTATUS");
        if (s[4] == STATE_IDLE) return;
        control(0x21, s[4] == STATE_ERROR ? DFU_CLRSTATUS : DFU_ABORT, 0, NULL, 0);
    }
    fprintf(stderr, "the bootloader does not come to idle\n");
    exit(1);
}

/* A download block and the wait for it to be done. */
static void download(uint16_t block, const void *data, uint16_t length) {
    if (control(0x21, DFU_DNLOAD, block, (void *)data, length) != length) fail("DFU_DNLOAD");
    for (;;) {
        uint32_t ms = 0;
        const int state = status(&ms);
        if (state == STATE_DNLOAD_IDLE) return;
        Sleep(ms ? ms : 1);
    }
}

static void command(uint8_t code, uint32_t address) {
    const uint8_t c[5] = {code, (uint8_t)address, (uint8_t)(address >> 8), (uint8_t)(address >> 16), (uint8_t)(address >> 24)};
    download(0, c, 5);
}

static void read_flash(uint8_t *to, uint32_t bytes) {
    idle();
    command(0x21, FLASH_BASE_AT);
    idle();
    uint16_t block = 2;
    for (uint32_t at = 0; at < bytes; at += transfer, block++) {
        const uint16_t n = (uint16_t)(bytes - at < transfer ? bytes - at : transfer);
        if (control(0xA1, DFU_UPLOAD, block, to + at, n) != n) fail("DFU_UPLOAD");
    }
    idle();
}

static void open_bootloader(void) {
    char path[600];
    if (!find_device(&GUID_USB_DEVICE, "vid_0483&pid_df11", path, sizeof path)) {
        if (ask_instrument()) printf("the instrument: to the bootloader\n");
        else printf("waiting for the bootloader: hold BOOT0, press and release RESET, release BOOT0\n");
        fflush(stdout);
        for (int i = 0; i < 600 && !find_device(&GUID_USB_DEVICE, "vid_0483&pid_df11", path, sizeof path); i++) Sleep(100);
        if (!find_device(&GUID_USB_DEVICE, "vid_0483&pid_df11", path, sizeof path)) {
            fprintf(stderr, "no bootloader ( 0483:df11 ) in a minute\n");
            exit(1);
        }
        Sleep(500);
    }
    for (int i = 0; i < 30 && file == INVALID_HANDLE_VALUE; i++) {
        file = CreateFileA(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OVERLAPPED, NULL);
        if (file == INVALID_HANDLE_VALUE) Sleep(100);
    }
    if (file == INVALID_HANDLE_VALUE) fail("cannot open the bootloader");
    if (!WinUsb_Initialize(file, &usb))
        fail("no WinUSB driver: Device Manager, the DFU device, Update driver, Browse, Let me pick, "
             "Universal Serial Bus devices, WinUsb Device");

    /* wTransferSize of the DFU functional descriptor */
    uint8_t d[512];
    ULONG got = 0;
    if (WinUsb_GetDescriptor(usb, USB_CONFIGURATION_DESCRIPTOR_TYPE, 0, 0, d, sizeof d, &got))
        for (ULONG i = 0; i + 1 < got && d[i]; i += d[i])
            if (d[i + 1] == 0x21 && d[i] >= 7) transfer = d[i + 5] | (uint32_t)d[i + 6] << 8;
    if (transfer < 64 || transfer > 4096) transfer = 2048;
    idle();
}

int main(int argc, char **argv) {
    const char *image = NULL, *backup = NULL;
    for (int i = 1; i < argc; i++) {
        if (!strcmp(argv[i], "--backup") && i + 1 < argc) backup = argv[++i];
        else image = argv[i];
    }
    if (!image && !backup) {
        fprintf(stderr, "dfu firmware.bin | dfu --backup file.bin\n");
        return 2;
    }

    static uint8_t data[FLASH_BYTES], back[FLASH_BYTES];
    uint32_t bytes = 0;
    if (image) {
        FILE *f = fopen(image, "rb");
        if (!f) { fprintf(stderr, "cannot open %s\n", image); return 1; }
        bytes = (uint32_t)fread(data, 1, sizeof data, f);
        const int more = fgetc(f) != EOF;
        fclose(f);
        if (!more && bytes == FLASH_BYTES) {                 /* the whole flash: the program in it */
            for (bytes = KEPT_AT; bytes && data[bytes - 1] == 0xFF; bytes--) { }
            bytes = (bytes + 7u) & ~7u;
            printf("%s is a copy of the whole flash: the program in it is taken, the last 8 KB of the chip stay\n", image);
        }
        if (more || bytes < 8 || bytes >= FLASH_BYTES - PAGE_BYTES) { fprintf(stderr, "%s: not a firmware of this chip\n", image); return 1; }
        /* the stack of the vectors is in SRAM or CCM, the start in the flash: else the file is not a firmware */
        uint32_t stack, entry;
        memcpy(&stack, data, 4);
        memcpy(&entry, data + 4, 4);
        if ((stack >> 24 != 0x20 && stack >> 24 != 0x10) || entry >> 24 != 0x08) { fprintf(stderr, "%s: no vectors at its start\n", image); return 1; }
    }

    open_bootloader();
    if (backup) {
        read_flash(back, FLASH_BYTES);
        FILE *f = fopen(backup, "wb");
        if (!f || fwrite(back, 1, FLASH_BYTES, f) != FLASH_BYTES) { fprintf(stderr, "cannot write %s\n", backup); return 1; }
        fclose(f);
        printf("the flash is in %s\n", backup);
    }
    if (image) {
        for (uint32_t at = 0; at < bytes; at += PAGE_BYTES) command(0x41, FLASH_BASE_AT + at);  /* the last page stays */
        printf("erased %lu pages\n", (unsigned long)((bytes + PAGE_BYTES - 1) / PAGE_BYTES));
        idle();
        command(0x21, FLASH_BASE_AT);
        uint16_t block = 2;
        for (uint32_t at = 0; at < bytes; at += transfer, block++) {
            static uint8_t page[4096];
            const uint32_t n = bytes - at < transfer ? bytes - at : transfer;
            memset(page, 0xFF, sizeof page);
            memcpy(page, data + at, n);
            download(block, page, (uint16_t)((n + 7u) & ~7u));
        }
        printf("written %lu bytes\n", (unsigned long)bytes);
        read_flash(back, bytes);
        if (memcmp(back, data, bytes)) { fprintf(stderr, "what is read back differs\n"); return 1; }
        printf("read back: the same\n");
        command(0x21, FLASH_BASE_AT);                        /* leave: the start of the program */
        if (control(0x21, DFU_DNLOAD, 0, NULL, 0) < 0) fail("leaving the bootloader");
        uint8_t s[6];
        control(0xA1, DFU_GETSTATUS, 0, s, 6);
        printf("started\n");
    } else {
        printf("nothing written; the chip stays in the bootloader\n");
    }
    WinUsb_Free(usb);
    CloseHandle(file);
    return 0;
}
