//! What happens before `main`: the vector table, the reset handler, the clocks. `link.x` puts the
//! table at the start of the image and its first word, the stack pointer, before it.

use core::arch::global_asm;

use crate::hw::pac;

global_asm!(
    ".section .text.Reset, \"ax\"",
    ".global Reset",
    ".type Reset, %function",
    ".thumb_func",
    "Reset:",
    // The bootloader leaves VTOR at 0x08000000: see docs/bootloader.md.
    "ldr r0, =__vectors",
    "ldr r1, =0xE000ED08",
    "str r0, [r1]",
    "ldr r0, =__sbss",
    "ldr r1, =__ebss",
    "movs r2, #0",
    "1: cmp r0, r1",
    "bhs 2f",
    "str r2, [r0], #4",
    "b 1b",
    "2: ldr r0, =__sdata",
    "ldr r1, =__edata",
    "ldr r2, =__sidata",
    "3: cmp r0, r1",
    "bhs 4f",
    "ldr r3, [r2], #4",
    "str r3, [r0], #4",
    "b 3b",
    "4: bl main",
    "udf #0",
    ".pool",
);

unsafe extern "C" {
    fn Reset();
    fn HARD_FAULT();
    fn DMA1_CHANNEL2_IRQ();
    fn TIM2_IRQ();
    fn USB_LP_IRQ();
    fn USART2_IRQ();
    fn USART3_IRQ();
    fn UART4_IRQ();
}

/// An interrupt that nothing turned on: the device turns off rather than hang with the supply on.
extern "C" fn unexpected() {
    crate::power::off();
}

#[derive(Clone, Copy)]
#[repr(C)]
union Vector {
    handler: unsafe extern "C" fn(),
    reserved: u32,
}

const EXCEPTIONS: usize = 15;
const INTERRUPTS: usize = 60;

const fn vectors() -> [Vector; EXCEPTIONS + INTERRUPTS] {
    let mut table = [Vector {
        handler: unexpected,
    }; EXCEPTIONS + INTERRUPTS];
    table[0] = Vector { handler: Reset };
    // NMI, HardFault, MemManage, BusFault, UsageFault.
    table[2] = Vector {
        handler: HARD_FAULT,
    };
    table[3] = Vector {
        handler: HARD_FAULT,
    };
    table[4] = Vector {
        handler: HARD_FAULT,
    };
    table[5] = Vector {
        handler: HARD_FAULT,
    };
    let mut n = 6;
    while n < 10 {
        table[n] = Vector { reserved: 0 };
        n += 1;
    }
    table[12] = Vector { reserved: 0 };
    table[EXCEPTIONS + 12] = Vector {
        handler: DMA1_CHANNEL2_IRQ,
    };
    table[EXCEPTIONS + 20] = Vector {
        handler: USB_LP_IRQ,
    };
    table[EXCEPTIONS + 28] = Vector { handler: TIM2_IRQ };
    table[EXCEPTIONS + 38] = Vector {
        handler: USART2_IRQ,
    };
    table[EXCEPTIONS + 39] = Vector {
        handler: USART3_IRQ,
    };
    table[EXCEPTIONS + 52] = Vector { handler: UART4_IRQ };
    table
}

#[unsafe(link_section = ".vectors")]
#[used]
static VECTORS: [Vector; EXCEPTIONS + INTERRUPTS] = vectors();

/// Turns of a wait for a clock before it is given up.
const PATIENCE: u32 = 1_000_000;

fn wait(mut ready: impl FnMut() -> bool) {
    let mut left = PATIENCE;
    while !ready() {
        left -= 1;
        assert!(left != 0, "a clock does not start");
    }
}

/// The clocks of the stock firmware, see "The clock" in `docs/README.md`: an 8 MHz crystal, PLL
/// times 9, SYSCLK, HCLK and PCLK2 72 MHz, PCLK1 36 MHz, the ADC 9 MHz, USB 48 MHz. Then the
/// ports and the debug pins.
pub fn clocks() {
    let rcc = pac::RCC;
    // Whatever the bootloader left: from the internal oscillator, with the PLL off.
    rcc.cr().modify(|w| w.set_hsion(true));
    wait(|| rcc.cr().read().hsirdy());
    rcc.cfgr().modify(|w| w.set_sw(0));
    wait(|| rcc.cfgr().read().sws() == 0);
    rcc.cr().modify(|w| w.set_pllon(false));
    wait(|| !rcc.cr().read().pllrdy());

    rcc.cr().modify(|w| w.set_hseon(true));
    wait(|| rcc.cr().read().hserdy());
    // Two wait states of the flash and the prefetch buffer.
    pac::FLASH.acr().write_value(1 << 4 | 2);
    // PLL from the crystal times 9; APB1 half; ADC an eighth; USB the PLL by 1.5.
    rcc.cfgr()
        .write_value((0b100 << 8 | 0b11 << 14 | 1 << 16 | 0b0111 << 18).into());
    rcc.cr().modify(|w| w.set_pllon(true));
    wait(|| rcc.cr().read().pllrdy());
    rcc.cfgr().modify(|w| w.set_sw(0b10));
    wait(|| rcc.cfgr().read().sws() == 0b10);
    // Neither the RTC nor the watchdog is used.
    rcc.csr().modify(|w| w.set_lsion(false));

    rcc.apb2enr().modify(|w| {
        w.set_afio(true);
        w.set_ports(0b11111);
    });
    // JTAG off, SWD kept: frees PB4 for the FPGA. No pin is remapped. The debug bits cannot be
    // read, so the whole register is written.
    pac::AFIO.mapr().write_value(0b010 << 24);
    // Leaves DBG_STANDBY clear, as the stock firmware does. With it set standby is not the real
    // thing: the core keeps its supply, and the device restarted where it should have turned off.
    pac::DBGMCU.cr().modify(|w| w.set_low_power(0));
}
