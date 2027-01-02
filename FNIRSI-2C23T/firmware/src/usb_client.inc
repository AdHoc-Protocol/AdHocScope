// Included at the end of usb_msc.c: what a client of the session ( remote.c ) does with the drive and with the updater,
// on the FAT functions of the screenshots and the staging of the update file of the drive. Main loop only, with the
// USB interrupt on.
//
// Capture files are CAPnnnn.ADH in the root directory.

// console_staging ( usb_msc.c ): 1 - a firmware is coming, 2 - it is checked and waits to be applied
static uint32_t console_at;     // bytes of it taken
static uint8_t console_head[8]; // its first bytes: the vector table is judged from 8 of them at once
static raw_fat_volume_t capture_volume; // of the file being read
static uint32_t capture_first, capture_length;

// The drive for a command of a client, unless the computer or an update file of the drive has it.
static uint8_t client_take_drive(void) {
    return !raw_update_scan_pending && !raw_update_streaming && !msc_update_candidate && usb_msc_storage_begin();
}

static drive_result_t capture_mount(raw_fat_volume_t *fat) {
    if (!raw_write_flush() || !raw_fat_mount(fat) || fat->bytes_per_sector > MSC_SECTOR_SIZE ||
        !raw_fat_geometry_valid(fat)) return DRIVE_NO_VOLUME;
    return DRIVE_OK;
}

// The entries of the root directory one after another; msc_root_shadow holds the sector at hand.
typedef struct {
    const raw_fat_volume_t *fat;
    uint32_t cluster; // of the root chain ( FAT32 )
    uint32_t sector;  // of the root region or of the cluster
    uint32_t base;    // byte address of the sector at hand
    uint32_t addr;    // of the entry given last
    uint32_t guard;
    uint16_t off;
    uint8_t failed;
} root_walk_t;

static void root_walk(root_walk_t *w, const raw_fat_volume_t *fat) {
    *w = (root_walk_t){.fat = fat, .cluster = fat->root_cluster};
}

// The next entry, 0 past the end of the directory or on a read error ( failed ).
static const uint8_t *root_next(root_walk_t *w) {
    const raw_fat_volume_t *fat = w->fat;
    if (w->off >= fat->bytes_per_sector) {
        w->off = 0;
        ++w->sector;
    }
    if (!w->off) {
        uint32_t lba;
        if (fat->type == FAT_TYPE_32) {
            if (w->sector >= fat->sectors_per_cluster) {
                w->sector = 0;
                if (!raw_fat_next_cluster(fat, w->cluster, &w->cluster)) {
                    w->failed = 1;
                    return 0;
                }
            }
            if (w->cluster < 2u || raw_fat_cluster_is_eoc(fat, w->cluster) || ++w->guard > 4096u) return 0;
            lba = raw_fat_cluster_lba(fat, w->cluster) + w->sector;
        } else {
            if (w->sector >= fat->root_dir_sectors) return 0;
            lba = fat->root_lba + w->sector;
        }
        if (!raw_fat_read_sector(fat, lba, msc_root_shadow)) {
            w->failed = 1;
            return 0;
        }
        w->base = lba * (uint32_t)fat->bytes_per_sector;
    }
    const uint8_t *entry = msc_root_shadow + w->off;
    w->addr = w->base + w->off;
    w->off = (uint16_t)(w->off + 32u);
    return entry;
}

// The number of CAPnnnn.ADH; -1: the entry is no capture file.
static int32_t capture_number(const uint8_t *e) {
    if (e[0] != 'C' || e[1] != 'A' || e[2] != 'P' || e[7] != ' ' || e[8] != 'A' || e[9] != 'D' || e[10] != 'H' ||
        (e[11] & 0x18u)) return -1;
    int32_t number = 0;
    for (uint8_t i = 3; i < 7u; ++i) {
        if (e[i] < '0' || e[i] > '9') return -1;
        number = number * 10 + (e[i] - '0');
    }
    return number;
}

static void capture_name(uint8_t name[11], uint32_t number) {
    buf_copy(name, (const uint8_t *)"CAP0000 ADH", 11);
    for (uint8_t i = 6; i >= 3u; --i, number /= 10u) name[i] = (uint8_t)('0' + number % 10u);
}

