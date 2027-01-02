# What was changed in the original

Original: [mikljohansson/fnirsi-1013d-mcp](https://github.com/mikljohansson/fnirsi-1013d-mcp), commit `ee0142109909bd5a4e7637e85951eeee9430e3b2`.

Modified by the AdHoc-Protocol project: the instrument now talks to the computer with the AdHoc protocol, and gained the functions that the README of this folder describes. Date: 2026-12-27. The changed files stay under the license of the original.

## Changed files of the original

- `firmware/scope/acal_track.h`
- `firmware/scope/acq_view.c`
- `firmware/scope/adc_cal.h`
- `firmware/scope/bode_dsp.c`
- `firmware/scope/bode_dsp.h`
- `firmware/scope/bode_sweep.c`
- `firmware/scope/bode_sweep.h`
- `firmware/scope/bode_ui.c`
- `firmware/scope/bode_ui.h`
- `firmware/scope/build_id.c`
- `firmware/scope/cal_wiz.h`
- `firmware/scope/cal_wiz_ui.c`
- `firmware/scope/cap_stage.h`
- `firmware/scope/ctrl_page.c`
- `firmware/scope/disp_rate.c`
- `firmware/scope/disp_rate.h`
- `firmware/scope/display_control.c`
- `firmware/scope/display_control.h`
- `firmware/scope/enc_heal.h`
- `firmware/scope/ffconf.h`
- `firmware/scope/fnirsi_1013d.ld`
- `firmware/scope/fnirsi_1013d_scope.c`
- `firmware/scope/fpga_bus.h`
- `firmware/scope/fpga_control.c`
- `firmware/scope/fpga_control.h`
- `firmware/scope/fpga_counter.c`
- `firmware/scope/fpga_counter.h`
- `firmware/scope/fpga_log.c`
- `firmware/scope/fpga_log.h`
- `firmware/scope/fx_fft.c`
- `firmware/scope/fx_fft.h`
- `firmware/scope/gen_pat.h`
- `firmware/scope/menu.c`
- `firmware/scope/pc_cmds.c`
- `firmware/scope/pc_cmds.h`
- `firmware/scope/pc_decim.h`
- `firmware/scope/pc_hal.h`
- `firmware/scope/pc_hal_scope.c`
- `firmware/scope/pc_hooks.h`
- `firmware/scope/pc_ident.h`
- `firmware/scope/pc_life.c`
- `firmware/scope/pc_life.h`
- `firmware/scope/pc_logring.c`
- `firmware/scope/pc_logring.h`
- `firmware/scope/pc_mmu.h`
- `firmware/scope/pc_protocol.c`
- `firmware/scope/pc_protocol.h`
- `firmware/scope/pc_report.h`
- `firmware/scope/pc_rx_ring.h`
- `firmware/scope/pc_seq.h`
- `firmware/scope/pc_transport.c`
- `firmware/scope/pc_transport.h`
- `firmware/scope/pc_usbw.h`
- `firmware/scope/peak_bars.c`
- `firmware/scope/peak_bars.h`
- `firmware/scope/phos_map.c`
- `firmware/scope/phos_map.h`
- `firmware/scope/roll.h`
- `firmware/scope/settings_check.h`
- `firmware/scope/sinc_view.h`
- `firmware/scope/slider_ov.h`
- `firmware/scope/spec_fmt.c`
- `firmware/scope/spec_ladder.c`
- `firmware/scope/spec_ladder.h`
- `firmware/scope/spectrum.h`
- `firmware/scope/tb_view.c`
- `firmware/scope/tb_view.h`
- `firmware/scope/touch_pick.c`
- `firmware/scope/touch_pick.h`
- `firmware/scope/trig_ui.h`
- `firmware/scope/ui_ctrl.c`
- `firmware/scope/ui_ctrl.h`
- `firmware/scope/ui_diag.c`
- `firmware/scope/ui_diag.h`
- `firmware/scope/ui_diag_view.c`
- `firmware/scope/ui_fmt.c`
- `firmware/scope/ui_fmt.h`
- `firmware/scope/ui_meas.c`
- `firmware/scope/ui_meas.h`
- `firmware/scope/ui_menu.c`
- `firmware/scope/ui_menu.h`
- `firmware/scope/ui_settings.c`
- `firmware/scope/ui_settings.h`
- `firmware/scope/usb_interface.c`
- `firmware/scope/variables.c`
- `firmware/test/mock_hal.c` (in the original: `firmware/scope/host_tests/mock_hal.c`)
- `firmware/test/mock_hal.h` (in the original: `firmware/scope/host_tests/mock_hal.h`)
- `firmware/test/test_cap_hw.c` (in the original: `firmware/scope/host_tests/test_cap_hw.c`)
- `firmware/test/test_diag.c` (in the original: `firmware/scope/host_tests/test_diag.c`)
- `firmware/test/test_log.c` (in the original: `firmware/scope/host_tests/test_log.c`)
- `firmware/test/test_ui.c` (in the original: `firmware/scope/host_tests/test_ui.c`)

All other files of this folder are either unchanged files of the original, which `setup` brings back, or new files
of this project.
