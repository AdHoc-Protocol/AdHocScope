# F2C23T Custom Firmware

Custom firmware for the F2C23T handheld multimeter, oscilloscope, and signal generator.

The goal of this repository is to provide an open, improved firmware base for the device with a cleaner UI, better controls, USB storage support, screenshots, in-app firmware updates, and separate builds for the known hardware revisions.

## Screenshots

| | | |
|---|---|---|
| <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/menu-1.png" width="320" alt="Main menu"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/dmm-02-dc-voltage.png" width="320" alt="Multimeter: DC voltage"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/dmm-20-capacitance.png" width="320" alt="Multimeter: capacitance"/> |
| <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/dmm-07-ac-high-voltage.png" width="320" alt="Multimeter: high voltage"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/dmm-17-continuity-closed.png" width="320" alt="Multimeter: continuity closed"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/dmm-14-rel-positive.png" width="320" alt="Multimeter: relative mode"/> |
| <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/scope-1.png" width="320" alt="Oscilloscope"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/scope-row-trigger.png" width="320" alt="Oscilloscope: trigger settings"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/scope-math-menu.png" width="320" alt="Oscilloscope: Analytical / Math menu"/> |
| <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/scope-bode.png" width="320" alt="Oscilloscope: Bode plot"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/gen-1.png" width="320" alt="Signal generator"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/gen-sweep-menu.png" width="320" alt="Signal generator: sweep and modulation"/> |
| <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/settings-1.png" width="320" alt="Settings"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/settings-reset-confirm.png" width="320" alt="Settings: factory reset dialog"/> | <img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/dmm-22-temperature-f.png" width="320" alt="Multimeter: temperature in Fahrenheit"/> |

These images come from the firmware's own 320×240 renderer (`make screenshots`), using synthetic readings and signals. More views and measurement states are available in the [full screenshot gallery](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/README.md).

## What This Adds

These features extend the stock multimeter, oscilloscope, and signal generator.

**★ Only available on `<HW4`. Not yet on HW4, testers needed.**

