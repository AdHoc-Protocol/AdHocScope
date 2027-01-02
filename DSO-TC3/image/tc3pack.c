// SPDX-License-Identifier: GPL-3.0-or-later
// Builds the update file of a DSO-TC3: the stock V0.3 firmware, twelve 4-byte hooks into it, and the extension.
//
//   tc3pack <stock DSO-TC3_V0.3.s19> <extension.elf> <out.s19>
//
// The update file is not an S-record: 32 bytes of header, then the flash image from 0x08003FE0 ( the bootloader
// skips its first 32 bytes ), every byte XOR the key the header gives. The layout and the first nine hooks are those of
// build_custom_fw.py and repack_firmware.py of github.com/edupsousa/dso-tc3-custom ( GPL-3.0 ), which this replaces;
// the last three are of this project: the renderer, and the watchdog calls inside the two waits for a burst.
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

enum
{
  HEADER     = 0x20,
  APP        = 0x08004000,
  EXT        = 0x0805E000,
  CONFIG     = 0x0807F000, // calibration of the instrument: never written
  BASE       = APP - HEADER,
  STOCK_SIZE = 365964,
  IMAGE_MAX  = CONFIG - BASE,
  ELF_MAX    = 4 << 20,
};

static uint8_t stock[STOCK_SIZE + 1], image[IMAGE_MAX], elf[ELF_MAX], out[HEADER + IMAGE_MAX + 1];

static void fail(const char *what, const char *detail)
{
  fprintf(stderr, "tc3pack: %s%s%s\n", what, detail ? ": " : "", detail ? detail : "");
  exit(1);
}

static uint32_t get16(const uint8_t *p) { return (uint32_t)p[0] | (uint32_t)p[1] << 8; }
static uint32_t get32(const uint8_t *p) { return get16(p) | get16(p + 2) << 16; }

static void put32(uint8_t *p, uint32_t v)
{
  for (int i = 0; i < 4; i++)
    p[i] = (uint8_t)(v >> (8 * i));
}

static size_t read_file(const char *path, uint8_t *to, size_t room)
{
  FILE *f = fopen(path, "rb");
  if (!f)
    fail("cannot open", path);
  const size_t n = fread(to, 1, room, f);
  if (ferror(f) || n == room)
    fail("cannot read, or too large", path);
  fclose(f);
  return n;
}

// ---------------------------------------------------------------- the extension

static size_t elf_size;

static const uint8_t *elf_at(uint32_t offset, uint32_t size)
{
  if (offset > elf_size || size > elf_size - offset)
    fail("broken ELF", NULL);
  return elf + offset;
}

// The loadable bytes of the extension, at their place in the image. Returns the offset of their end.
static uint32_t load_extension(void)
{
  const uint8_t *h = elf_at(0, 52);
  if (memcmp(h, "\177ELF\1\1", 6) || get16(h + 18) != 40)
    fail("not an ELF of a 32-bit ARM", NULL);

  const uint32_t phoff = get32(h + 28), phentsize = get16(h + 42), phnum = get16(h + 44);
  uint32_t end = EXT - BASE;

  for (uint32_t i = 0; i < phnum; i++)
  {
    const uint8_t *p = elf_at(phoff + i * phentsize, 32);
    const uint32_t offset = get32(p + 4), at = get32(p + 12), size = get32(p + 16); // at - where it lies in flash
    if (get32(p) != 1 || !size)
      continue;
    if (at < EXT || at >= CONFIG || size > CONFIG - at)
      fail("a segment of the extension is outside its flash region", NULL);
    memcpy(image + (at - BASE), elf_at(offset, size), size);
    if (at - BASE + size > end)
      end = at - BASE + size;
  }

  return end;
}

static uint32_t symbol(const char *name)
{
  const uint8_t *h = elf_at(0, 52);
  const uint32_t shoff = get32(h + 32), shentsize = get16(h + 46), shnum = get16(h + 48);

  for (uint32_t i = 0; i < shnum; i++)
  {
    const uint8_t *s = elf_at(shoff + i * shentsize, 40);
    if (get32(s + 4) != 2) // SHT_SYMTAB
      continue;

    const uint8_t *names_header = elf_at(shoff + get32(s + 24) * shentsize, 40);
    const uint32_t names_size = get32(names_header + 20);
    const char *names = (const char *)elf_at(get32(names_header + 16), names_size);
    const uint32_t size = get32(s + 20);
    const uint8_t *table = elf_at(get32(s + 16), size);
    const size_t length = strlen(name) + 1;

    for (uint32_t at = 0; at + 16 <= size; at += 16)
    {
      const uint32_t n = get32(table + at);
      if (n < names_size && length <= names_size - n && !memcmp(names + n, name, length))
      {
        const uint32_t address = get32(table + at + 4) & ~1u; // without the Thumb bit
        if (address < EXT || address >= CONFIG)
          fail("a hook symbol is outside the extension", name);
        return address;
      }
    }
  }

  fail("the extension has no such symbol", name);
  return 0;
}

// ---------------------------------------------------------------- the hooks