drive_result_t usb_msc_list_captures(capture_add_fn add, void *ctx) {
    raw_fat_volume_t fat;
    root_walk_t walk;
    const uint8_t *e;
    if (!client_take_drive()) return DRIVE_BUSY;
    drive_result_t result = capture_mount(&fat);
    if (result == DRIVE_OK) {
        root_walk(&walk, &fat);
        while ((e = root_next(&walk)) != 0 && e[0]) {
            int32_t number = capture_number(e);
            uint32_t size = le32_at(e + 28);
            if (number > 0 && size <= CAPTURE_MAX_BYTES) add((uint16_t)number, size, ctx);
        }
        if (walk.failed) result = DRIVE_ERROR;
    }
    usb_msc_storage_end();
    return result;
}

static drive_result_t capture_write(capture_source_fn source, void *ctx, uint16_t *number) {
    raw_fat_volume_t fat;
    root_walk_t walk;
    const uint8_t *e;
    uint32_t slot = 0, after = 0, last = 0;
    uint8_t at_end = 0;
    drive_result_t result = capture_mount(&fat);
    if (result != DRIVE_OK) return result;
    root_walk(&walk, &fat);
    while ((e = root_next(&walk)) != 0) {
        if (!e[0] || e[0] == 0xE5u) {
            if (!slot) {
                slot = walk.addr;
                at_end = !e[0];
            }
            if (!e[0]) break;
            continue;
        }
        int32_t n = capture_number(e);
        if (n > (int32_t)last) last = (uint32_t)n;
    }
    // what follows the end marker is not of the directory: the entry taking its place ends it anew
    if (at_end && slot == walk.addr && root_next(&walk)) after = walk.addr;
    if (walk.failed) return DRIVE_ERROR;
    if (!slot || last >= 9999u) return DRIVE_NO_SLOT;

    uint32_t cluster_bytes = (uint32_t)fat.bytes_per_sector * fat.sectors_per_cluster;
    uint16_t most = (uint16_t)((CAPTURE_MAX_BYTES + cluster_bytes - 1u) / cluster_bytes);
    if (!raw_fat_find_free_clusters(&fat, most)) return DRIVE_FULL;

    // the data first, into clusters that are still free: the file appears only when it is whole
    uint32_t size = 0;
    uint8_t more = 1;
    for (uint16_t c = 0; more && c < most; ++c) {
        uint32_t lba = raw_fat_cluster_lba(&fat, raw_screenshot_clusters[c]);
        for (uint8_t s = 0; more && s < fat.sectors_per_cluster; ++s) {
            uint32_t addr = (lba + s) * (uint32_t)fat.bytes_per_sector;
            uint16_t n = 0;
            while (n < fat.bytes_per_sector) {
                uint32_t got = source(ctx, msc_root_shadow + n, (uint32_t)(fat.bytes_per_sector - n));
                if (!got) {
                    more = 0;
                    break;
                }
                n = (uint16_t)(n + got);
            }
            if (!n) break;
            buf_zero(msc_root_shadow + n, (uint16_t)(fat.bytes_per_sector - n));
            if (!raw_storage_write_bytes(addr, msc_root_shadow, fat.bytes_per_sector)) return DRIVE_ERROR;
            raw_write_loaded = 0;
            if (!w25q_read(addr, raw_write_sector, n) || !buf_equal(msc_root_shadow, raw_write_sector, n))
                return DRIVE_ERROR;
            size += n;
        }
    }
    if (!size || size > CAPTURE_MAX_BYTES) return DRIVE_ERROR;

    uint16_t used = (uint16_t)((size + cluster_bytes - 1u) / cluster_bytes);
    if (!raw_fat_link_clusters(&fat, used)) {
        (void)raw_fat_write_cluster_range(&fat, 0, used, 1);
        return DRIVE_ERROR;
    }
    uint8_t entry[32];
    buf_zero(entry, sizeof(entry));
    capture_name(entry, last + 1u);
    entry[11] = 0x20;
    put_le16(entry + 20, (uint16_t)(raw_screenshot_clusters[0] >> 16));
    put_le16(entry + 26, (uint16_t)raw_screenshot_clusters[0]);
    put_le32(entry + 28, size);
    const uint8_t end = 0;
    if ((after && !raw_storage_write_bytes(after, &end, 1)) ||
        !raw_storage_write_bytes(slot, entry, sizeof(entry))) {
        (void)raw_fat_write_cluster_range(&fat, 0, used, 1);
        return DRIVE_ERROR;
    }
    *number = (uint16_t)(last + 1u);
    return DRIVE_OK;
}

