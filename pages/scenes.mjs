// "Try this now" on the front page, one entry a button.
//   instrument   the name of an instrument ( instruments.mjs ): its screen is loaded
//   signal       the id of a demo scene of the viewer ( viewer/core/demo-signals.ts ), the address &signal=<id>
//   title, text  what the button says
// build.mjs checks the ids against the viewer; thumbs.mjs takes the picture of each button: thumbs/try-<signal>.png.

export const scenes = [
    { instrument: "STM32G431", signal: "i2c", title: "Read an I²C exchange",
        text: "A temperature sensor is asked over two wires. The page has found which is the clock: read the address and the answer under the trace." },
    { instrument: "STM32F103 Blue Pill", signal: "uart", title: "Ask what the signal is",
        text: "A line with no label talks. The page names it, UART at 9600 baud, 8N1, and writes the text under the trace." },
    { instrument: "STM32G431", signal: "glitch", title: "Find the glitch",
        text: "The clock looks clean, but now and then a spike goes over the supply. Open Tools, Voltage watchdog, type 3.8 above and press Watch: each one is logged." },
    { instrument: "STM32G474", signal: "harmonics", title: "Look at the spectrum",
        text: "A sine that is not clean. The spectrum under it shows the harmonics over the noise." },
    { instrument: "FNIRSI DSO-510", signal: "rail", title: "Catch a supply that sags",
        text: "A motor starts and the 3.3 V rail dips. Open Tools, Analysis, Supply rail: each dip with its depth, width and moment." },
    { instrument: "STM32G431", signal: "filter", title: "Draw a frequency response",
        text: "The generator drives a low-pass filter. Open Tools, Frequency response, press Measure: the plot shows where it starts to cut, near 800 Hz." },
];
