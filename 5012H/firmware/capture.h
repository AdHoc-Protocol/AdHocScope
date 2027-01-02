/*
 * Copyright (c) 2019-2020, Alex Taradov <alex@taradov.com>
 * All rights reserved.
 *
 * Redistribution and use in source and binary forms, with or without
 * modification, are permitted provided that the following conditions are met:
 *
 * 1. Redistributions of source code must retain the above copyright notice,
 *    this list of conditions and the following disclaimer.
 * 2. Redistributions in binary form must reproduce the above copyright
 *    notice, this list of conditions and the following disclaimer in the
 *    documentation and/or other materials provided with the distribution.
 * 3. The name of the author may not be used to endorse or promote products
 *    derived from this software without specific prior written permission.
 *
 * THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
 * AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
 * IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
 * ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE
 * LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
 * CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
 * SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
 * INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
 * CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
 * ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
 * POSSIBILITY OF SUCH DAMAGE.
 */

#ifndef _CAPTURE_H_
#define _CAPTURE_H_

/*- Definitions -------------------------------------------------------------*/
#define BASE_SAMPLE_RATE       125e6
#define BASE_SAMPLE_PERIOD     (1e9 / BASE_SAMPLE_RATE)
#define CAPTURE_BUFFER_SIZE    (128 * 1024)
#define TRIGGER_MARGIN_SAMPLES 1024
#define DATA_BUFFER_SIZE       300

/*- Types -------------------------------------------------------------------*/
typedef struct
{
  int      size;
  int      min_value;
  int      max_value;
  int      vertical_position;
  int      frequency;
  int      min[DATA_BUFFER_SIZE];
  int      max[DATA_BUFFER_SIZE];
  uint8_t  flags[DATA_BUFFER_SIZE];
} DataBuffer;

// The capture kept in the memory for the remote client.
typedef struct
{
  uint32_t sequence;              // of the kept captures, from 1
  int      trigger;               // index of the trigger sample in the memory
  int      first, last;           // the samples the memory holds, from the trigger
  int      period;                // ns
  int      vs_mult, vpos;         // millivolts per code times CALIB_MULTIPLIER; of the vertical position
  int      vertical_scale;
  int      trigger_mode, trigger_edge, trigger_code;
  bool     ac_coupling, triggered;
  uint32_t blind_us;              // the input was not recorded so long since the kept capture before: it was being sent
} CaptureFrame;

/*- Prototypes --------------------------------------------------------------*/
void capture_init(void);
void capture_disable_clock(void);
void capture_task(void);                  // cuts the records of a slow time base from the running ring
void capture_start(void);
void capture_stop(void);
void capture_set_vertical_parameters(void);
void capture_set_horizontal_parameters(int sr_divider, int trigger_offset);
void capture_set_trigger_level(int level);
void capture_set_trigger_edge(int edge);
void capture_set_trigger_mode(int mode);
int capture_get_state(void);
bool capture_buffer_updated(void);
void capture_get_data(DataBuffer *db);
void capture_get_raw_data(int *raw, int size);

void capture_hold(void);                  // keep the next completed capture: the DMA waits after it
bool capture_frame(CaptureFrame *frame);  // the capture the memory keeps, false - none
void capture_release(void);               // the client has it: acquire again
void capture_stop_after(void);            // stop, keeping a whole capture in the memory
bool capture_stopping(void);              // stopped or about to
const uint8_t *capture_memory(void);      // CAPTURE_BUFFER_SIZE samples, a ring
// (lowest, highest) of each block of 'block' samples from 'index' of the memory; returns the bytes written.
int capture_peaks(uint8_t *dst, int index, int count, int block);

#endif // _CAPTURE_H_


