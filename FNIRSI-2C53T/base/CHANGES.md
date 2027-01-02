# What was changed in the original

Original: [DavidClawson/OpenScope-2C53T](https://github.com/DavidClawson/OpenScope-2C53T), commit `0850244d3d83c4c47be65629a59d9e3f14531989`.

Modified by the AdHoc-Protocol project: the instrument now talks to the computer with the AdHoc protocol, and gained the functions that the README of this folder describes. Date: 2026-12-27. The changed files stay under the license of the original.

## Changed files of the original

- `firmware/Makefile`
- `firmware/include/FreeRTOSConfig.h`
- `firmware/ld/at32f403a.ld`
- `firmware/ld/at32f403a_app.ld`
- `firmware/ld/at32f403a_guest.ld`
- `firmware/ld/gd32f307.ld`
- `firmware/src/drivers/button_scan.h`
- `firmware/src/drivers/fault.c`
- `firmware/src/drivers/fpga.c`
- `firmware/src/drivers/fpga.h`
- `firmware/src/drivers/fpga_bitstream_alt.h`
- `firmware/src/drivers/fpga_bitstream_own.h`
- `firmware/src/drivers/fpga_cal_table.h`
- `firmware/src/drivers/fw_loader.c`
- `firmware/src/drivers/fw_loader.h`
- `firmware/src/drivers/lcd.c`
- `firmware/src/drivers/usb_debug.c`
- `firmware/src/dsp/math_channel.c`
- `firmware/src/dsp/math_channel.h`
- `firmware/src/dsp/signal_gen.c`
- `firmware/src/dsp/signal_gen.h`
- `firmware/src/dsp/trig_edge.c`
- `firmware/src/dsp/trig_edge.h`
- `firmware/src/main.c`
- `firmware/src/tasks/input_handler.c`
- `firmware/src/tasks/input_handler.h`
- `firmware/src/ui/bode_ui.c`
- `firmware/src/ui/component_ui.c`
- `firmware/src/ui/meter_ui.c`
- `firmware/src/ui/persistence.c`
- `firmware/src/ui/persistence.h`
- `firmware/src/ui/resistor_calc_ui.c`
- `firmware/src/ui/scope_ui.c`
- `firmware/src/ui/settings_ui.c`
- `firmware/src/ui/siggen_ui.c`
- `firmware/src/ui/ui.h`
- `firmware/tests/test_persistence.c`
- `firmware/tests/test_trig_edge.c`

All other files of this folder are either unchanged files of the original, which `setup` brings back, or new files
of this project.
