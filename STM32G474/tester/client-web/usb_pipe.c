/* usb-pipe [serial number]: the bytes of the instrument on stdin and stdout, for programs that have no USB of
   their own. The session lasts while it runs; it ends when stdin closes or the instrument is gone. WinUSB on Windows,
   usbfs on Linux: no library of a third party.

   stdin carries records: a length ( 2 bytes, low first ) and that many bytes to send. stdout: the bytes as they are. */
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define VID 0x1209              /* kept equal in firmware/src/usb.h and client-web/core/usb.web.ts */
#define PID 0x0003
#define REQ_OPEN 1
#define EP_IN  0x81
#define EP_OUT 0x02
#define FLIGHT 8
#define BLOCK 4096

#ifdef _WIN32
#include <windows.h>
#include <setupapi.h>
#include <winusb.h>

/* the class the instrument names in its Microsoft descriptor, see firmware/src/usb.c */
static const GUID instrument = { 0xF7E9A4EE, 0x4E0E, 0x457B, { 0x89, 0x58, 0x21, 0xE9, 0x88, 0xD2, 0x63, 0xAC } };

static HANDLE device;
static WINUSB_INTERFACE_HANDLE usb;

static void die(const char *why) { fprintf(stderr, "%s (error %lu)\n", why, GetLastError()); exit(1); }

static int matches(const char *path, const char *serial) {
    if (!serial) return 1;
    for (size_t n = strlen(serial); *path; path++) if (!_strnicmp(path, serial, n)) return 1;
    return 0;
}