drive_result_t usb_msc_save_capture(capture_source_fn source, void *ctx, uint16_t *number) {
    if (logo_update_write_protect || !client_take_drive()) return DRIVE_BUSY;
    drive_result_t result = capture_write(source, ctx, number);
    raw_write_loaded = 0;
    raw_write_dirty = 0;
    if (usb_configured) msc_unit_attention = MSC_MEDIA_REFRESH; // the computer reads the drive anew
    usb_msc_storage_end();
    return result;
}

// The entry of file `number`: its address and a copy of it.
static drive_result_t capture_find(const raw_fat_volume_t *fat, uint16_t number, uint32_t *addr, uint8_t entry[32]) {
    root_walk_t walk;
    const uint8_t *e;
    root_walk(&walk, fat);
    while ((e = root_next(&walk)) != 0 && e[0]) {
        if (capture_number(e) == number) {
            buf_copy(entry, e, 32);
            *addr = walk.addr;
            return DRIVE_OK;
        }
    }
    return walk.failed ? DRIVE_ERROR : DRIVE_NO_FILE;
}

drive_result_t usb_msc_open_capture(uint16_t number, uint32_t *size) {
    uint32_t addr;
    uint8_t entry[32];
    if (!client_take_drive()) return DRIVE_BUSY;
    drive_result_t result = capture_mount(&capture_volume);
    if (result == DRIVE_OK) result = capture_find(&capture_volume, number, &addr, entry);
    if (result == DRIVE_OK) {
        capture_first = raw_fat_entry_cluster(&capture_volume, entry);
        capture_length = le32_at(entry + 28);
        if (capture_length > CAPTURE_MAX_BYTES) result = DRIVE_NO_FILE;
        else *size = capture_length;
    }
    usb_msc_storage_end();
    return result;
}

static drive_result_t capture_copy(uint32_t offset, uint8_t *dst, uint32_t len) {
    const raw_fat_volume_t *fat = &capture_volume;
    uint32_t cluster_bytes = (uint32_t)fat->bytes_per_sector * fat->sectors_per_cluster;
    uint32_t cluster = capture_first, end = raw_fat_cluster_count(fat) + 2u;
    for (uint32_t skip = offset / cluster_bytes; skip; --skip) {
        if (cluster < 2u || cluster >= end || !raw_fat_next_cluster(fat, cluster, &cluster)) return DRIVE_ERROR;
    }
    uint32_t inner = offset % cluster_bytes;
    while (len) {
        if (cluster < 2u || cluster >= end) return DRIVE_ERROR;
        uint32_t chunk = cluster_bytes - inner < len ? cluster_bytes - inner : len;
        if (!w25q_read(raw_fat_cluster_lba(fat, cluster) * (uint32_t)fat->bytes_per_sector + inner, dst,
                       (uint16_t)chunk)) return DRIVE_ERROR;
        dst += chunk;
        len -= chunk;
        inner = 0;
        if (len && !raw_fat_next_cluster(fat, cluster, &cluster)) return DRIVE_ERROR;
    }
    return DRIVE_OK;
}

drive_result_t usb_msc_read_capture(uint32_t offset, uint8_t *dst, uint32_t len) {
    if (offset > capture_length || len > capture_length - offset) return DRIVE_ERROR;
    if (!usb_msc_storage_begin()) return DRIVE_BUSY;
    drive_result_t result = raw_write_flush() ? capture_copy(offset, dst, len) : DRIVE_ERROR;
    usb_msc_storage_end();
    return result;
}

