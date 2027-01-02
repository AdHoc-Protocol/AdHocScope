# The STM32G431CBT6 and the board, for an oscilloscope

Figures of the datasheet ( DS12589 ) and the reference manual ( RM0440 ) are marked "doc", figures of
`firmware/bench` on one board ( revision X, VDDA 3.33 V, nothing wired, 2026-12-27 ) "measured".

## In short

| | |
|---|---|
| core | Cortex-M4F, 170 MHz, FPU, CORDIC, FMAC |
| memory | 128 KB flash ( 2 KB pages ), SRAM1 16 KB, SRAM2 6 KB, core-coupled 10 KB |
| converters | ADC1 and ADC2, 12 bits; DAC1 ( 2 to pins, 1 Msps ), DAC3 ( 2 inside, 15 Msps ) |
| analog | 3 operational amplifiers ( gain 2 .. 64, GBW 13 MHz ), 4 comparators, a reference 2.048 / 2.5 / 2.9 V |
| timers | TIM1, TIM8 advanced, TIM2 32 bits, TIM3, TIM4, TIM6, TIM7, TIM15 .. 17; no TIM5 |
| DMA | DMA1 and DMA2, 6 channels each |
| USB | full speed device, without a crystal |

## The converters

A conversion takes the sampling time and resolution + 0.5 ADC clocks: 15 clocks at 12 bits and 2.5 cycles of sampling,
13 at 10 bits, 11 at 8, 9 at 6. The datasheet allows an ADC clock of 60 MHz with one converter and 52 MHz with both
( doc ). From the core clock the choice is 170 / 4 = 42.5 MHz; the output P of the PLL gives 340 / 7 = 48.57 MHz, and
340 / 6 = 56.67 MHz for one converter.

One converter, one input, results to the memory by DMA ( measured; mean and noise of a steady voltage in steps ):

| ADC clock | 12 bits | 10 bits | 8 bits | 6 bits | noise at 12 bits, two signals |
|---|---|---|---|---|---|
| 42.50 MHz | 2.833 Msps | 3.268 | 3.863 | 4.721 | 0.9 and 1.8 RMS |
| 48.57 MHz | 3.237 Msps | 3.735 | 4.414 | 5.395 | 0.6 and 0.5 RMS |
| 56.67 MHz | 3.777 Msps | 4.358 | 5.150 | 6.295 | 0.9 and 0.9 RMS |
| 85.00 MHz, **overclock** | 5.665 Msps | 6.537 | 7.725 | 9.442 | 1.8 and 3.0 RMS |

The two signals: DAC1 on PA4 read by ADC2, and DAC3 behind the amplifier 1 read by ADC1. The levels of the converters
themselves differ between the clocks by some tens of steps with DAC1 as the source; see below why.

Both converters on **PA1** ( the input 2 of both ), each started by its own compare channel of TIM1, half a period apart
( measured, no result lost in 8192 samples ):

| | together |
|---|---|
| 42.5 MHz, a period of 16 ADC clocks: evenly spaced | **5.31 Msps**, inside the datasheet |
| 42.5 MHz, both free running ( 15 clocks each ): not evenly spaced | 5.66 Msps |
| 85 MHz, a period of 16 ADC clocks | 10.6 Msps, overclock |

The dual "interleaved" mode of the pair does not do this with a timer: its next start comes while the second converter
still works, and every other one is lost.

**The source must be fast.** DAC1 ( buffered ) at the middle of the scale, read by ADC2 at 42.5 MHz ( measured ):

| cycles of sampling | 2.5 | 6.5 | 12.5 | 24.5 and more |
|---|---|---|---|---|
| the mean read, the code set is 2048 | 2001 | 2033 | 2044 | 2047 |

The datasheet allows 100 Ω of source at 2.5 cycles and 60 MHz ( doc ). A front end needs a driver that recovers within
the sampling time, or longer sampling and a lower rate. The amplifier inside did well at 2.5 cycles: 2048.7 for 2048.

## The pins read by DMA ( a logic analyzer )

GPIOB, 16 bits a sample, a request from TIM8 at each period ( measured ):

* without loss up to **21.25 Msps** ( a sample every 8 core clocks ); asked for more, it gives about 21 Msps, silently;
* DMA alone, with no timer, reads 24.3 Msps: the bus is the limit, not the timer.

