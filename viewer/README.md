# The viewer of AdHocScope

[AdHocScope](../README.md) · one web page for all instruments

The page is one file. It shows the screen that fits the instrument that answers: its inputs, lines, ranges, time bases
and generators come from the constants of [AdHocScope.cs](../common/protocol/AdHocScope.cs).

## Build

Node.js 23 or newer, and the generated TypeScript of the protocol in `../common/typescript`.

```bash
npm install esbuild
node build.mjs
```

The page is `dist/web/index.html`, and the same file as `dist/AdHocScope.html`.

## Open an instrument

- **Through the gateway.** `adhocscope gw device=<g431, g474, f103, vds3102, a serial port or host:port> page=<dist/web/index.html>`
  serves the page at `http://localhost:8510/` and shares the instrument among several pages. Other computers of your
  network get the page too ([GATEWAY.md](../common/csharp/GATEWAY.md#in-the-local-network); `lan=off` stops that).
- **Over the USB cable,** in Chrome or Edge: the **USB** button of the page. The STM32 boards and the VDS3102 use
  WebUSB, the other instruments a serial port.
- **From the instrument itself:** the [VDS3102](../VDS3102/#connect) serves this page in your network, once its web
  server is switched on.
- **Without an instrument:** the **Demo** button.

A `.adh` file of any instrument opens on the screen of that instrument.

## Math trace and XY view

- **Math** (in **Vertical**, under the inputs): an expression over the inputs, the same the program takes
  (`core/analysis/source.ts`), for example `ch1-ch2` or `ch1*ch2/lp:10k`. It has its own units a division (found by
  itself, or set with the knobs; drag the **M** mark, a double tap on it gives it back), its measurements and, when asked,
  the spectrum (0 dB is 1 V, or one division of a trace that is not in volts).
- **XY** (in **Horizontal**, beside Y-T and ROLL): one input, the math trace or an expression against another, on equal
  divisions, with persistence. An input keeps its volts per division and position, which the knobs turn. With one analog
  input it offers the signal against itself a quarter period later. The **Y-T** key or Esc returns to the time view.

## What the page counts, and what the program

The page draws and is touched. What can be counted by the program behind the gateway is counted there: the analyses, the
decoders over a capture or a recording, math over files, the reading of long files (`page/program.ts`,
`core/compute.ts`; the gateway's paths `/d` and `/b`, [GATEWAY.md](../common/csharp/GATEWAY.md)). In the page stays what
works on each frame of a live picture and over a USB cable with no program: volts of the codes, smoothing, the readings
under the screen, the spectrum view, the math trace and XY, probe mode and the live decoder. Without a gateway the
**Analysis** tool is not there, and a long file is put on the screen whole instead of being looked through in time.

## Parts

| Folder | What is there |
|---|---|
| `core/` | what the screen needs of an instrument (`device.ts`), the panel, the measurements, the math expressions, the data files |
| `core/drivers/` | one driver for each instrument or family |
| `page/` | the screen and its tools |
| `lang/` | the words of the page in 13 languages |
| `test/` | `node test/<name>.test.mjs` |