static void open_device(const char *serial) {
    HDEVINFO set = SetupDiGetClassDevsA(&instrument, NULL, NULL, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    SP_DEVICE_INTERFACE_DATA face = { .cbSize = sizeof face };
    DWORD busy = 0;
    for (DWORD i = 0; set != INVALID_HANDLE_VALUE && SetupDiEnumDeviceInterfaces(set, NULL, &instrument, i, &face); i++) {
        static union { SP_DEVICE_INTERFACE_DETAIL_DATA_A detail; char room[1024]; } u;
        u.detail.cbSize = sizeof u.detail;
        if (!SetupDiGetDeviceInterfaceDetailA(set, &face, &u.detail, sizeof u, NULL, NULL)) continue;
        if (!matches(u.detail.DevicePath, serial)) continue;
        device = CreateFileA(u.detail.DevicePath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
        if (device != INVALID_HANDLE_VALUE && WinUsb_Initialize(device, &usb)) return;
        busy = GetLastError();
        if (device != INVALID_HANDLE_VALUE) CloseHandle(device);
    }
    if (busy) fprintf(stderr, "cannot open the tester: another program holds it (error %lu)\n", busy);
    else fprintf(stderr, "the tester is not found\n");
    exit(1);
}

static void control(int request, int value) {
    WINUSB_SETUP_PACKET s = { .RequestType = 0x41, .Request = (UCHAR)request, .Value = (USHORT)value };
    ULONG n;
    if (!WinUsb_ControlTransfer(usb, s, NULL, 0, &n, NULL)) die("the tester does not answer");
}

static DWORD WINAPI from_device(void *unused) {
    static UCHAR buf[FLIGHT][BLOCK];
    static OVERLAPPED o[FLIGHT];
    HANDLE out = GetStdHandle(STD_OUTPUT_HANDLE);
    int head = 0, count = 0;
    (void)unused;
    for (int i = 0; i < FLIGHT; i++) o[i].hEvent = CreateEventA(NULL, TRUE, FALSE, NULL);
    for (;;) {
        /* several reads wait at once, so the instrument is not held between two of them */
        while (count < FLIGHT) {
            const int i = (head + count) % FLIGHT;
            if (!WinUsb_ReadPipe(usb, EP_IN, buf[i], BLOCK, NULL, &o[i]) && GetLastError() != ERROR_IO_PENDING) die("the tester is gone");
            count++;
        }
        ULONG n;
        if (!WinUsb_GetOverlappedResult(usb, &o[head], &n, TRUE)) {
            const DWORD why = GetLastError();
            WinUsb_ResetPipe(usb, EP_IN);       /* a pipe halted by an error: both ends start anew */
            SetLastError(why);
            die("the tester is gone");
        }
        for (ULONG at = 0, w; at < n; at += w)
            if (!WriteFile(out, buf[head] + at, n - at, &w, NULL)) exit(0);
        head = (head + 1) % FLIGHT;
        count--;
    }
}

static void start(const char *serial) {
    open_device(serial);
    UCHAR on = 1;
    ULONG limit = 1000;
    WinUsb_SetPipePolicy(usb, EP_IN, RAW_IO, 1, &on);                   /* the reads go to the bus as they are asked */
    WinUsb_SetPipePolicy(usb, EP_OUT, PIPE_TRANSFER_TIMEOUT, sizeof limit, &limit);
    /* The pipes are not reset here: Windows does not turn its own packet parity back with the device's, and the first
       packet after would be lost - every other opening. They stay in step from one program to the next. */
    control(REQ_OPEN, 0);
    Sleep(30);
    control(REQ_OPEN, 1);
    /* The reads are asked only after the instrument is open: asked before, they would take what the last session left in
       it ( the end of a frame the console never waited for ). */
    CreateThread(NULL, 0, from_device, NULL, 0, NULL);
}

static int input(void *p, size_t n) {
    HANDLE in = GetStdHandle(STD_INPUT_HANDLE);
    for (char *at = p; n; ) {
        DWORD got;
        if (!ReadFile(in, at, (DWORD)n, &got, NULL) || !got) return 0;
        at += got;
        n -= got;
    }
    return 1;
}

static void output(const void *p, size_t n) {
    ULONG done;
    if (!WinUsb_WritePipe(usb, EP_OUT, (PUCHAR)p, (ULONG)n, &done, NULL)) die("the tester takes nothing");
}

int main(int argc, char **argv) {
    static uint8_t buf[0x10000];
    start(argc > 1 ? argv[1] : NULL);
    uint8_t head[2];
    while (input(head, 2)) {
        const unsigned n = head[0] | head[1] << 8;
        if (!input(buf, n)) break;
        output(buf, n);
    }
    control(REQ_OPEN, 0);
    return 0;
}

#elif defined(__linux__)
#include <dirent.h>
#include <errno.h>
#include <fcntl.h>
#include <linux/usbdevice_fs.h>
#include <poll.h>
#include <sys/ioctl.h>
#include <unistd.h>

static int fd;
static struct usbdevfs_urb urb[FLIGHT];
static uint8_t blocks[FLIGHT][BLOCK];
static int flying;

static void die(const char *why) { perror(why); exit(1); }

/* one line of a file of the device under /sys */
static int attribute(const char *name, const char *file, char *to, size_t room) {
    char path[512];
    snprintf(path, sizeof path, "/sys/bus/usb/devices/%s/%s", name, file);
    FILE *f = fopen(path, "r");
    if (!f) return 0;
    const int ok = fgets(to, (int)room, f) != NULL;
    fclose(f);
    if (ok) to[strcspn(to, "\n")] = 0;
    return ok;
}

static void open_device(const char *serial) {
    DIR *dir = opendir("/sys/bus/usb/devices");
    for (struct dirent *d; dir && (d = readdir(dir)); ) {
        char vid[8], pid[8], bus[8], dev[8], number[64] = "";
        if (!attribute(d->d_name, "idVendor", vid, sizeof vid) || strtoul(vid, 0, 16) != VID) continue;
        if (!attribute(d->d_name, "idProduct", pid, sizeof pid) || strtoul(pid, 0, 16) != PID) continue;
        attribute(d->d_name, "serial", number, sizeof number);
        if (serial && strcmp(serial, number)) continue;
        if (!attribute(d->d_name, "busnum", bus, sizeof bus) || !attribute(d->d_name, "devnum", dev, sizeof dev)) continue;
        char path[64];
        snprintf(path, sizeof path, "/dev/bus/usb/%03d/%03d", atoi(bus), atoi(dev));
        fd = open(path, O_RDWR);
        if (fd < 0) { fprintf(stderr, "cannot open %s: %s ( a udev rule gives the right, see README )\n", path, strerror(errno)); exit(1); }
        unsigned face = 0;
        if (ioctl(fd, USBDEVFS_CLAIMINTERFACE, &face) < 0) die("cannot open the tester: another program holds it");
        closedir(dir);
        return;
    }
    fprintf(stderr, "the tester is not found\n");
    exit(1);
}

static void control(int request, int value) {
    struct usbdevfs_ctrltransfer s = { .bRequestType = 0x41, .bRequest = (uint8_t)request, .wValue = (uint16_t)value, .timeout = 1000 };
    if (ioctl(fd, USBDEVFS_CONTROL, &s) < 0) die("the tester does not answer");
}

static void submit(struct usbdevfs_urb *u) {
    const int i = (int)(u - urb);
    memset(u, 0, sizeof *u);
    u->type = USBDEVFS_URB_TYPE_BULK;
    u->endpoint = EP_IN;
    u->buffer = blocks[i];
    u->buffer_length = BLOCK;
    if (ioctl(fd, USBDEVFS_SUBMITURB, u) < 0) die("the tester is gone");
    flying++;
}

/* The reads that have ended go to stdout, in the order they were asked in; 0 - none had. */
static int reap(void) {
    struct usbdevfs_urb *u;
    int some = 0;
    while (ioctl(fd, USBDEVFS_REAPURBNDELAY, &u) == 0) {
        flying--;
        some = 1;
        if (u->status) { fprintf(stderr, "the tester is gone\n"); exit(1); }
        for (int at = 0, w; at < u->actual_length; at += w)
            if ((w = (int)write(1, (char *)u->buffer + at, (size_t)(u->actual_length - at))) <= 0) exit(0);
        submit(u);
    }
    if (errno != EAGAIN) die("the tester is gone");
    return some;
}

static void start(const char *serial) {
    open_device(serial);
    unsigned in = EP_IN, out = EP_OUT;
    ioctl(fd, USBDEVFS_CLEAR_HALT, &in);
    ioctl(fd, USBDEVFS_CLEAR_HALT, &out);
    control(REQ_OPEN, 0);
    usleep(30000);
    control(REQ_OPEN, 1);
    /* The reads are asked only after the instrument is open: asked before, they would take what the last session left in
       it ( the end of a frame the console never waited for ). */
    for (int i = 0; i < FLIGHT; i++) submit(&urb[i]);
}

static int input(void *p, size_t n) {
    for (char *at = p; n; ) {
        const ssize_t got = read(0, at, n);
        if (got <= 0) return 0;
        at += got;
        n -= (size_t)got;
    }
    return 1;
}

static void output(const void *p, size_t n) {
    struct usbdevfs_bulktransfer b = { .ep = EP_OUT, .len = (unsigned)n, .timeout = 1000, .data = (void *)p };
    if (ioctl(fd, USBDEVFS_BULK, &b) < 0) die("the tester takes nothing");
}

int main(int argc, char **argv) {
    static uint8_t buf[0x10000];
    start(argc > 1 ? argv[1] : NULL);
    struct pollfd p[2] = { { 0, POLLIN, 0 }, { fd, POLLOUT, 0 } };
    for (;;) {
        if (poll(p, 2, -1) < 0) break;
        if (p[1].revents) reap();
        if (p[0].revents) {
            uint8_t head[2];
            if (!input(head, 2)) break;
            const unsigned n = head[0] | head[1] << 8;
            if (!input(buf, n)) break;
            output(buf, n);
        }
    }
    control(REQ_OPEN, 0);
    return 0;
}

#else
int main(void) {
    fprintf(stderr, "usb-pipe: no access to USB for this system yet; the web page works through the browser\n");
    return 1;
}
#endif
