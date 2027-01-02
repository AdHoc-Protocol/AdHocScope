/* The peripheral functions of at32f403a_407.h that are more than a register write. */
#include "at32f403a_407.h"

void gpio_default_para_init(gpio_init_type *s)
{
    s->gpio_pins = 0xFFFFu;
    s->gpio_mode = GPIO_MODE_INPUT;
    s->gpio_out_type = GPIO_OUTPUT_PUSH_PULL;
    s->gpio_pull = GPIO_PULL_NONE;
    s->gpio_drive_strength = GPIO_DRIVE_STRENGTH_STRONGER;
}

/* Four bits a pin: CNF[3:2] MODE[1:0]; the direction of a pulled input is the pin's output bit. */
void gpio_init(gpio_type *port, const gpio_init_type *s)
{
    uint32_t nibble;
    switch (s->gpio_mode) {
    case GPIO_MODE_OUTPUT: nibble = (uint32_t)s->gpio_out_type << 2 | (uint32_t)s->gpio_drive_strength; break;
    case GPIO_MODE_MUX:    nibble = 0x8u | (uint32_t)s->gpio_out_type << 2 | (uint32_t)s->gpio_drive_strength; break;
    case GPIO_MODE_ANALOG: nibble = 0x0u; break;
    default:
        nibble = s->gpio_pull == GPIO_PULL_NONE ? 0x4u : 0x8u;
        if (s->gpio_pull == GPIO_PULL_UP) port->scr = s->gpio_pins & 0xFFFFu;
        else if (s->gpio_pull == GPIO_PULL_DOWN) port->clr = s->gpio_pins & 0xFFFFu;
        break;
    }
    uint32_t low = port->cfglr, high = port->cfghr;
    for (uint32_t pin = 0; pin < 16u; pin++) {
        if (!(s->gpio_pins & (1u << pin))) continue;
        uint32_t shift = (pin & 7u) * 4u;
        if (pin < 8u) low = (low & ~(0xFu << shift)) | nibble << shift;
        else high = (high & ~(0xFu << shift)) | nibble << shift;
    }
    port->cfglr = low;
    port->cfghr = high;
}

void exint_default_para_init(exint_init_type *s)
{
    s->line_mode = EXINT_LINE_INTERRUPT;
    s->line_select = 0;
    s->line_polarity = EXINT_TRIGGER_FALLING_EDGE;
    s->line_enable = FALSE;
}

void exint_init(const exint_init_type *s)
{
    uint32_t line = s->line_select;
    EXINT->inten &= ~line;
    EXINT->evten &= ~line;
    if (!s->line_enable) return;
    EXINT->polcfg1 = s->line_polarity == EXINT_TRIGGER_FALLING_EDGE ? EXINT->polcfg1 & ~line : EXINT->polcfg1 | line;
    EXINT->polcfg2 = s->line_polarity == EXINT_TRIGGER_RISING_EDGE ? EXINT->polcfg2 & ~line : EXINT->polcfg2 | line;
    if (s->line_mode == EXINT_LINE_INTERRUPT) EXINT->inten |= line;
    else EXINT->evten |= line;
}

void adc_base_default_para_init(adc_base_config_type *s)
{
    s->sequence_mode = FALSE;
    s->repeat_mode = FALSE;
    s->data_align = ADC_RIGHT_ALIGNMENT;
    s->ordinary_channel_length = 1;
}

void adc_base_config(adc_type *adc, const adc_base_config_type *s)
{
    adc->ctrl1 = (adc->ctrl1 & ~(1u << 8)) | (s->sequence_mode ? 1u << 8 : 0u);
    adc->ctrl2 = (adc->ctrl2 & ~((1u << 1) | (1u << 11))) | (s->repeat_mode ? 1u << 1 : 0u) | s->data_align << 11;
    adc->osq1 = (adc->osq1 & ~(0xFu << 20)) | (uint32_t)(s->ordinary_channel_length - 1u) << 20;
}

/* `sequence` is 1 for the first conversion. */
void adc_ordinary_channel_set(adc_type *adc, uint32_t channel, uint8_t sequence, uint32_t sample_time)
{
    __IO uint32_t *spt = channel < 10u ? &adc->spt2 : &adc->spt1;
    uint32_t at = (channel % 10u) * 3u;
    *spt = (*spt & ~(7u << at)) | sample_time << at;
    uint32_t slot = sequence - 1u;
    __IO uint32_t *osq = slot < 6u ? &adc->osq3 : slot < 12u ? &adc->osq2 : &adc->osq1;
    uint32_t shift = (slot % 6u) * 5u;
    *osq = (*osq & ~(0x1Fu << shift)) | channel << shift;
}

/* ─── Internal flash: two banks of 512 KB, sectors of 2 KB ──────── */

#define FLASH_BANK2 0x08080000u
#define STS_BUSY    (1u << 0)
#define STS_PRGMERR (1u << 2)
#define STS_EPPERR  (1u << 4)
#define STS_DONE    (1u << 5)
#define CTRL_FPRGM  (1u << 0)
#define CTRL_SECERS (1u << 1)
#define CTRL_ERSTR  (1u << 6)
#define CTRL_OPLK   (1u << 7)
#define FLASH_SPIN  0x01000000u

void flash_unlock(void)
{
    if (FLASH->ctrl & CTRL_OPLK) { FLASH->unlock = 0x45670123u; FLASH->unlock = 0xCDEF89ABu; }
    if (FLASH->ctrl2 & CTRL_OPLK) { FLASH->unlock2 = 0x45670123u; FLASH->unlock2 = 0xCDEF89ABu; }
}

void flash_lock(void)
{
    FLASH->ctrl |= CTRL_OPLK;
    FLASH->ctrl2 |= CTRL_OPLK;
}

static flash_status_type flash_wait(__IO uint32_t *sts)
{
    for (uint32_t spin = 0; spin < FLASH_SPIN; spin++) {
        uint32_t s = *sts;
        if (s & STS_BUSY) continue;
        *sts = STS_PRGMERR | STS_EPPERR | STS_DONE;     /* write one to clear */
        if (s & STS_PRGMERR) return FLASH_PROGRAM_ERROR;
        if (s & STS_EPPERR) return FLASH_EPP_ERROR;
        return FLASH_OPERATE_DONE;
    }
    return FLASH_OPERATE_TIMEOUT;
}

flash_status_type flash_sector_erase(uint32_t sector_address)
{
    int second = sector_address >= FLASH_BANK2;
    __IO uint32_t *sts = second ? &FLASH->sts2 : &FLASH->sts, *ctrl = second ? &FLASH->ctrl2 : &FLASH->ctrl;
    flash_status_type status = flash_wait(sts);
    if (status != FLASH_OPERATE_DONE) return status;
    *ctrl |= CTRL_SECERS;
    *(second ? &FLASH->addr2 : &FLASH->addr) = sector_address;
    *ctrl |= CTRL_ERSTR;
    status = flash_wait(sts);
    *ctrl &= ~CTRL_SECERS;
    return status;
}

flash_status_type flash_word_program(uint32_t address, uint32_t data)
{
    int second = address >= FLASH_BANK2;
    __IO uint32_t *sts = second ? &FLASH->sts2 : &FLASH->sts, *ctrl = second ? &FLASH->ctrl2 : &FLASH->ctrl;
    flash_status_type status = flash_wait(sts);
    if (status != FLASH_OPERATE_DONE) return status;
    *ctrl |= CTRL_FPRGM;
    *(__IO uint32_t *)address = data;
    status = flash_wait(sts);
    *ctrl &= ~CTRL_FPRGM;
    return status;
}