- **Extended signal-generator waveforms:** sine, square, triangle, sawtooth, half wave, full wave, noise, DC, positive/reverse step, exponential rise/fall, multi-audio, sinker pulse, Lorentz, and arbitrary CSV waveforms.
- **Oscilloscope measurements:** choose up to eight readings per channel, including true RMS, AC RMS, period, duty cycle, pulse widths and rise/fall times.
- **Measurement windows:** measure the full recording, the visible screen or the interval between the two time cursors, even during HOLD.
- **Sub-sample trigger alignment:** steadier edges at fast timebases without changing the recorded samples.
- **ROLL history:** changing V/div keeps earlier samples at their original voltage. Missed samples and settling gaps are left blank instead of joining unrelated points.
- **FPGA hardware trigger ★:** AUTO, NORM and SINGLE use the hardware trigger at up to 50 MS/s. HW4 uses software triggering.
- **Adaptive sampling ★:** the scope adjusts the sample rate to fit the timebase and trigger position.
- **Single-channel capture ★:** turn one channel off to record 4,096 samples on the other instead of 2,048 per channel.
- **FPGA Peak Detect ★:** spot short pulses that would otherwise fall between stored samples at 50 µs/div through 20 ms/div. See [Oscilloscope Capture](#oscilloscope-capture).
- **Oscilloscope Analytical / Math menu** opened by long-pressing `CH1`, with channel math, XY mode, trace hiding, FFT, and Bode plot tools.
- **Adaptive FFT spectrum:** selectable windows, averaging and max hold. Both hardware versions support up to 2,048 FFT points. Single-channel capture raises the limit to **4,096 points ★**.
- **Signal-generator sweep and FM menu** opened by long-pressing `CH1`, with linear/logarithmic sweeps and sine, triangle, or square frequency modulation.
- **Arbitrary waveform playback from CSV files** stored on the device's USB drive. See the ready-to-use [sine](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/examples/sine.csv) and [action-potential](https://github.com/user-attachments/files/29925821/HH.csv) examples.
- **Modern interface** for every screen: a flat dark theme with rounded cards, anti-aliased Inter type, Lucide-style icons, proper unit symbols (Ω, µ, °C) and one colour per tool. See [Interface](#interface).
- **Multimeter screen** with a large reading, a bar graph against the meter's current range (centred on zero in REL mode), a MIN / AVG / MAX row, and a dedicated live-wire card.
- **Improved oscilloscope controls** with channel menus, trigger setup, move/cursor/measurement menus, rolling display, and clearer scale/readout handling.
- **Oscilloscope quick controls:** While running in the main scope view, Left/Right adjusts time/div and Up/Down adjusts V/div for the highlighted channel. A short press of `AUTO` centers the 0 V marker when only one channel is enabled. Both channel traces use a one-pixel stroke in Y-T and Roll.
- **Capture zoom:** In Y-T mode, use Left/Right during HOLD or after a SINGLE capture to inspect the stored samples. Zoom is limited to the recorded buffer. Press Play to resume at the original timebase. Rolling captures stay frozen at their original scale.
- **Free-running acquisition:** press **TRIGGER**, then use **Up/Down** on **Mode** to select **FREE**. Unlike AUTO, FREE shows each finished acquisition without waiting for an edge. Switching back restores the previous source, edge and level. **Play** starts or holds acquisition without changing the selected trigger or cursor setting.
- **Oscilloscope baseline calibration:** disconnect the signal and short each selected probe tip to its own ground. Hold `AUTO` in the scope to calibrate all nine voltage ranges on both channels, or open a channel menu first to calibrate only that channel. `MENU` cancels without replacing the previous calibration. This sets zero, not gain.
- **Runtime USB mass storage** while the device is running, on demand: the computer sees the drive only after it is turned on (`Settings`, the card at the bottom, `PLAY/OK`), and it is off again after every switch-on. Until then it is a removable drive with no medium in it.
- **USB serial (CDC) port speaking the binary [AdHoc](https://github.com/AdHoc-Protocol/AdHoc-protocol) protocol**: raw captures of both channels, slow-roll points, meter readings, every setting, the panel keys and screenshots, by subscription; on command also the buzzer, power off, saving the settings, the auto zero and a drawn generator waveform. The protocol is the common one of all AdHocScope instruments ( `../../common/protocol/AdHocScope.cs`, link `FNIRSI2C23TLink` ); the viewer ( `../../viewer` ) and the tool `adhocscope` ( `../../common/tool` ) speak it.
  It replaces the former ASCII commands and `$SCOPE`/`$DMM` telemetry, so programs written for them, such as FNIRSI 2C23T Studio, do not work with this firmware.
- **In-app firmware update** by copying a matching `F2C23T*.bin` file to the exposed USB storage.
- **Screenshot capture** to the device storage by long-pressing `SAVE` (saved as `IMG_NN.BMP`), also on command of a USB client.
- **Read-only bootloader export** from Settings, with hardware-specific backups and CRC32 metadata.
- **Configurable settings** for brightness, beep volume, sleep behavior, and startup screen, plus hardware target, free storage, and a confirmed factory reset.
- **Separate images** for old and newer hardware revisions.

## Interface

Every tool uses one visual language: a status bar (tool name, USB, charging and battery), rounded cards, and rows of rounded chips for the settings you change with the arrow keys. The selected chip or row is outlined in the tool's colour: blue for the multimeter, green for the oscilloscope, violet for the signal generator, and amber for settings.

- **Main menu (`MENU`):** a 2×2 grid. Use the arrow keys (left/right and up/down) to choose and `‖▶` to open.
- **Multimeter:** the four softkeys show the last selected measurement in each group, with the active group highlighted. Press its key again to cycle within the group. The temperature/live-wire key cycles through °C, °F and LIVE. HOLD and REL appear as tags on the reading card. Readings above 30 V AC or 60 V DC turn red and get a solid HIGH VOLTAGE tag (30–60 V DC: amber CAUTION). An open circuit or overload reads OL.
- **Multimeter statistics:** press `CH1` to reset MIN / AVG / MAX.
- **Bar graph:** the meter shows four digits, so its decimal point marks its current range ("12.35" V is on the 0–100 V range). The bar shows the reading against that range and only rescales when the meter changes range. Negative readings fill from the right on a −range…0 axis. In REL the bar is centred on zero and spans ±range. Temperature has no bar.
- **Continuity:** in the Diode / Continuity mode the resistance stays the big number; below 50 Ω it turns green and a small CLOSED tag appears.
- **Live wire:** put the red lead in the V jack and touch the probe tip to the wire. It is a single-probe phase check, so confirm with a voltage measurement.
- **Oscilloscope:** a dotted graticule, numbered channel tags, a trigger-level tag with an edge icon, measurement pills, and a bottom bar with CH1/CH2 V/div, the timebase and RUN/HOLD/ROLL. The Analytical / Math, FFT and Bode views use the same style.
- **Signal generator:** a waveform card with a live preview, an Output card (green when on), and digit-by-digit editors for frequency, duty cycle and amplitude. The frequency editor uses seven digits in Hz, from `0,000,001` to `2,000,000`. Select a digit with left/right and adjust it with up/down. The separator commas are not editable.
- **Settings:** tiles with icons and level meters, an info card (firmware version, hardware revision, free USB space; `PLAY/OK` on it shows or hides the USB drive), and rounded confirmation dialogs.

### Fonts, icons and screenshots

- **Type:** Inter (SIL Open Font License 1.1, [`tools/fonts/Inter-LICENSE.txt`](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/tools/fonts/Inter-LICENSE.txt)), pre-rendered as 4-bit anti-aliased glyphs in `src/ui_fonts.c` (about 24 KB of flash).
- **Icons:** Lucide (ISC licence, [`tools/icons/LUCIDE-LICENSE.txt`](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/tools/icons/LUCIDE-LICENSE.txt)), plus a few icons drawn in the same style (multimeter, oscilloscope, generator, the `‖▶` key and the trigger edges). They are stored as one more font, so the text renderer draws them.
- **Regenerating the fonts and icons:**

  ```sh
  node tools/render_icons.js /path/to/lucide-static/icons tools/icons
  python3 tools/gen_fonts.py /path/to/Inter/extras/ttf tools/icons src/ui_icons.h > src/ui_fonts.c
  ```

- **Rendering every screen on a PC:** `make preview` writes the exact framebuffers to `build/preview/`, and `make screenshots` refreshes `docs/screenshots/` (needs Python with Pillow).

## Oscilloscope Capture

**Measurement windows:** Press `MEAS` and use Up/Down on the rightmost field to select `Record`, `Screen`, `T1-T2` or `OFF`. In `T1-T2`, use `CURSOR` to move the time cursors. A dash means there is not enough data for that reading. Live readings refresh up to four times per second independently of the traces. HOLD and SINGLE show the stopped record immediately.

**Single-channel capture ★:** In Y-T Sample mode, turn one channel OFF in its channel menu. Hiding a trace does not turn off its channel. The extra memory doubles the record length, not the 50 MS/s maximum sample rate.

**Peak Detect ★:** Long-press `CH1`, select **Acquisition** and use Left/Right to switch from **Sample** to **Peak Detect**. The FPGA saves the minimum and maximum of each interval. Only Vmin, Vmax and Vpp are available from this envelope. Trigger mode is independent. **Peak (idle)** means the scope is using ordinary samples outside the supported timebases or for analysis. Power-up defaults to Sample.

## FFT Spectrum

The oscilloscope includes an FFT spectrum view for inspecting the dominant frequency and harmonic content of the captured signal.

To open it:

1. Open `Oscilloscope` from the main menu.
2. Long-press `CH1` to open the `Analytical / Math` menu.
3. Use the up/down arrow keys to move through the menu items.
4. Use the left/right arrow keys to change the selected item.
5. Set `Plot` to `FFT CH1` or `FFT CH2` for an enabled input.
6. Press the center `OK/HOLD` button or `MENU` to close the menu.

The FFT uses the consecutive raw samples in the visible time window, not a resampled display trace. It rounds the transform length up to a power of two (minimum 256), filling the rest with zeros. Padding does not add measured data. For example, at 10 µs/div with a centered trigger on `<HW4`, a single channel provides 3,600 visible samples for a 4,096-point FFT ★.

Use a longer time window to distinguish closely spaced frequencies, or a shorter one to see higher frequencies. The scale and cursors follow the actual sample rate. Each column shows its strongest bin; the peak readout uses the bin frequency, not the pixel position. The Bode sweep uses a separate 256-point phase measurement.

Screenshots of the FFT view can be added here.

## Signal Generator Sweep and FM

Long-press `CH1` while the signal generator is open to access the `Sweep and Modulation` menu. It provides linear and logarithmic frequency sweeps as well as sine, triangle, and square frequency modulation.

Use the up/down arrow keys to select a setting and the left/right arrow keys to change it. Press the center `OK/HOLD` button or `MENU` to close the menu.

## Arbitrary CSV Waveforms

The signal generator can load custom single-period waveforms from CSV files stored in the root directory of the device's USB drive. Directly usable examples are available for a [sine wave](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/examples/sine.csv) and a 1,024-point [action potential](https://github.com/user-attachments/files/29925821/HH.csv).

To copy a file to the instrument, turn its drive on first.

CSV requirements:

- One to 2,048 integer samples representing one complete waveform period.
- Sample values from `0` (minimum output) to `255` (maximum output).
- One value per line is recommended; commas and other non-numeric separators are also accepted.
- Use a short filename with no more than eight characters before `.csv`, for example `sine.csv`.
- Store no more than eight waveform CSV files in the root directory.

After copying the file, select `ARBITRARY` as the generator waveform. The frequency field becomes the CSV file selector; use the up/down arrow keys to choose a file. The firmware interpolates the supplied samples across the FPGA's 2,048-sample waveform buffer.

## Build

Before the first build, generate the protocol code (run `AdHocAgent AdHocScope.cs` in `../../common/protocol`; the
build takes it from `GEN_DIR`, by default `../../common/protocol/AdHocScope/InC/FNIRSI2C23T`) and get the FPGA images
(run `get-fpga.sh` / `get-fpga.cmd` in the folder above). The headers in `src/alloc/` take the place of the generated
ones of the same name: they give the generated code the bytes of a capture file and the place of a new firmware.

The firmware needs ARM GCC (`arm-none-eabi-gcc`, tried with 15.2.1) and `make` with a POSIX shell (Git Bash on Windows). No Python, no Rust, no HAL, no RTOS, no C library.

```sh
make ARM_GCC_DIR=/path/to/arm-gcc/bin/          # devices older than HW4.0
make release ARM_GCC_DIR=/path/to/arm-gcc/bin/  # both hardware targets
```

Leave `ARM_GCC_DIR` out when the toolchain is on `PATH`. Release output (`make release` empties `dist/` first):

- `dist/F2C23T-v2026.12.10-08008000.bin`
- `dist/F2C23T-v2026.12.10-HW4.0-08007000.bin`

`linker.ld` checks each image against the flash layout it is linked for: it
fails if the image does not fit its slot, if the slot would overlap the update staging area
or the settings pages, or if the staging area would cross a flash bank boundary.
`docs/memory-map.md` describes the layout and why the bank boundary matters.

Host programs need Clang: `make test` (regression tests, on Linux or macOS), `make test-layout`
(bad layouts must not link), `make virtual` (a virtual instrument on TCP port 5550: run
`adhocscope gw device=127.0.0.1:5550` against it), `make preview` (every screen as an image).

These tests cover DMM decoding and UART framing, scope/FFT measurements, generator state transitions, both FPGA timing transports, bootloader read protection, in-app update staging
across both flash banks, and FAT backup export with mocked hardware and address/undefined-behavior sanitizers. They do not replace testing on a device.

## Bootloader Backup

Open `Settings`, select `BOOTLOADER / EXPORT`, and press `PLAY/OK`. If USB is connected to a computer, safely eject the drive before confirming with `PLAY/OK` again; the cable can stay connected. `MENU` cancels the confirmation. The drive temporarily disconnects during export and reconnects afterwards. Ejecting avoids pending host filesystem writes; no computer or USB connection is required to create the backup.

The export creates two files in the drive's root directory:

- Older hardware: `boot_old.bin` (32 KiB) and `boot_old.txt`.
- HW4.0: `boot_hw4.bin` (28 KiB) and `boot_hw4.txt`.

The `.bin` contains the internal flash from `0x08000000` up to, but not including, the application start address. The `.txt` records the build target, firmware version, address, size, and CRC32 checksum. Data is read back and verified before the files are published. Exporting again replaces the existing `.bin` and `.txt` backups under the same filenames.

This function never erases or programs the MCU's internal flash and never changes protection settings. It refuses protected regions or invalid bootloader vectors. It exports the bootloader currently present on the device, not the immutable MCU ROM DFU loader, and does not restore or repair it. Verification checks the copy, not the correctness of the bootloader. Use a working donor with the same hardware revision for recovery; do not flash an older-hardware bootloader onto HW4.0 without checking compatibility.

## Installation

No ready images are published: build both with `make release` ( see [Build](#build) ) and take from `dist/` the one for
your device. The files attached to the releases of the base project are its own firmware, without the AdHoc protocol.

- Use `F2C23T-v2026.12.10-08008000.bin` if your device did **not** already have firmware `2.1.0` installed.
- Use `F2C23T-v2026.12.10-HW4.0-08007000.bin` if your device already came with, or was already running, firmware `2.1.0`.

When upgrading to v2026.11.4, saved settings and user calibration from older OpenScope builds are not carried over. The new settings signature prevents data from another firmware from being interpreted as OpenScope settings.

To flash the firmware with the built-in bootloader:

1. Turn the device off.
2. Hold the `MENU` button.
3. While holding `MENU`, press the power button.
4. Connect the device to your computer by USB.
5. A USB drive should appear.
6. Copy the selected `.bin` file to that drive.
7. Wait until the copy has finished and the device has flashed the firmware.
8. Restart the device.

**macOS, HW4.0 only:** If Finder leaves the bootloader at `0%`, the HW4 IAP helper writes the directory entry before the image, in the order the bootloader expects.
First run `python3 tools/iap_flash_mac.py --check-image <file>.bin`. This checks the image contents, not its name, without opening a disk.
Only if your device is **HW4.0** (stock firmware 2.1.0), enter the bootloader and run `sudo python3 -I tools/iap_flash_mac.py --hw4 <file>.bin`.
The helper requires one matching external USB disk with the stock FAT layout, the `FNIRSI IAP` label and `Ready.TXT`. These checks identify the bootloader volume, not the board revision. Wait for **Success** on the device before restarting. Do not use this helper for older hardware or for normal in-app updates.

The bootloader is not modified by this firmware. If the application firmware does not boot, you should still be able to enter bootloader mode again with `MENU` + power and flash another firmware file. In normal use this means there is no permanent brick risk from flashing the application firmware.

## In-App Firmware Update

Once this firmware is running, later updates no longer need the bootloader.
Turn the drive on (`Settings`, the card at the bottom, `PLAY/OK`), copy the
`.bin` onto the USB drive the firmware itself exposes -- the same drive
that holds the screenshots -- and wait. One second after the last successful write the
device picks the file up, stages it in internal flash, programs the
application slot, verifies it and starts the new firmware. No button press is
needed. On HW4.0 the whole sequence takes roughly half a minute.

Any name works as long as it begins with `F2C23T` and ends in `.bin`, so an
image can be copied under the name `make release` gave it. A bootloader backup
`boot_hw4.bin` or `boot_old.bin` sitting on the drive is ignored. The file has
to be at least 8 KiB and no larger than the application slot.

Nothing is written to the application slot until the entire staged image has
been verified. The installer erases the vector page first and restores the
initial stack pointer only after reading back the rest of the application.
Until that last write, the bootloader sees no valid stack pointer. If staging fails, the file is normally deleted, the running firmware is
unchanged, and the update dialog briefly shows the reason. Do not turn off the
device while it is flashing the application.

If staging or installing the image would erase the factory boot logo, the
updater first saves it as `logo2c23.bmp` in the root of the W25Q USB drive.
It follows the newly written FAT chain and compares every byte with the internal
logo before publishing the backup and erasing any internal flash. An existing
`logo2c23.bmp` is trusted without reading or overwriting it. On HW4.0 this
applies to images **larger than 256 KiB**.
On older hardware no image that fits the current slot reaches the logo.
Leave a valid BMP on the drive: stock firmware imports it on boot. The backup
also lets an interrupted update retry after the internal logo was overwritten.
This safeguard must already be present in the **running** OpenScope updater.

| Message | Meaning |
| --- | --- |
| `FILE TOO LARGE` | The image does not fit the application slot. |
| `NOT A FIRMWARE FILE` | The reset vector does not point into the application slot. |
| `FLASH WRITE FAILED` | The flash operation failed or the staged bytes did not match the file. |
| `TRANSFER INCOMPLETE` | The complete firmware file could not be staged. |
| `BATTERY TOO LOW` | Below 20 % and not charging; connect USB power and copy the file again. |
| `LOGO BACKUP FAILED` | No existing BMP was found, and the updater could not read the original, write a backup, or verify the new copy. No firmware was staged by this attempt. The BIN is kept. |

A client of the USB port gets the firmware version, the hardware revision and the update status
( packs `Info` and `UpdateStatus` ): the way to confirm which firmware runs on a device whose keypad cannot be reached.
A client may also send the image itself ( pack `UpdateFirmware`, with its CRC-32 in the header ); the common viewer and
`adhocscope` both do it.

## Hardware Versions

There are at least two hardware variants:

- `<HW4.0`: older hardware, app start at `0x08008000`, old FPGA transport.
- `HW4.0`: newer hardware, app start at `0x08007000`, newer FPGA bitstream and GPIOC parallel FPGA transport.

The older hardware build is the primary tested target at the moment. On HW4.0
the in-app firmware update has now been verified on a real device, in both
directions, including an update applied by a firmware that had itself been
installed that way. Oscilloscope, signal generator, multimeter and storage
behavior on HW4.0 still need confirmation on hardware.

## Project Status

The firmware already covers the core workflows, but there are certainly still things that can be improved, cleaned up, optimized, or made more accurate. Contributions, testing feedback, and hardware-specific findings are welcome.
