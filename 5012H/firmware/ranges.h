// The ranges of the instrument, in one place for the firmware ( scope.c ), the virtual instrument ( sim/ ) and the
// client of this instrument ( examples/console/ ), which knows them and labels its values with them.
#ifndef _RANGES_H_
#define _RANGES_H_

// Time per division of each HS_*, ns.
#define RANGE_TDIV_NS                                                                                       \
  50, 100, 200, 500,                                                                                        \
  1000, 2000, 5000, 10000, 20000, 50000, 100000, 200000, 500000,                                            \
  1000000, 2000000, 5000000, 10000000, 20000000, 50000000, 100000000, 200000000, 500000000

// Vertical ranges VS_*: X( millivolts of one screen pixel ). A division is RANGE_PIXELS_PER_DIV pixels.
#define RANGE_VS(X) X(2) X(4) X(8) X(20) X(40) X(80) X(200) X(400)
#define RANGE_PIXELS_PER_DIV   25

#define RANGE_TRIGGER_PX       100          // the trigger level is within +- this from the screen centre
#define RANGE_OFFSET_PX        250          // 0 V is within +- this from the screen centre
#define RANGE_POSITION_NS      2000000000   // the screen centre is within +- this from the trigger
#define RANGE_RATE_LIMIT       13           // the sample rate is at most RANGE_RATE_HZ >> 0 .. this
#define RANGE_RATE_HZ          125000000    // two interleaved ADC samplings

#endif // _RANGES_H_
