// Host tests of usb_client.inc ( capture files and a new firmware from a client ) on the fake drive and the fake
// updater of bootloader_export.c.
#define main bootloader_export_main
#include "bootloader_export.c"
#undef main

static struct {
    uint16_t number[64];
    uint32_t size[64];
    unsigned count;
} listed;

static void add(uint16_t number, uint32_t size, void *ctx) {
    (void)ctx;
    assert(listed.count < 64);
    listed.number[listed.count] = number;
    listed.size[listed.count++] = size;
}

static uint32_t list(void) {
    listed.count = 0;
    assert(usb_msc_list_captures(add, 0) == DRIVE_OK);
    return listed.count;
}

typedef struct {
    uint32_t size, at, piece;
    uint8_t seed;
} stream_t;

static uint8_t byte_of(uint8_t seed, uint32_t i) { return (uint8_t)(seed + i * 7u + (i >> 8)); }

static uint32_t stream(void *ctx, uint8_t *dst, uint32_t room) {
    stream_t *s = ctx;
    uint32_t n = s->size - s->at;
    if (n > room) n = room;
    if (n > s->piece) n = s->piece;
    for (uint32_t i = 0; i < n; ++i) dst[i] = byte_of(s->seed, s->at + i);
    s->at += n;
    return n;
}

static drive_result_t save(uint32_t size, uint8_t seed, uint16_t *number) {
    stream_t s = {.size = size, .piece = 333, .seed = seed};
    return usb_msc_save_capture(stream, &s, number);
}

static void check(uint16_t number, uint32_t size, uint8_t seed) {
    static uint8_t got[CAPTURE_MAX_BYTES];
    uint32_t length = 0;
    assert(usb_msc_open_capture(number, &length) == DRIVE_OK && length == size);
    for (uint32_t at = 0; at < size;) {
        uint32_t n = size - at < 500u ? size - at : 500u;
        assert(usb_msc_read_capture(at, got + at, n) == DRIVE_OK);
        at += n;
    }
    for (uint32_t i = 0; i < size; ++i) assert(got[i] == byte_of(seed, i));
    assert(usb_msc_read_capture(size, got, 1) == DRIVE_ERROR);
}

static uint32_t allocated(const raw_fat_volume_t *fat) {
    uint32_t n = 0, value;
    for (uint32_t cluster = 2; cluster <= raw_fat_cluster_count(fat) + 1u; ++cluster) {
        assert(raw_fat_next_cluster(fat, cluster, &value));
        n += value != 0;
    }
    return n;
}

static void test_files(uint16_t sector_bytes, uint8_t type, uint8_t spc) {
    raw_fat_volume_t fat = setup(sector_bytes, type, spc);
    uint32_t cluster_bytes = (uint32_t)sector_bytes * spc, before = allocated(&fat), size = 0;
    uint16_t a = 0, b = 0, c = 0;
    usb_ready = usb_configured = 1;
    assert(!list());
    assert(save(4200, 1, &a) == DRIVE_OK && a == 1);
    assert(save(85, 2, &b) == DRIVE_OK && b == 2);
    assert(msc_unit_attention); // the computer is told to read the drive anew
    assert(list() == 2 && listed.number[0] == 1 && listed.size[0] == 4200 && listed.size[1] == 85);
    // the entry that took the place of the end marker ends the directory: the garbage behind it stays unseen
    assert(disk[fat.root_lba * sector_bytes + 96] == 0 || type == FAT_TYPE_32);
    check(a, 4200, 1);
    check(b, 85, 2);
    assert(allocated(&fat) == before + (4200u + cluster_bytes - 1u) / cluster_bytes + 1u);
    for (uint32_t off = 0; off < fat.sectors_per_fat * sector_bytes; ++off)
        assert(disk[fat.fat_lba * sector_bytes + off] == disk[(fat.fat_lba + fat.sectors_per_fat) * sector_bytes + off]);

    assert(usb_msc_delete_capture(a) == DRIVE_OK);
    assert(usb_msc_delete_capture(a) == DRIVE_NO_FILE);
    assert(usb_msc_open_capture(a, &size) == DRIVE_NO_FILE);
    assert(list() == 1 && listed.number[0] == b);
    assert(allocated(&fat) == before + 1u);
    check(b, 85, 2);
    // the number after the highest, in the slot that was freed
    assert(save(600, 3, &c) == DRIVE_OK && c == 3);
    assert(list() == 2 && listed.number[0] == 3 && listed.number[1] == 2);
    check(c, 600, 3);
    assert(!memcmp(disk + fat.root_lba * sector_bytes, "KEEP    CSV", 11));
    assert(usb_msc_delete_capture(b) == DRIVE_OK && usb_msc_delete_capture(c) == DRIVE_OK);
    assert(!list() && allocated(&fat) == before);
}

// More files than one sector of the directory holds.
static void test_many(void) {
    (void)setup(512, FAT_TYPE_16, 1);
    uint16_t number = 0;
    for (uint16_t i = 1; i <= 20; ++i) assert(save(40u + i, (uint8_t)i, &number) == DRIVE_OK && number == i);
    assert(list() == 20 && listed.number[19] == 20);
    for (uint16_t i = 1; i <= 20; ++i) check(i, 40u + i, (uint8_t)i);
}

