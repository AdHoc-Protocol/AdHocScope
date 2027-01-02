# An output that has to give a PWM signal: 1 kHz, 30 % high, 0 .. 2.5 V. Here the generator of the oscilloscope plays the
# device ( the probe hook on the generator output ), so the walk-through runs on the bench with nothing else.
#   pb OUTPUT spec=pwm.spec

point OUTPUT "the output pin, ch1, a 10x probe"
se span=5ms range1=4V probe1=10 coupling1=dc trig=auto src=ch1 edge=rise level=1.2V
note the firmware drives this pin from a timer: a wrong frequency is the prescaler or the clock, a wrong duty the compare value
freq 1k+-1%
duty 30+-2
max 2.2..3
min -0.3..0.3