static drive_result_t capture_remove(uint16_t number) {
    raw_fat_volume_t fat;
    uint32_t addr;
    uint8_t entry[32];
    drive_result_t result = capture_mount(&fat);
    if (result == DRIVE_OK) result = capture_find(&fat, number, &addr, entry);
    if (result != DRIVE_OK) return result;
    uint8_t checksum = 0;
    for (uint8_t i = 0; i < 11u; ++i)
        checksum = (uint8_t)(((checksum & 1u) << 7) + (checksum >> 1) + entry[i]);
    uint32_t first = raw_fat_entry_cluster(&fat, entry), size = le32_at(entry + 28);
    if (!raw_fat_mark_deleted(&fat, addr, checksum)) return DRIVE_ERROR;
    // the clusters are freed only when the chain is as long as the file says
    uint32_t cluster_bytes = (uint32_t)fat.bytes_per_sector * fat.sectors_per_cluster;
    uint32_t count = size ? 1u + (size - 1u) / cluster_bytes : 0u;
    uint32_t cluster = first, last = raw_fat_cluster_count(&fat) + 1u;
    while (count && cluster >= 2u && cluster <= last && raw_fat_next_cluster(&fat, cluster, &cluster)) --count;
    if (size && !count && raw_fat_cluster_is_eoc(&fat, cluster) && !raw_fat_release_chain(&fat, first))
        return DRIVE_ERROR;
    return DRIVE_OK;
}

drive_result_t usb_msc_delete_capture(uint16_t number) {
    if (logo_update_write_protect || !client_take_drive()) return DRIVE_BUSY;
    drive_result_t result = capture_remove(number);
    raw_write_loaded = 0;
    raw_write_dirty = 0;
    if (result == DRIVE_OK && usb_configured) msc_unit_attention = MSC_MEDIA_REFRESH;
    usb_msc_storage_end();
    return result;
}

// ---------------------------------------------------------------- a new firmware from a client

drive_result_t usb_msc_update_begin(uint32_t size) {
    fw_update_status_t status;
    fw_update_status(&status);
    if (status.state == FW_UPDATE_STATE_APPLYING || !client_take_drive()) return DRIVE_BUSY;
    fw_update_clear();
    raw_fat_volume_t fat;
    uint8_t mounted = capture_mount(&fat) == DRIVE_OK; // wanted only when the factory logo has to be kept first
    uint8_t ok = fw_update_check_power() &&
        fw_update_note_file(RAW_UPDATE_STAGE_BASE_LBA, size, mounted ? raw_fat_backup_stock_logo : 0, &fat);
    usb_msc_storage_end();
    console_staging = ok;
    console_at = 0;
    return ok ? DRIVE_OK : DRIVE_ERROR;
}

static void console_stage(uint32_t offset, const uint8_t *data, uint32_t len) {
    while (len) {
        uint32_t chunk = 512u - (offset & 511u);
        if (chunk > len) chunk = len;
        fw_update_usb_data(RAW_UPDATE_STAGE_BASE_LBA + offset / 512u, (uint16_t)(offset & 511u), data, (uint16_t)chunk);
        offset += chunk;
        data += chunk;
        len -= chunk;
    }
}

void usb_msc_update_write(const uint8_t *data, uint32_t len) {
    if (console_staging != 1u) return;
    while (console_at < sizeof(console_head) && len) {
        console_head[console_at++] = *data++;
        --len;
        if (console_at == sizeof(console_head)) console_stage(0, console_head, sizeof(console_head));
    }
    if (len) {
        console_stage(console_at, data, len);
        console_at += len;
    }
}

uint8_t usb_msc_update_end(uint32_t crc32) {
    fw_update_status_t status;
    if (console_staging != 1u) return 0;
    fw_update_status(&status);
    // what is checked is what lies in the staging flash: the transfer and the programming at once
    if (status.state == FW_UPDATE_STATE_READY && console_at == status.expected_size &&
        crc32_ieee(fw_update_staged(), console_at) == crc32) {
        console_staging = 2u;
        return 1;
    }
    console_staging = 0;
    fw_update_staging_failed(); // the reason already there stays
    return 0;
}

void usb_msc_update_abort(void) {
    if (console_staging != 1u) return;
    console_staging = 0;
    fw_update_clear();
}

void usb_msc_update_apply(void) {
    if (console_staging != 2u) return;
    console_staging = 0;
    if (!fw_update_request_apply()) fw_update_staging_failed();
    else raw_update_scan_pending = 0; // an update file of the computer does not stop the installation
}
