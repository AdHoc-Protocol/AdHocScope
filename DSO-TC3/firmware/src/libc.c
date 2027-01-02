// What the firmware and the AdHoc runtime take from a C library. The image is linked with -nostdlib.
#include <stddef.h>
#include <stdint.h>

void *memcpy(void *restrict dst, const void *restrict src, size_t n)
{
  uint8_t *d = dst;
  const uint8_t *s = src;

  while (n >= 4) // unaligned words are allowed on Cortex-M4
  {
    uint32_t w;
    __builtin_memcpy(&w, s, 4);
    __builtin_memcpy(d, &w, 4);
    d += 4;
    s += 4;
    n -= 4;
  }

  while (n--)
    *d++ = *s++;

  return dst;
}

void *memmove(void *dst, const void *src, size_t n)
{
  uint8_t *d = dst;
  const uint8_t *s = src;

  if (d <= s || d >= s + n)
    return memcpy(dst, src, n);

  while (n--)
    d[n] = s[n];

  return dst;
}

void *memset(void *dst, int c, size_t n)
{
  uint8_t *d = dst;

  while (n--)
    *d++ = (uint8_t)c;

  return dst;
}

int memcmp(const void *a, const void *b, size_t n)
{
  const uint8_t *x = a, *y = b;

  for (; n; n--, x++, y++)
    if (*x != *y)
      return *x - *y;

  return 0;
}

size_t strlen(const char *s)
{
  const char *p = s;

  while (*p)
    p++;

  return p - s;
}

// The runtime ends here when the arena is exhausted or a panic has nowhere to go: a fault, which the
// firmware's hard fault handler reports on the screen.
void abort(void)
{
  for (;;)
    __builtin_trap();
}