// Thumb `bl target` placed at `at`, as the two halfwords of its 4 bytes.
static uint32_t bl(uint32_t at, uint32_t target)
{
  const int32_t offset = (int32_t)(target - (at + 4));
  if (offset < -(1 << 24) || offset >= (1 << 24) || (offset & 1))
    fail("a call is out of the reach of bl", NULL);

  const uint32_t u = (uint32_t)offset;
  const uint32_t s = u >> 24 & 1, j1 = (u >> 23 & 1) ^ s ^ 1, j2 = (u >> 22 & 1) ^ s ^ 1;
  const uint32_t first = 0xF000u | s << 10 | (u >> 12 & 0x3FF);
  const uint32_t second = 0xD000u | j1 << 13 | j2 << 11 | (u >> 1 & 0x7FF);
  return first | second << 16;
}

typedef enum
{
  VECTOR, // a word of the vector table: now the address of the symbol
  CALL,   // `bl stock`: now calls the symbol, which wraps the stock routine
  NOPS,   // `bl stock`: removed
  WORD,   // the 4 bytes `stock`: now `bl symbol`
} Kind;

typedef struct
{
  Kind kind;
  uint32_t at, stock;
  const char *symbol;
} Hook;

static const Hook hooks[] = {
  {CALL,   0x080075FC, 0x08013F08, "extension_dispatch"},         // the console call of the USB receive
  {VECTOR, 0x0800406C, 0x08005981, "extension_dma_isr"},          // DMA1_CH1
  {VECTOR, 0x08004088, 0x08004A4D, "extension_adc_isr"},          // ADC1_2
  {CALL,   0x08006AA0, 0x080074D0, "extension_wait_hook"},        // the wait and copy of the fast timebases
  {CALL,   0x0802A5D4, 0x08007CB0, "extension_ui_hook"},          // the main loop: the key consumer
  {CALL,   0x08005C66, 0x08005DA0, "extension_gen_apply_hook"},   // generator apply, boot
  {CALL,   0x08012DF4, 0x08005DA0, "extension_gen_apply_hook"},   // generator apply, screen body
  {NOPS,   0x0800FC44, 0x08005DA0, NULL},                         // the generator reset on entering the scope
  {WORD,   0x08010F1A, 0x6094F8C4, "extension_gen_screen_enter"}, // generator screen entry: str.w r6,[r4,#0x94]
  {CALL,   0x0802A5E4, 0x08006A94, "extension_render_hook"},      // the main loop: the trace and the measurements
  {CALL,   0x080074F8, 0x0801479C, "extension_wait_poll"},        // the wait for a burst, 10 us/div and slower
  {CALL,   0x08007540, 0x0801479C, "extension_wait_poll"},        // the wait for a burst, 1, 2 and 5 us/div
};

enum { HOOKS = sizeof hooks / sizeof hooks[0] };

static void apply(const Hook *h)
{
  uint8_t *p = image + (h->at - BASE);
  const uint32_t expected = h->kind == CALL || h->kind == NOPS ? bl(h->at, h->stock) : h->stock;

  if (get32(p) != expected)
  {
    fprintf(stderr, "tc3pack: at 0x%08X the firmware has %08X, expected %08X: not the stock V0.3\n",
        (unsigned)h->at, (unsigned)get32(p), (unsigned)expected);
    exit(1);
  }

  const uint32_t target = h->symbol ? symbol(h->symbol) : 0;
  put32(p, h->kind == VECTOR ? target | 1 : h->kind == NOPS ? 0xBF00BF00u : bl(h->at, target));
  printf("  0x%08X %08X -> %08X %s\n", (unsigned)h->at, (unsigned)expected, (unsigned)get32(p),
      h->symbol ? h->symbol : "nop nop");
}

// ---------------------------------------------------------------- the file

int main(int argc, char **argv)
{
  if (argc != 4)
    fail("usage: tc3pack <stock .s19> <extension .elf> <out .s19>", NULL);

  if (read_file(argv[1], stock, sizeof stock) != STOCK_SIZE)
    fail("not the stock V0.3 file, its size differs", argv[1]);
  elf_size = read_file(argv[2], elf, sizeof elf);

  const uint8_t key = stock[0] ^ stock[1] ^ stock[0x1E] ^ stock[0x1F];
  static const uint8_t magic[4] = {0x6F, 0x29, 0x4C, 0x64};
  for (int i = 0; i < 4; i++)
    if ((stock[2 + i] ^ key) != magic[i])
      fail("not an update file of this instrument", argv[1]);

  // The flash image: the stock one, erased flash up to the extension, the extension.
  memset(image, 0xFF, sizeof image);
  const uint32_t stock_end = STOCK_SIZE - HEADER;
  for (uint32_t i = 0; i < stock_end; i++)
    image[i] = stock[HEADER + i] ^ key;
  if (stock_end > EXT - BASE)
    fail("the stock image reaches the extension", NULL);

  uint32_t size = load_extension();
  size = (size + 31) & ~31u; // whole packets of the update
  if (size > IMAGE_MAX)
    fail("the image reaches the configuration sector", NULL);

  for (int i = 0; i < HOOKS; i++)
    apply(&hooks[i]);

  memcpy(out, stock, HEADER);
  put32(out + 6, size); // shown by the bootloader only
  for (uint32_t i = 0; i < size; i++)
    out[HEADER + i] = image[i] ^ key;

  FILE *f = fopen(argv[3], "wb");
  if (!f || fwrite(out, 1, HEADER + size, f) != HEADER + size || fclose(f))
    fail("cannot write", argv[3]);

  printf("%s: %u bytes, flash 0x%08X..0x%08X, key 0x%02X\n", argv[3], (unsigned)(HEADER + size), (unsigned)APP,
      (unsigned)(BASE + size - 1), key);
  return 0;
}