static void test_refusals(void) {
    raw_fat_volume_t fat = setup(512, FAT_TYPE_12, 1);
    uint16_t number = 0;
    uint32_t size = 0;
    assert(save(0, 1, &number) == DRIVE_ERROR);
    assert(save(CAPTURE_MAX_BYTES + 1u, 1, &number) == DRIVE_OK); // the rest of an endless source is not taken
    assert(list() == 1 && listed.size[0] == CAPTURE_MAX_BYTES);

    fat = setup(512, FAT_TYPE_12, 1);
    usb_ready = 1;
    msc_state = MSC_DISCARD_OUT_DATA; // the computer is writing
    writes = 0;
    assert(save(100, 1, &number) == DRIVE_BUSY && usb_msc_delete_capture(1) == DRIVE_BUSY && !writes);
    assert(usb_msc_open_capture(1, &size) == DRIVE_BUSY && usb_msc_update_begin(20000) == DRIVE_BUSY);
    msc_state = MSC_IDLE;
    raw_update_scan_pending = 1; // the computer has just written: its update file is looked for first
    assert(save(100, 1, &number) == DRIVE_BUSY && !writes);
    raw_update_scan_pending = 0;

    fat = setup(512, FAT_TYPE_12, 1);
    for (uint32_t cluster = 2; cluster <= raw_fat_cluster_count(&fat) + 1u; ++cluster)
        assert(raw_fat_write_entry_copy(&fat, 0, cluster, 0x0FFFu));
    assert(save(100, 1, &number) == DRIVE_FULL);
    assert(disk[fat.root_lba * fat.bytes_per_sector + 32] == 0);

    fat = setup(512, FAT_TYPE_12, 1);
    uint8_t *root = disk + fat.root_lba * fat.bytes_per_sector;
    for (uint32_t i = 0; i < fat.root_dir_sectors * fat.bytes_per_sector / 32u; ++i) {
        memcpy(root + 32u * i, "OTHER      ", 11);
        root[32u * i + 11] = 0x20;
    }
    assert(save(100, 1, &number) == DRIVE_NO_SLOT);

    (void)setup(512, FAT_TYPE_12, 1);
    disk[510] = 0;
    assert(save(100, 1, &number) == DRIVE_NO_VOLUME);
    assert(usb_msc_list_captures(add, 0) == DRIVE_NO_VOLUME);

    // a write that fails at any step leaves no file and no clusters taken
    for (unsigned at = 1; at < 40; ++at) {
        fat = setup(512, FAT_TYPE_12, 1);
        uint32_t before = allocated(&fat);
        fail_write = at;
        drive_result_t result = save(2000, 5, &number);
        fail_write = 0;
        if (result == DRIVE_OK) {
            check(number, 2000, 5);
            break;
        }
        assert(result == DRIVE_ERROR && !list() && allocated(&fat) == before);
    }
}

static uint8_t image[20000];

static void send_image(uint32_t piece) {
    for (uint32_t at = 0; at < sizeof(image); at += piece)
        usb_msc_update_write(image + at, sizeof(image) - at < piece ? sizeof(image) - at : piece);
}

static void test_update(void) {
    for (uint32_t i = 0; i < sizeof(image); ++i) image[i] = byte_of(9, i);
    const uint32_t crc = crc32_ieee(image, sizeof(image));
    static const uint32_t pieces[] = {1, 3, 8, 61, 512, 1000, sizeof(image)};
    for (unsigned i = 0; i < sizeof(pieces) / sizeof(pieces[0]); ++i) {
        (void)setup(512, FAT_TYPE_12, 1);
        ready_when_whole = apply_answer = 1;
        low_battery = 0;
        assert(usb_msc_update_begin(sizeof(image)) == DRIVE_OK);
        send_image(pieces[i]);
        assert(!memcmp(staged_image, image, sizeof(image)));
        usb_msc_update_apply(); // not checked yet: nothing
        assert(test_update_status.state == FW_UPDATE_STATE_READY);
        assert(usb_msc_update_end(crc));
        usb_msc_update_abort(); // the client may go: the checked image is installed
        assert(test_update_status.state == FW_UPDATE_STATE_READY);
        raw_update_scan_pending = 1; // the computer writes meanwhile
        usb_msc_update_apply();
        assert(test_update_status.state == FW_UPDATE_STATE_APPLYING && !raw_update_scan_pending);
    }
    (void)setup(512, FAT_TYPE_12, 1);
    assert(usb_msc_update_begin(sizeof(image)) == DRIVE_OK);
    send_image(512);
    assert(!usb_msc_update_end(crc ^ 1u) && test_update_status.state == FW_UPDATE_STATE_ERROR);
    test_update_status.state = FW_UPDATE_STATE_IDLE;
    usb_msc_update_apply();
    assert(test_update_status.state == FW_UPDATE_STATE_IDLE);

    assert(usb_msc_update_begin(sizeof(image)) == DRIVE_OK);
    usb_msc_update_write(image, 4000); // broken off
    usb_msc_update_abort();
    assert(test_update_status.state == FW_UPDATE_STATE_IDLE && !console_staging);
    usb_msc_update_write(image + 4000, 100);
    assert(!usb_msc_update_end(crc));

    low_battery = 1;
    assert(usb_msc_update_begin(sizeof(image)) == DRIVE_ERROR && !console_staging);
    assert(test_update_status.error == FW_UPDATE_ERR_BATTERY);
}

int main(void) {
    test_files(4096, FAT_TYPE_12, 1); // as on the device
    test_files(512, FAT_TYPE_12, 1);
    test_files(4096, FAT_TYPE_12, 2);
    test_files(512, FAT_TYPE_16, 1);
    test_files(512, FAT_TYPE_32, 1);
    test_many();
    test_refusals();
    test_update();
    puts("captures and firmware of a client passed (" HW_TARGET_NAME ")");
}
