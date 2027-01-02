# A desktop motherboard that does not start: the fans do not turn, or turn and nothing comes on the screen.
# Every point is measured with the ground clip on a screw hole or on a black wire of the 24-pin connector.
# The limits are those of the ATX power supply design guide; take the BIOS chip and its pins from the board's own data.
#   pp spec=board.spec              what is measured, what is next
#   pb STANDBY spec=board.spec       after the probe is on the point

point STANDBY "purple wire of the 24-pin connector ( +5VSB, pin 9 ), ch1; the PSU plugged in, the board off"
se span=10ms range1=2V coupling1=dc trig=auto
note nothing works without it: a dead supply, or a short on the standby rail of the board
mean 4.75..5.25
ripple <=0.1

point BUTTON "PWRBTN# of the front panel header, ch1; press the power button while it measures"
se span=2s range1=1V coupling1=dc trig=auto
note if it does not fall, the button or its wires are broken
max >=2.4
min <=0.4

point PS_ON "green wire ( PS_ON#, pin 16 ), ch1; press the button while it measures"
se span=2s range1=2V coupling1=dc trig=auto
note high after the button: the board does not ask the supply to start ( its standby logic or chipset )
min <=0.4

point RAIL_3V3 "orange wire ( +3.3V, pin 1 ), ch1, the board asked to run"
se span=10ms range1=1V coupling1=dc trig=auto
note out of limits: the supply or a short on the rail
mean 3.135..3.465
ripple <=0.1

point PWR_OK "grey wire ( PWR_OK, pin 8 ), ch1; press the button while it measures"
se span=2s range1=2V coupling1=dc trig=auto
note low: the supply does not call its rails good, the board is held in reset
max >=2.4

point RTC "one leg of the 32.768 kHz crystal by the battery, ch1, a 10x probe ( 1x stops it )"
se span=1ms range1=200mV coupling1=ac trig=auto probe1=10
note no clock: a dead battery, the crystal or the chipset; the board then does not start at all
freq 32768+-3%
ripple >=0.1

point BIOS "the BIOS memory ( 8 pins ): d0 = CS# pin 1, d1 = CLK pin 6, d2 = MOSI pin 5, d3 = MISO pin 2; start the board"
se mode=logic span=3ms src=d0 edge=fall trig=single
note the chipset reads its first instruction from here; what the memory answers: pa spiflash clk=d1 mosi=d2 miso=d3 cs=d0
count d0 fall >=1
count d1 fall >=8
pa spiflash clk=d1 mosi=d2 miso=d3 cs=d0