## A trap: the channels of DMA2

RM0440 says that on this category of the G4 the channels 6 .. 11 of the request multiplexer belong to DMA2. On the board
DMA2 channel 1 takes its request from the multiplexer channel **8**, as on the larger parts; through the channel 6
nothing comes ( measured; `chip.h` has `DMAMUX_OF_DMA2` accordingly ). The other channels of DMA2 were not tried.

## USB

0.87 MB/s from the board to the computer ( measured, bulk, one transfer after another ). A stream without gaps is
therefore up to about 850 ksps of one 8-bit channel, or 570 ksps of 12 bits packed two in three bytes.

## Memory

The layout of `firmware/g431.ld`:

| | | |
|---|---|---|
| SRAM1, the first 14 KB | 14 KB | the capture buffer: 7168 values in halfwords |
| the end of SRAM1, SRAM2, core-coupled | 16 KB | variables, stack, heap |
| core-coupled, the end | 2 KB | code that must keep up with the converters ( `RAMFUNC` ) |

Of the 16 KB: 7.5 KB of heap for the connection, its queue and what is received ( a custom waveform of 2048 points is
4 KB of it while it comes ), 2 KB of stack, and the firmware's own variables. The firmware takes 68 KB of the 122 KB of
flash it has; the last 2 KB page holds settings and calibration.

## The inputs

The inputs with the faster channels ( IN1 .. IN5 ) are the ones for 2.5 cycles. On the headers of the board:

| pin | ADC | note |
|---|---|---|
| PA0 | 1 and 2, IN1, fast | the button K1: held at a restart it keeps the board in the loader |
| PA1 | 1 and 2, IN2, fast | both converters: the interleaved input; amplifiers 1 and 3, comparator 1 |
| PA2 | 1, IN3, fast | the output of amplifier 1; comparator 2 ( the inverting side ) |
| PA3 | 1, IN4, fast | comparator 2 |
| PA6 | 2, IN3, fast | the output of amplifier 2 |
| PA7 | 2, IN4, fast | amplifiers 1 and 2, comparator 2 |
| PB14 | 1, IN5, fast | amplifier 2 |
| PB11 | 1 and 2, IN14, slow | both converters, with longer sampling |
| PA4, PA5 | 2, IN17 and IN13, slow | or the outputs of DAC1, the generator |
| PB0, PB1, PB2, PB12, PB15 | slow | comparator inputs: PB0 ( 4 ), PB1 ( 1 ) |

Comparator inputs, non-inverting: 1 - PA1, PB1; 2 - PA7, PA3; 3 - PA0; 4 - PB0.

## The board

| | |
|---|---|
| D2 | PC13 |
| K1 | PA0, to the ground, no resistor |
| crystals | 8 MHz on PF0 / PF1, 32.768 kHz on PC14 / PC15 ( both run, measured ) |
| USB-C | PA11, PA12 |
| SWD | PA13, PA14 |
| BOOT0 | PB8, no button |
| display header | the factory firmware drove it from PB13 .. PB15; not used here |
| 24C04 | an EEPROM on the board; its pins were not found out |

PB4 and PB6 have the pull-downs of the USB Power Delivery "dead battery" after a reset: `clock_init` turns them off
( `PWR_CR3` ).

## How the firmware uses the chip

The firmware is the one of the STM32G474 on two converters instead of five ( `acq.c` the timers, `acq_core.c` the
buffers and the trigger, `inputs.c` the table of pins, `gen.c`, `logic_enc.c`, `scope.c` the packs ).

| resource | task |
|---|---|
| TIM1 CC1, CC2 | the starts of ADC1 and ADC2 at the top rates, a part of a period apart |
| TIM6 | the start of one instant at low rates |
| TIM8 | the logic lines: a DMA request each period |
| TIM2 | the time of the trigger: a capture from a comparator, and the stop |
| TIM4 channel 4 | the square wave on PB9 |
| TIM7 and DMA1 channel 6 | the steps of the arbitrary wave |
| DMA1 channels 1, 2 | ADC1, ADC2 |
| DMA2 channel 1 | the logic lines |
| DAC3 channel 1, DAC1 | the levels of the comparators, inside the chip |
| DAC3 channel 2 and OPAMP3 | the arbitrary wave, to PB1 |
| the other amplifiers | the gain of the analog inputs, their outputs inside the chip |
