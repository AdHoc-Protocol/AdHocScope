# Every command in full

The source of `h <code>`. A section: `## name [other names] [@Instrument,Instrument]`; without `@` it is for all,
with it for those instruments only ( the class of its driver ). The header holds names, the text holds codes, which are
all that is typed ( Codes.cs ). A command added to the program gets its code there and its section here:
`common/tool/check-help/Check.cs` fails when a command has none or a key it reads is not told.

## conventions
All decoders ( ow ir ws dx et mb nm ln ca sd is ds sb cf dh sv wg ps md mi jg ub r5 pl bi and the car and board ones )
answer with counts, faults and pace; few messages are listed, many are counted by kind. list=on or limit= lists them;
grep= ( text ), since= until= ( times ), errors=on narrow.
A command is `code [word ...] [key=value ...]`; words with spaces in "double quotes". A code is one or two letters or
digits; `h` lists every code with its name.
Numbers take units: time `2 10ms 5us 100ns`; frequency and rate `50 400k 1.5M`; volts `1.6 1.6V 200mV`; per cent `30 30%`.
A source ( `src`, or the first word of an analysis command ): `ch1 ch2`, `d0..d15`, pins of an STM32 ( `a1` ), or an
expression: `ch1-ch2`, `ch1/lp:10k`, `ch1/med:5` ( filters and math: h mx ). Without one: the source of the capture.
Commands that read a capture ( wv m f ua i2 sp la and every analysis ) read `last`, the newest one taken.
`name=x` a kept one; `file=x.csv [fs=1M]` a table of another device, `file=x.adh` a data file; `new=1` a fresh one first.
`ld x` ( a kept capture, a table ) makes it `last`; so does `file=x` where no instrument is reached: it is typed once.
A table: a column t / time gives the rate, d0.. are logic lines, a column ch1 is ch1, any other column gets a free
number ( the NOTE of the reply says which, and what was wrong with rows or times ).
`take` sets up, records, judges and restores in one command ( the car analyses: h take ).
`rec=x` reads a recording of `tp` instead, `at=12s [span=10ms]` one moment of it, `since=10s until=20s` a part.
Exit code, shown after a command: 0 done, 1 failed ( `error: ...` then `-> what to do` ), 2 a check found a difference or
a fault, or answered INCONCLUSIVE ( the record can not carry a verdict, with what would ) - a result, not a failure.
A change of a setting changes the instrument itself, so every page open at the gateway shows it: the person sees it.
Files are kept in the folder captures/ on the computer of the instrument; a file there is named by its bare name too
( vf limits.rules, pb board.spec, m file=t.csv ). A chat that came from outside ( MCP through a
tunnel ) names files inside that folder only: `captures/board.spec`.
The command line chooses the gateway by `port=` or `gateway=host:port`; a chat over MCP has the instrument of its server.
A command over 3 s says on stderr what it waits for and how long is left; Ctrl+C or `adhocscope wj cancel` cancels it
( `wj`: what runs ), over MCP `wj n cancel`. A cancel ends at the next wait and sets back what the command had set;
writing into the instrument is not broken off.

## help
h guide                  start here: the instrument, how to get what is usually asked, what changes it, what to believe
h                        every command of the connected instrument: code and a few words
h <code>                 everything of one command: words, values, what it returns and changes, an example
h <word ...>             searches commands, guides and the C# API: h rise time, h dead time
h fn                     every function a line each
h advise                 choosing a method for the person's goal, probe mistakes and how to see them, safety
h repair|car|analysis|diagnosis|gw|scenarios|manual|reference               a whole guide; reference: every command in full
h excel                  the person wants the data in Excel: their steps
h conventions            units, sources, files, exit codes
Changes: nothing.

## functions
fn                       every function, a line each; `-` in front: this instrument can not take it from its own inputs
fn <word>                the same as h <word>
Changes: nothing.

## api
ap                       the C# API for scripts: the same functions as the commands, with the calls of this instrument.
For a program that can run code; a chat that can only call commands does not need it.
Changes: nothing.

## look
l
Returns: where the instrument is, its settings, and one capture taken with them ( without a trigger where none comes ),
summed up per input. The first command to run.
Changes: no setting; one capture is taken.

## info
in
Returns: the instrument, its firmware, inputs, rates, record lengths, generator. Changes: nothing.

## state
s
Returns: the settings now, as `se` words. Changes: nothing.

## set
se k=v [k=v ...]         only what is given is changed, the rest stays
Returns: what it changed ( the whole state where the driver does not tell its settings ). A value the instrument does not take is refused with what it takes.
Changes: the instrument, and so the screen of the person; the generator output too ( gen= wave= ampl= ).
Example: se mode=both span=10ms src=ch1 edge=rise level=1.6V trig=normal
Keys:
  mode=      which inputs are taken          logic=on|off   logic lines beside the analog ones
  acq=       sample, average or peak         rate=          samples a second
  span=      seconds of a capture            len=           samples of a capture
  div=       seconds of one division of the screen, in place of span= ( `c` takes it too )
  pre=       where the trigger stands in the capture, per cent
  trig=      auto ( free runs when no trigger ), normal ( waits for it ), single ( one shot )
  src=       the source of the trigger       edge=          its edge
  level=     volts, or mid ( the middle of the signal )      hyst=   volts the signal must cross back
  range1= range2=        full height of an input, volts: all the divisions of the screen, 8 on most instruments, 10 on
                         some ( with one connected: told below )
  coupling1= coupling2=  dc or ac            probe1= probe2=   the factor of the probe: volts are told at its tip
  gen=       generator frequency, or off     duty=          per cent of the square wave
  wave=      shape of the generator          ampl=          its volts peak to peak
  offset=    its middle, volts

## undo redo changes
u [n]                    takes back what the last command (n: commands) changed in the settings
re [n]                   does again what u took back
cg [n|all]               the last 10 commands (n: of them) that changed settings, a line each with old>new, and where one
                         is in that history
For "take that back" and "no, do it again": run u, then re. Only what the command had changed is set back: what the
person or another program changed since stays. Run and stop are not part of it: u never starts or stops captures.
Returns: what was set; a setting the instrument would not take back is named. Changes: the settings.
What is kept: the changes of commands of this program ( se, a, c k=v, the commands of the instrument ) - not of the
web page; the last 100, per instrument, in captures/undo-<instrument>.txt. A new change drops what was undone.
Not to be undone: whatever confirm=yes guards ( calibrations, factory adjustment, network, keys, ss, rs ),
captures that were taken, files that were written. A driver has it when it can tell its settings as commands;
`fn` marks it where not.

## auto
a [ch1|ch2|both|d0..]         finds range, time base, rate and trigger for that source ( ch1 ), takes a capture
Returns: the capture summed up, then the settings chosen. A logic line: a rate that keeps its shortest pulse.
Changes: mode, range, rate, length, trigger ( auto, the source, edge, level, position ). Takes some seconds.
Example: a both

## cap
c [k=v ...] [wait=3] [avg=1] [smooth=0..4] [name=x]
One capture. k=v: as in se, applied first and kept. wait: seconds for the trigger. avg: mean of that many captures.
smooth: less noise by averaging neighbours, 1..4 stronger. name: keep it also under that name.
Returns: points, rate, time span, per input min max mean, frequency, duty; per logic line edges. Kept as `last`.
Changes: the settings given. Fails with what to do when no trigger came ( trig=normal or single ).
Example: c span=2ms src=ch1 level=1V trig=normal wait=10 name=boot

## single
sn [wait=10] [name=x]
Arms one shot and waits for the trigger of the settings ( se src= edge= level= first ); the acquisition is then held.
Returns: the capture. Changes: the acquisition stops on the shot ( r goes on; where the instrument keeps
trig=single after it, se trig=auto ). Example: sn wait=30 name=reset

## record
rc <seconds> [rate=] [name=x]           the stream of the instrument, without gaps, as long as that; also kept as `last`
Returns: the capture summed up, with what was lost if anything. rate: samples a second; the highest without it.
Changes: the instrument streams for that time. Example: rc 2 rate=100k name=gps
An instrument without a stream says so; then `ts` records its captures, with gaps.

## sweep
sw [from=100] [to=100k] [points=10] [in=ch1] [out=ch2]          or: sw 100 100k
      [save=name] [reference=name] [csv=file]
Frequency response: the generator drives the circuit, `in` is the signal that goes in, `out` what comes out; points are
spread logarithmically. Wire the generator to the circuit and to in, the circuit's output to out.
Returns: a line a point: Hz, volts in, volts out, gain dB, phase. An instrument with one input tells the swing, no phase.
Changes: the generator ( left on at the last frequency ), trigger, rate and length stay as the sweep set them, unless
the part about this instrument says it puts them back.
save: the points are kept as name.response.csv. reference: a sweep kept so is taken out - gain and phase are told
against it at the same frequencies; take the reference with the input on the generator itself, and what the generator,
the cable and the input do is gone. csv: the points as a table ( hz, volts, in_volts, gain_db, phase_deg ). Under the
points: the greatest gain and where it has fallen 3 dB. Example: sw 100 100k save=direct, rewire, sw 100 100k
reference=direct

## longrec
lr <seconds> [every=1s] [src=ch1] [name=log] [rows=20] [csv=file] [stream=on] [rate=]
ls [name|file.adh] [rows=20] [csv=file]
The long recorder, for minutes or hours: of every interval the lowest, mean and highest volts of an input, saved as
name.adh ( the log of the web page; written every half minute too ). Without a stream it takes captures, and between
two of them nothing is seen; where a stream already runs, or with stream=on, it takes the stream without gaps at about
rate= samples a second ( 100k ). every: from 100ms. Volts of an input only, not logic lines.
Returns: the lowest, mean and highest of all and up to `rows` intervals; csv: every interval as a table. ls opens a
kept one, the web page's too.
Changes: without stream only what a capture changes ( DSO5012H, DSO-TC3 set what their recorder needs ); with stream=on
the instrument streams for that time. Example: lr 3600 every=10s name=night csv=night.csv

## catch
cx [seconds=30] [src=ch1] [baud=] [fmt=8N1] [inv=on|off] [rate=] [text=".."] [first=on] [words=100] [hex=on] [save=name]
Waits on a quiet serial line and takes every word off the stream without gaps, however rare; the instrument must have a
stream. baud, fmt, inv are found from the words when not given; a speed up to a third of the fastest stream.
text: only words that hold it. first=on: ends at the first. words: ends after so many. A word that repeats at once is
told once with a count. save: the trace of the last word is kept as a capture ( ua name=x, wv name=x ).
Returns: each word with its time from the start, errors if any; a line without pauses as one run of bytes.
Changes: the instrument streams for that time; what the stream needs is put back. Example: cx 60 text=ERROR first=on

## ref
rf                       the references kept ( as rl ); rf is no command for one of them: the others below take a name
rr <name> [src=ch1] [for=5s] [rate=] [wait=60]
rm <name|file.adh> [src=ch1] [tol=10] [wait=60] [save=name]
rd <name> <other> [tol=10]  /  rw <name>  /  rl  /  rk <name>  /  rn <old> <new>
A known good signal and the comparison with it, as Reference of the web page. rr and rm wait for the line to
change ( at most `wait` ), then take it off the stream: for= long, compare as long and as fast as the reference. Start
the board, or make it send, while the command waits; a line that is busy already is taken at once. rm pairs the
pulses from the first edge: tol is the per cent a width may differ. rate: 400k at most without it. file.adh: a
reference the web page saved. rd compares two kept ones without the instrument.
Returns: PASS, or FAIL with the places that differ ( exit 2 ); what was taken is kept as `last` ( save: also that
name ): wv, ua read it.
Changes: rr makes name.ref.adh in captures/, rk removes it; the instrument streams while it waits.
Example: rr boot for=2s, repair, rm boot

## excel
ex file=x.csv | ex [out] name=<kept>    the samples of a file or a kept capture as a workbook; no gateway needed
ex [signal|trend] [rows=] [every=1] [name=live-signal] [date=ymd|dmy.|dmy/|mdy/] [hours=24|12]
eq [signal|trend] [rows=] [every=1] [save=file.pq]
A workbook of Excel ( or a query of its Power Query ) that reads the instrument again by itself every `every` minutes:
signal - the samples as they are now, trend - the measurements over time. It needs the gateway started as
`adhocscope gw`, and Excel on that computer. date, hours: how times are written in the workbook.
Returns: the path of the .xlsx kept in captures/ ( open it, Enable Content ), or of the .pq file with the query, whose
text goes into Data > Get Data > Blank Query > Advanced Editor.
Changes: nothing on the instrument. Example: ex trend every=5 name=night

## watch
w <seconds> condition ... [src=ch1] [save=x]
Takes captures one after another for that long and tells those that meet any condition; for a rare fault.
Conditions: pulse<t ( the shortest pulse ) vmax>V vmin<V pp<V freq<Hz duty>% - measured over the capture, with < or > ;
high<t high>t low<t low>t period<t period>t gap>t ( no edge for longer ) slow>t ( an edge slower ) v>V v<V - places
found in it.
Returns: how many captures, how many matched ( and their share ), and how much of the time the signal was seen - screens
that overlap count once; the first three kept as event-1..3 ( save: the first also as that name ).
Changes: nothing but what the captures need. Example: w 60 pulse<2us vmax>3.5

## wave
wv [src .. | both] [cols=64] [from=] [to=] [name=|file=|new=1] [csv=out.csv]      csv=: the samples from .. to as a table instead
The shape as text: two rows of digits, the lowest and highest sample of each column. from, to: times from the trigger
( -1ms 2.2ms ) or sample numbers. Changes: nothing ( new=1 takes a capture ).

## meas
m [src ...] [name=|file=|new=1] [csv=out.csv]      csv=: the capture as a table too; no src: every input of it
An analysis that reads `last` says of when it is; settings changed since it was taken: a new one is taken first.
Returns: min max pp avg rms; of a periodic signal f, T, duty ( share above the middle ), high ( its time ) and the
number of whole periods; tr tf ( rise and fall, 10..90 %; `<12us` - under three samples,
the capture can not show how fast it is: a faster time base or the record memory can ). Example: m ch1

## cursor
cu <t1> [t2] [src ...] [name=|file=|new=1]
The cursors of the screen. A place: a time from the trigger ( -200us 1.5ms; 0 is the trigger itself ) or a sample
number ( #250; any other number without a unit too ); sources: without them every input and logic line. Returns: of every source the volts at each place, the difference and, between them, the
lowest, highest and mean; dt and 1/dt. Where a level is crossed: fd. Changes: nothing ( new=1 takes a capture ).
Example: cu 0 1ms ch1 ch2

## xy
xy [x y] [points=20] [name=|file=|new=1]
The XY view: y against x, of a transfer curve, a hysteresis, a phase loop. Returns: the straight line fitted through
the samples with r2; x in points equal parts with the mean, lowest and highest y, and y while x rises and while it
falls - where they differ, the loop is open. Without x y: the first two inputs. Changes: nothing.
Example: xy ch1 ch2 points=40

## picture
pc [src ...] [from= to=] [ref=kept] [stack=on|off] [save=picture] [name=|file=|new=1]           pc xy x y
The screen as a 960x540 .png in captures/, as the instrument shows it: every input over the full height in its own window
( range= zero= ), on the grid of the instrument's divisions, the volts of the lines at the left ( first input ) and right
( second ), a tag 1> 2> at 0 V, times below, the trigger dashed; logic lines in stripes at the bottom. Math and tables
have no window: fitted. Traces that would cover each other get a lane each ( stack= decides ). from= to=: that stretch across the whole width ( places as of cu ). ref= draws a kept capture dim
behind. pc xy: y against x. The answer tells each trace's colour and volts a division. A chat over MCP gets the image
itself. Changes: a file.
Example: pc ch1 ch2 from=-100us to=300us ref=good

## spec
f [src] [name=|file=|new=1]
Spectrum. Returns: the fundamental ( Hz, volts, dB ), harmonics, THD, other strong lines. With under some periods in
the record no harmonics and no THD are given, and the answer says which span to take.

## uart
ua [src] [baud=] [fmt=8N1] [inv=on|off] [hex=on] [limit=400] [name=|file=|new=1]
A serial line read from a capture. Without baud= and fmt= they are found. fmt=: data bits 5..9, parity N E O M S, stop
bits 1, 1.5 or 2 ( 7E1, 9N1 ); a 7 bit line with parity reads clean as 8N1 too: then "also fits 7E1" shows its text.
grep= since= until= errors=on list=on: the messages ( split at pauses ) instead of the whole stream.
inv=on: the line idles low. hex=on: bytes in hex ( limit 2000 ). limit: bytes shown.
Returns: speed, format, text or bytes, framing and parity errors. Needs 4 samples a bit at least, better 10.
Example: ua d0 baud=115200

## i2c
i2 scl=<src> sda=<src> [limit=40] [name=|file=|new=1]
Returns: a line a message: time, address, read or write, data; a "!" after a byte ( the address too ) is its NAK.
Example: i2 scl=d1 sda=d2 new=1

## spi
sp clk=<src> [mosi=] [miso=] [cs=] [mode=0..3] [lsb=on] [limit=40] [name=|file=|new=1]
mode: CPOL and CPHA, told from the lines when not given; lsb=on: bit 0 first; without cs= words are cut at pauses.
Returns: first the whole ( clock frequency, bytes a transfer, bursts of clocks not a multiple of 8, the first bytes
MOSI sent and how often, a data line stuck at 00 or FF ), then a line a transfer: time, MOSI and MISO bytes.
Example: sp clk=d0 mosi=d1 cs=d3

## la
la [name=|file=|new=1]        what every logic line of a capture does: level, edges, shortest pulse, frequency, duty

## use
us 192.168.1.5:8510 ( or us 8661 )   the gateway the commands typed in this folder go to, instead of gateway= in every one
us                                   which one they go to now
us off                               forgets it
Kept in captures/gateway. gateway= and SCOPE_GATEWAY are stronger; a reply that used the kept one says so.

## save
sa <name>                keeps the last capture as captures/<name>.adh ( the common format, read by the viewer too );
                         name=<name> is the same
sa <name> file=x.csv     keeps what a file holds, without reading it first; sa <name> name=<kept> a copy of a kept one
sa <name>.csv            as a table: t in seconds from the trigger, the inputs in volts, the logic lines ( m file= reads it )
sa <name>.xlsx           as an Excel workbook
Changes: a file.

## load
ld <name>                shows a kept capture ( a name ending in .csv: a table ); name=<name> is the same. It is
                         `last` from then on: commands read it without name= ( what was last is prev )

## files
fi                       the kept captures, the newest first, a line each: name ( as typed ), when, each input's
                         lowest..highest volts, length. Changes: nothing.

## cmp
cm <reference> [other] [src=] [tol=0.1V]
cm <ch near> <ch far> [tol=]     both ends of one wire in one capture: ch1 where the signal is made, ch2 where it arrives
Compares a kept capture with another kept one ( also file= / name= ), or with a new capture taken at the rate and length of the reference
( that changes rate and length ). tol: volts a wave or level may differ; pulses of digital signals may differ by 5 %.
Returns: PASS, or FAIL with what differs ( exit 2 ). Example: cm good src=ch1 tol=0.2V
Two inputs ( cm ch1 ch2 ): levels at each end, a high arriving lower or a low arriving higher, no signal at the far end,
and the places where one end moves and the other not ( an open contact, noise picked up ); exit 2 when the ends differ.
A capture too coarse for the signal is not judged: me both ( the record memory ), then cm, or a shorter tb span=.

## sample
gr <point> [ch1|ch2] [ch2=<point2>] [start=ch1|ch2 [edge=rise|fall] [level=V]] [sync=ch1|ch2|self|no] [speed=any]
   [bus=<code> baud= src=] [v=3.3|lo..hi] [v2=] [len=] [n=] [note=".."] [by=] [new=yes] [ground=yes|no] [grounds=ok]
Records a point of a KNOWN GOOD board or car as the sample gc compares with: the signal with the settings it was taken
with ( they are put back after ). Name points as on the photos of the job. Sets the window and length itself ( v=, v2=
the voltage expected on ch1, ch2; len= seconds; se keys may be given; fit=no leaves the ranges ), 3 takes; a DC rail also
AC coupled, for its ripple ( ripple=no: not ). The same words again ADD takes: those of a second good unit give the real
spread; with one take gc can not answer SAME. new=yes records anew ( the old is kept aside ). A signal cut off by the
window is widened and taken again, and refused if it still does not fit. ground=yes: a ground point, flat when good,
judged by its offset and noise ( by itself for a name with GND or CHASSIS ).
  start=ch2   what happens once: every take begins at an edge of that input ( power rail, reset, button ); the command
              says `armed`, then switch on. Times in gc count from it. 1 take a run: switch off, send gr again.
  sync=ch2    an engine or a wheel: compared angle for angle of the cycle of that input, whatever the speed ( a toothed
              wheel with a gap is found by itself, sync=no: not ). speed=any: frequency follows a speed that is not the
              board's ( fan, motor ).
  bus=ca      compared by what is said too ( messages, periods, constant bytes, where it stops ); ca ln u i2 sp ...
  name=x, file=x.adh|x.csv   a kept capture as the sample.
depth=10M for a longer record; wait=s for the start. A set per board or car model: gb.
TELL THE PERSON before a second probe goes on: both ground clips are one wire ( earthed through the computer ); both go
to the ground of one supply, never to anything mains powered. A command with two points is refused until grounds=ok says
it was told ( gc too ).

## collate
gc <point> [ch1|ch2] [ch2=<point2>] [n=] [tol=3] [ftol=2.5] [unit=<id>]
gc <point> live grounds=ok [live=ch2]
Takes the point of the one under test as its sample was taken ( sets up and puts back ) and says what differs; all is
computed here, do not read samples. Put the same probe on the same input; it waits for `armed` where the sample has a
start. A point that shows nothing is taken a second time by itself. Verdict first, exit 0 SAME, 2 DIFFERS or
INCONCLUSIVE:
  SAME           what was compared ( good|here and the tolerance ), and what could not be judged
  DIFFERS        differences, the one that matters most first: what, good, here, when, sure|likely|weak
  INCONCLUSIVE   why the takes can not tell and what to do ( one take, x1/x10, mains hum = probe in the air, too coarse,
                 clipped, too short )
Tolerance: the spread of the good takes and a floor ( tol= per cent of level, ftol= of frequency ); n= takes of this one,
a fault that comes and goes. switch=ok: a factor of 10 is the board, not the probe switch. speed=any as in gr. unit=
names the board under test ( gb keeps results by unit ). name= or file= judges a kept capture.
live: both boards at hand, an instrument with two inputs: the good one on CH1, the suspect on CH2 ( live=ch2: the other
way ), the same point on both, taken at one instant, no sample needed; the difference CH2-CH1 is judged too ( where, how
large; skew and edges left out ), and CH1 is kept as the sample. n=3 takes; len= v= as gr. grounds=ok only after the
person was told and agreed: the two ground clips are ONE wire ( and earth through the computer ) - two boards on one
supply or battery, or both floating low voltage; never different supplies, never anything mains powered or referenced.
Not sure: gr on the good one, gc on the other, one at a time.
The pictures: gp <point>. The whole board: gb.

## golden
gb [<set>] [unit=<id>] | gb list | gb <point> | gb export=<file.zip> | gb import=<file.zip>
Without words: the unit under test point by point - DIFFERS ( worst first ), INCONCLUSIVE, same, not compared, the
first divergence in time after a start, the order of events good|here, what to probe next. exit 0 only when all are SAME.
<set> chooses ( or begins ) the library of a board or car model, kept for later jobs in captures/golden; gb list: all
sets. <point>: its takes ( who, when, instrument ) and the last result. export=, import=: the set as one file to another
computer ( points it already has stay as they are ).

## overlay
gp <point> [from=t] [to=t] [unit=]
A picture ( png ): the good takes green, the one under test yellow, red where they part; a cycle of an engine over
0..360°. For the person, or when the words are not enough.

## what
wh <file>                what a data file or a table ( .csv ) holds: of which instrument, inputs, samples, rate,
                         levels, which column is which; a kept capture by the name of ld. No instrument needed.

## instruments
im [name]                the instruments the program knows, and what one can do. No instrument needed.

## tape
tp                                       the recordings and whether one runs
ts [name | name=] [seconds=] [rate=]     records on the computer of the instrument until tx or that time; rate=
                                         starts the stream first, else what runs is recorded; no name: rec-<date>-<time>
tx
tv [name] [from=] [to=] [cols=64] [list=on]  the shape of the recording or a part ( times from its start ); captures
                                         alike one after another are one row, list=on: a row each
tt [name] [save=tape]                    fetches a recording: then m wv ua vb tr ... rec=tape takes all of it
tw [name] [save=] [from=] [to=]          an Excel workbook of it
tq [name] [samples] [from=] [to=] [rows=1000] [save=]      a Power Query for Excel that reads it live, written to a
                                         file ( <name>.pq ) for the person to paste
Without a name: the newest. Needs the gateway started as `adhocscope gw`.
Changes: rate= starts the stream of the instrument; recording goes on after the command ends.

## history
hi <name | rec=name | name=capture>          what a recording holds: captures, their time, gaps, inputs. Changes: nothing.
The time of a recording is the clock at which its captures came. Screens that overlap ( slow time bases send the same
samples again with a little more at the end ) add only what is new and are one capture for every command with rec=.

## trend
tr [src] [rec=name] [since=] [until=] [step=] [join=] [what=mean|freq|period|duty|high|low] [expect=3.3+-5%|a..b|<=x]
How a value of a source went over a recording: a line a step, every stretch outside expect= with its moment.
step: seconds a line; steps alike within 3% of the whole span are one row ( from..to ). join: excursions closer than
that are one. Without rec=: the last capture or name=.
Returns: the table; exit 2 when something was outside. Example: tr ch1 rec=night expect=3.3+-5%

## packets
pa <ua|i2|sp|spiflash|ca|ow|ir|ln|dx|mb|nm|sd|md|is|sb|cf|ds|sv|dh|wg|ps|mi|jg|ub|r5|pl|kl|j8|sj|p5|pm|pd|hd|fx>
   [src] [rec=name] [since=] [until=] [grep=text] [errors=on] [stats=on] [limit=50] + the keys of that decoder:
   ua [baud=] [fmt=] [inv=] [pause=] ; i2 scl= sda= ; sp and spiflash clk= [mosi= miso= cs= mode= lsb=] ;
   ca [bitrate=] ; pm scl= sda= [chip=] ; kl [baud=] ; j8 [mode=] ; sj [tick=] ; p5 [baud=] [bits=] [check=]
Over 16 messages and no grep/errors/since/until/limit: a line a kind ( count, pace, first at, different texts, last )
and the faulty ones with times; else the rows ( time from the trigger, in a recording from its start ).
stats=on: the summary always. pause: the silence that ends a frame.
Returns: exit 2 when a message is faulty. Example: pa i2 scl=d0 sda=d1 rec=boot errors=on

## probe
pb <point> spec=<file> [se keys ...] [note="..."] [rec=|name=|file=]
Measures one test point of a board and judges it. spec: a text file of points with their limits:
  point VCC3V3 "right pin of C7"        ( name, then where to put the probe )
  se span=10ms src=ch1                   ( settings of the capture; without: a ch1 )
  note expected steady
  mean ch1 3.3+-5%                       ( rules, one a line: h vf )
The capture is kept in captures/cases/<spec>/ under the point's name. Returns: PASS or FAIL ( exit 2 ) and the numbers.
Changes: the settings of the point, or those of a. Example: pb VCC3V3 spec=captures/board.spec

## probes
pp spec=<file>           every point of the specification: measured or not, PASS or FAIL, and which to probe next.
Changes: nothing.

## point
pt <place ...> [say="text"] [name=capture]         marks places on the screen of the person
pt live <place ...> [say=]                         on the live signal instead of a kept capture
pt off                                             takes the marks away
A place: time[/volts][:label], time from the trigger: 1.2ms  1ms..2ms  3.3V  1ms..2ms/0.8V..2V:glitch ( 16 at most ).
Without name= or live the page of the person shows the capture `last` with the marks.
Changes: the person's screen; no setting.

## shown
sh [wait=s] [save=shown]
What the person pointed at and sent with "Show to AI" on their page: text, marked places, their capture ( kept under
save= ). wait: how long to wait for them ( 120 s when nothing is there yet ). Changes: nothing.

## note
nt <words ...>           a message on the pages of the person. Changes: nothing but that.

## job
A repair with the person at the probes: you see their photos, mark on them where to put what, they do it and answer on
the page /j of the gateway, you measure and keep what each point showed. The page opens on the computer of the gateway;
on a phone through a tunnel to it, as https://.../<secret>/j with the access from outside on ( h mcp ). The job lives in
the gateway: a command line, a chat over MCP and the page see one job; commands typed beside it are sent to it
( gateway=host:port ). What the person sends is told in a NOTE line under every reply until jw has read it.
jb                                 the job: photos, the open step, the map of measured points
jb title="no power" [kind=car]     names the job, starts one if there is none; photos, steps and points stay
jb new=yes title="..." [kind=car]  another board or car; the job before is kept
jb report [note="..."]             the report as job-report.html and /j/report; note: the conclusion, kept
jb list                            the jobs kept
jb open=job-<date>                 takes a kept job up again; the present one is kept
The rest, each with its own h: ja ( add a picture ), jv ( look ), jm ( mark ), jq ( ask ), jw ( wait ), jr ( record ).
jb also lists the person's last three answers with their times, the named points, and where the probes are now ( the
marks of the steps answered done ); fi shows that for the captures taken since.
The method and the dangers: h repair ( a board ), h car ( car electronics ).

## job_add
ja board.png [name=top]            adds a PNG of the computer of the gateway ( the person adds theirs, any format, on the
                                   page /j ); jw and the NOTE line do not report it as news
The rest of the job: h jb

## job_view
jv p1                              the photo p1 as an image you look at, with a grid of its pixels, the marks and the
                                   points. x,y of every command are the numbers of that grid, not pixels of the picture
jv p1 at=812,440 [size=300]        a part of it, enlarged to about 900 pixels; grid=off marks=off for a clean one
The answer names a file picture: ...; a chat over MCP gets the image itself, one with a shell opens the file.
The rest of the job: h jb

## job_mark
jm p1 812,440 role=ch1             a mark where they put something. role: ch1 ch2 ( probe tips ), gnd ( ground clip ),
                                   look ( anything else ). box=x2,y2 a rectangle from x,y; from=x0,y0 an arrow from
                                   there to x,y; say="pin 8 of U3"
jm ch1=BAT+ gnd=p1:80,70           as jq takes them: several marks in one line
jm off [n]                         takes off mark n of the open step, without n all of them
jm name=BAT+ p1 812,440            names a point once; from then on jm BAT+ role=gnd, jq ch1=BAT+, jr on=BAT+
jm names p1 BAT+ 812,440 GND 900,440     several names in one command
jm pins ECU p1 1475,1105 1867,1105 1475,1169 count=15 rows=3
                                   names the pins of a connector: x,y of pin 1, of pin <count> ( the two ENDS of the
                                   first row, never pin 2 ) and, with rows>1, of the first pin of the last row; ECU.1 ..
                                   ECU.45, numbered along the rows. A mark given by numbers is told which pin it is on,
                                   or that it is between pins
A mark given by numbers comes with the place enlarged ( picture: ... ; a named point: picture=yes ): look at it before jq. The person sees the marks of a step
when jq sends it. Again with the same role on the same photo ( look: at the same spot ) replaces the mark. Marks collect
in one step until it is answered.
The rest of the job: h jb

## job_ask
jq "Put CH1 on ..., press Done"    the words of the step: they go to the person's page in large letters, with its marks
jq "..." ch1=ECU.23 gnd=BAT- wait=120    marks, words and the wait of jw in one command: ch1= ch2= gnd= look= take a
                                   named point or p1:x,y ( places given by numbers are shown back once )
The rest of the job: h jb

## job_wait
jw [wait=120]                      waits for the answer: done, cant, unsure or note, with their words and the places
                                   they tapped; a photo they add ends the wait too. After wait seconds: nothing yet.
Keep wait under the time your shell or chat gives a command, and call it again.
The rest of the job: h jb

## job_record
jr U7.out "0.92 V, 400 mV ripple" v=bad [on=p1:812,440]      keeps what a point showed; v=ok|bad|fixed|?; on= puts it on
                                   the photo ( a coloured dot for you and the person )
jr TP1 ch1 v=bad [words]           the value written by the program from the last capture of ch1 ( mean, min..max, pp,
                                   frequency ), the dot where the ch1 mark was put ( on= says another )
jr off U7.out                      removes it
on= takes a named point too: on=ECU.23
The rest of the job: h jb

## identify
id [src] [name=|file=|new=1] [take=no|time]
What is on a line, told by measuring and by decoding: a supply or nothing, noise, mains hum, sine, triangle, sawtooth,
square, PWM, servo, UART with speed and format ( and over it NMEA, Modbus RTU, MIDI, DMX, SBUS, CRSF by their frames ),
CAN, CAN FD, FlexRay, LIN, K-line, J1850, SENT, USB PD, 1-Wire, WS2812, DShot, infrared, HDMI CEC, DHT, 10BASE-T, the
buses of several lines ( I2C with which line is SCL, SPI ... ) - with its numbers and what to run next, a decoder with its
speed and lines filled in. Without src: every input. The first analysis to run on an unknown signal.
The first line of an answer ends with how sure it is: [proven] check sums are right; [decoded] a decoder reads it whole,
there is no check sum; [shape] measured from the wave, no protocol claimed; [guess] looks like it, the decoder does not
bear it out; [unknown].
Where a capture of ch1 / ch2 as they are now shows too little ( a slow bus, a burst ), a longer record is taken by
itself: the settings are put back, the commands offered carry its name=. take=no: never; take=2s: a record that long.
Returns: exit 2 when the signal has problems.

## step
st [src] [band=2]        the edges: rise, fall, overshoot, undershoot, ringing frequency and damping, settling time
                         ( within band % of the swing ), RC time constant where the edge fits one
A window that cuts an edge, so that a level is never at rest in it, gives a warning and no times: take a longer one.

## rail
ra [src] [nominal=] [tol=5] [thr=0.1V]
ra <a> [b] max=0.2V        the voltage between two points: a ground or feed drop
ra <rail> around=<line> [nominal=] [tol=5] [gap=] [pad=]      the rail while another line works
A supply: mean, ripple, dips and spikes with their moments ( further than thr from the middle ), start-up.
nominal and tol ( % ): judged PASS or FAIL ( exit 2 ). Example: ra ch1 nominal=3.3
Two points ( or one point against the ground clip, b left out ): mean, the worst millisecond, the highest sample of a-b;
max= judges the worst millisecond ( exit 2 over it; inconclusive where a step of the range is coarser than max ).
Capture while the current flows. Example: ra ch1 ch2 max=0.2V
around=: the bursts of the other line ( gap= the pause that ends one, pad= time before and after that belongs to it ):
the rail between them and how far it goes during them. Example: ra ch1 around=ch2 nominal=3.3

## jitter
ji [src] [hist=on]       periods and widths: mean, spread, cycle to cycle, drift; hist=on adds the histogram

## timing
tm [a] [b] [edges=rise,fall]
From each edge of a to the next edge of b: delays, overlap, dead time. Defaults ch1 ch2 ( d0 d1 without analog ).
edges: of a, of b. Example: tm d0 d1 edges=fall,rise

## phase
ph [a] [b]               two sines of one frequency: phase of b against a, and gain. Two switching lines ( the phases
                         of a regulator ): frequency, on time, shift, and the one that does not switch

## eye
ey [src] [baud=] [pic=on]  a serial line folded at its bit: how open the eye is, jitter of the edges, levels;
                         pic=on draws it

## quality
qa [src]                 a sine: SNR, THD, SINAD, SFDR, effective bits ( 5 periods at least, else it says so )

## levels
lv [src] [least=2]       the voltages the line dwells at ( those holding least % of the time ), the logic family they fit

## check
ck [src]                             the signal itself: logic family and levels, overshoot, noise, glitches, runts
                                     ( a DC level or a supply with ripple is named as such: ra judges it )
ck ua [src] [baud=] [fmt=]           every frame of a serial line and why one is bad
ck i2 scl= sda=                      the bus: levels, rise times, speed, missing ACK
ck sp clk= [mosi=] [miso=] [cs=] [mode=]
ck ca [src] [bitrate=]               CAN and CAN FD
Returns: numbers and findings, exit 2 on a fault. mark=on or say="..." draws the places on the screen of the person.
Example: ck i2 scl=d1 sda=d2 new=1

## find
fd [src] condition ... [limit=10] [level=] [name=|file=|new=1]
Where in a capture something happens. Conditions, any of them: high<t high>t low<t low>t pulse<t period<t period>t
gap>t slow>t v>V v<V runt rise fall edge. level: the volts that divide high from low ( found when absent ).
runt: a pulse that leaves a level, gets at least 40 % into the swing and comes back ( less is noise on a slow edge ).
Returns: a line a place with its time; exit 2 when places of a fault were found. Example: fd ch1 pulse<2us gap>1ms runt
Over a recording: rec=name [limit=30] [look=src [within=10ms]] - look: what that source did within= before and after
each place. mark=on or say= shows the places to the person.

## odd
od [src] [limit=5]       a periodic signal cut into cycles: those unlike the typical one, how much and where.
With rec= over a whole recording ( limit=20 ). mark=on or say= shows them.

## like
lk [src] from=<t> to=<t> [min=0.85] [limit=10]       places with the same shape as that piece
lk [src] ref=<kept capture> [min=] [limit=]          as that kept capture; min: correlation 0..1

## delay
dy [a=ch1] [b=ch2]       the time shift between two signals by correlation; b's swing against a's, rms of b-a

## tf
tf [src] [from=] [to=] [cols=64] [rows=12] [fmin=] [fmax=]      the spectrum over time: how frequencies change

## can
ca [src] [bitrate=] [dbitrate=] [sp=70] [id=7E8,0C9] [dbc=car.dbc] [list=on] [limit=40] [grep=] [since=] [until=] [errors=on]
CAN and CAN FD. src: RXD of a transceiver, CAN_H or CAN_L alone, or ch1-ch2 on both wires ( the best ). The bit rates,
classic and fast, and the polarity are found; bitrate= / dbitrate= set them ( sp=: the sample point, percent ).
Returns: rate, frames, faults ( CRC, stuffing, form, error frames, no acknowledge ), bus load, then a line per identifier:
frames, length, last data, what each byte does ( counter, range, constant ) and the pace; 29 bit J1939 ones by name. Ask for
the frames with list=on or a filter. dbc=: the signals of a .dbc database by name, last value and range. Diagnostic
identifiers are read by ob. Sample rate: 5 samples a bit or more. Example: ca ch1-ch2 dbc=car.dbc

## obd
ob [src] [bus=can|kl|j8|ln] [bitrate=] [baud=] [id=7E8,7E0] [list=on] [grep=] [since=] [until=] [limit=]
What the diagnostic messages of a car say, whatever carries them: CAN ( ISO 15765, long answers joined ), K-line, J1850,
LIN. The bus is found. src for CAN: ch1-ch2 on pins 6 and 14 of the OBD socket, K-line: pin 7, J1850: pin 2.
Returns: requests and answers with the time they took, FAULT CODES with what they are, live values ( rpm, temperatures,
voltages, trims ... ) with their range, VIN and identifications, refusals with the reason, requests without an answer.
A 29 bit network with no diagnostics is read as J1939: parameter groups by name with their values and fault codes ( DM1 ).
list=on: every message with its meaning. The instrument only listens: the scan tool asks. Example: ob ch1-ch2

## kline
kl [src] [baud=] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
The K-line of ISO 9141-2 and ISO 14230 ( KWP2000 ): 5 baud and fast init, key bytes, frames by their header with the
check sum, their meaning. The speed is found ( 10400 as a rule ). Sample rate: 100 kS/s or more. Example: kl ch1

## j1850
j8 [src] [mode=vpw|pwm] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
SAE J1850 ( GM and Chrysler VPW 10.4 kbit/s, Ford PWM 41.6 kbit/s on bus+ ): frames with their CRC, header, data and the
OBD meaning; many frames: a line per header. Sample rate: 500 kS/s for VPW, 2 MS/s for PWM. Example: j8 ch1

## sent
sj [src] [tick=3us] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
SENT ( SAE J2716 ) sensors: throttle, mass air flow, pressure. The tick ( 1..90 us ), the number of data nibbles, the pause
pulse and the kind of CRC are found. Returns: messages and bad CRCs, the status, both 12 bit signals with their range, the
messages of the slow channel. 10 samples a tick ( 4 MS/s for 3 us ), 2 ms of record or more. Example: sj ch1

## psi5
p5 [src] [baud=125k|189k] [bits=10] [check=parity|crc] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
PSI5 sensors ( airbag, pressure ) read as the voltage across a shunt in their supply wire ( 2..50 ohm, ch1-ch2 across it ).
Returns: each frame as a number, signed and hex, parity or CRC3 checked. Do not touch airbag wiring on a car: bench
modules only. Example: p5 ch1-ch2

## pwm
du [src] [low=on] [tol=2%] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
A signal coded in pulse width ( sensor outputs, control of actuators ): the states it went through - frequency, duty, how
many periods, when - with dropouts, missing and extra pulses. low=on: the duty of the low level; tol=: how much a period may
vary and still be the same state. For a switched coil or motor use vp. Example: du ch1

## flexray
fx [src] [baud=10m|5m|2.5m] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
FlexRay off BP - BM ( ch1-ch2 ): header CRC and frame CRC of channel A or B; a line per slot: frames, length, last data,
what moves. 80 MS/s or more. Example: fx ch1-ch2

## smbus
pm scl=<src> sda=<src> [chip=sbs|charger|pmbus|raw] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
SMBus and PMBus, over I2C: each register by name and value. The chip is told by the address: 0B smart battery ( voltage,
current, charge, cell voltages, status ), 09 charger, others PMBus regulators ( READ_VIN, VOUT, IOUT, temperature, STATUS_WORD
by its bits; LINEAR11 / LINEAR16 ). PEC is checked. Returns: the last value of each register and how often; NAKs.
Example: pm scl=ch1 sda=ch2

## usbpd
pd [src] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
USB Power Delivery on the CC wire ( A5 / B5 of USB-C ): offers of the supply in volts and amps, the request of the sink,
Accept, PS_RDY, resets, CRC, and the outcome. Catch the moment of plugging in: se trig=normal. 4 MS/s or more. Example: pd ch1

## cec
hd [src] [list=on] [limit=] [grep=] [since=] [until=] [errors=on]
HDMI CEC ( pin 13 ): who says what to whom, not acknowledged messages. 20 kS/s or more. Example: hd ch1

## onewire
ow [src] [limit=40]                    Dallas 1-Wire: reset, ROM command, data

## ir
ir [src] [limit=40]                    infrared remote NEC at the receiver's output ( RC5: r5 )

## ws2812
ws [src] [limit=20]                    WS2812 LED data: colours per LED. Needs 8 MS/s.

## dmx
dx [src] [ch=1,10,510-512] [limit=20]  DMX512: break, start code, channels; what changed between the packets, and the
                                       values of the channels of ch= , equal packets told once

## eth
et [src] [limit=20]                    10BASE-T Ethernet frames. Needs 40 MS/s.

## bits
bi [src] code=nrz|nrzi|man|man-thomas|diffman|pwm [baud=] [lsb=on] [level=] [limit=20]
A line of an unknown protocol as bits and bytes, by the coding given ( `pu` suggests one ).

## pulses
pu [src] [level=]        widths of high and low pulses in groups, the shortest and longest of the whole record with
                         their moments ( of the record memory too, after me ), the coding and speed they suggest

## modbus
mb [src] [baud=] [fmt=] [limit=40]         Modbus RTU frames: unit, function, request or response, registers of a
                                       response by the addresses of its request, a request nobody answered

## nmea
nm [src] [baud=] [limit=40]            GPS sentences, checksums verified

## lin
ln [src] [id=10,3C] [list=on] [limit=40] [grep=] [since=] [until=] [errors=on]
LIN: src is the 12 V bus or RXD of the transceiver. The speed is found from the sync byte, inverted lines too; both check
sums ( classic, enhanced ), the parity of the identifier, a header nobody answered. Returns: a line per identifier - frames,
last data, checksum kind, what moves, pace; diagnostic frames 3C / 3D are read by ob [src] bus=ln. Example: ln ch1

## crc
cc [src] [baud=] [fmt=]       which CRC the frames of a serial line carry
cc 01 03 00 00 84 0A          or of bytes given in hex, the checksum last

## verify
vf <rules file> [name=|file=|new=1]            judges a capture by the rules of a file: PASS or FAIL a line, exit 2
vf                                             prints the forms of the rules
With rec= every capture of a recording is judged. mark=on or say= shows the failures to the person.
{rules}

## swd
sd clk=<src> dio=<src> [turn=1..4] [limit=40]       ARM Serial Wire Debug: requests, ACK, data

## i2s
is clk=<src> ws=<src> data=<src> [fmt=i2s|left|right] [bits=] [limit=20]       digital audio: samples left and right

## dshot
ds [src] [limit=40]                    motor controller frames: throttle, telemetry request, CRC

## sbus
sb [src] [inv=on|off] [limit=40]       RC receiver SBUS frames: channels, flags

## crsf
cf [src] [baud=] [inv=on|off] [limit=40]        Crossfire / ELRS frames

## dht
dh [src] [type=11|22] [limit=40]       DHT11 / DHT22 sensor: humidity, temperature, checksum

## servo
sv [src] [limit=40]                    RC servo pulses or a PPM line: widths in us, missing ones, channels

## wiegand
wg d0=<src> d1=<src> [limit=40]        card reader frames: facility, card, parity

## ps2
ps clk=<src> data=<src> [limit=40]     PS/2 keyboard and mouse bytes

## mdio
md mdc=<src> mdio=<src> [limit=40]     Ethernet PHY management: register reads and writes

## detect
de [sources ...] [name=|file=|new=1]
Which bus runs on several lines ( SPI, I2S, USB, PS/2, SWD, MDIO, Wiegand, I2C ), on which pins, and the command that
reads it. sources: the lines to look at; without: every logic line and input. Names only what is beyond doubt, else the
pairs of a clock and its data. Then, for each source and ch1-ch2, the links proven by their check sums - CAN ( FD ),
FlexRay, LIN, SENT, J1850, USB PD, K-line, CEC - with speed and the command: de, or de ch1 for one line.
Example: de d0 d1 d2 d3

## midi
mi [src] [limit=40]                    MIDI at 31250 Bd: notes, controls, programs, pitch bend, clock

## jtag
jg tck=<src> tms=<src> tdi=<src> [tdo=] [limit=40]       every shift of IR and DR with its length, TDI and TDO in hex
                                                         ( first bit lowest ), test-logic reset

## usb
ub dp=<src> dm=<src> [limit=40]        USB low speed: tokens with address and endpoint, DATA0 / DATA1, handshakes, CRC.
                                       Needs 6 MS/s.

## rc5
r5 [src] [limit=40]                    infrared remote RC5 at the receiver's output: address, command, toggle

## parallel
pl clk=<src> [limit=40]                the word on the first eight sources other than the clock ( d0.., then the inputs ) at
                                       each rising edge of the clock, the first the lowest bit

## force @Dso150,Dso510,Dso5012h,DsoTc3,F1013d,Stm32F103,F2c23t,F2c53t,Stm32G4,Hantek2xx2,Zt703s
fo                       a capture now, whatever the trigger says. Returns: the capture.

## stop run @Dso150,Dso510,Dso5012h,F1013d,Stm32F103,F2c23t,F2c53t,Stm32G4,Hantek2xx2,Zt703s
x / r                    holds the captures of the instrument / goes on. Returns: the settings. Changes: the instrument.

## stop run held peek @DsoTc3
x / r                    holds the acquisition / goes on
pk                       the capture a stopped instrument holds on its screen. Changes: nothing.

## stream @Dso150,Dso510,Stm32F103,Stm32G4
sm <rate>|off            starts the continuous stream for every viewer and the recorder, or ends it
Returns: the rate running. Changes: the instrument streams until sm off. Example: sm 100k

## stream @F1013d
sm off                   ends a stream another viewer left running ( rc starts its own )

## monitor @Dso150,Dso510,Dso5012h,DsoTc3,F1013d,Stm32F103,F2c23t,F2c53t,Stm32G4,Hantek2xx2,Zt703s
mn <seconds>             tells for that long what changes on the instrument ( keys pressed by the person, another program,
                         battery ). Changes: nothing. Example: mn 30

## health @Dso510,Dso5012h,F1013d,F2c23t,F2c53t,Hantek2xx2,Zt703s
he                       battery and supply of the instrument ( F1013D: temperature too ). Changes: nothing.

## set @Stm32F103
mode=one|ch2|logic|both; src=ch1|ch2|d0..d7; acq=sample|avg|peak ( with logic lines: sample only )

## record @Stm32F103
rc <s> [rate=] [bits=8|12] [name=x]         12 bits to 400k values/s without loss, 8 bits to 700k, logic alone to
                                            6M instants/s; values over all inputs together
## sweep @Stm32F103
1 Hz to 36 MHz.

## center @Stm32F103
ce ch1|ch2 <volts>       only with the analog front end: the volts at the input that stand in the middle of its range.
                         Changes: the offset of that input.

## calibration @Stm32F103
cb                       microvolts per code of every range. Changes: nothing.

## restart @Stm32F103,Stm32G4,Dso150,F1013d
rs confirm=yes           restarts the firmware; the connection comes back after some seconds; unsaved settings are lost.

## firmware @Dso510,F1013d,F2c23t,F2c53t
fw <file> [confirm=yes]            a new firmware from a .bin over the link; then the instrument restarts.
Without confirm=yes: the image is checked as the web page checks it, and what would happen and what can go wrong is told;
nothing is sent. With confirm=yes: it is sent with its CRC and the share sent is printed.
The file: DSO-510 APP_DSO-510_*.bin ; 1013D fnirsi_1013d.bin ; 2C23T F2C23T-*.bin of this hardware ; 2C53T firmware.bin .
A chat from outside names a file inside captures/. Changes: the firmware of the instrument. Only when the person asks for it.
Example: fw captures/firmware.bin        then, the person agreeing: fw captures/firmware.bin confirm=yes

## firmware @Stm32F103,Stm32G4
fw <file> [serial=SN] [confirm=yes]            a new firmware ( bluepill.bin, g431.bin, g474.bin ) over the USB of the
                                              computer of the instrument: the running board is asked into its boot
                                              loader, the image written to its flash and read back, the board starts it.
fw <file> board=f103|g431|g474 [serial=SN] [confirm=yes]            the same for a board that waits in its boot loader,
                                              where no instrument is at a gateway.
Without confirm=yes: the image is checked as the web page checks it, the USB is looked at, and what would happen and what
can go wrong is told; nothing is written. serial=: which boot loader, where several wait, or where a G474 boot loader
waits that this command did not ask for ( every STM32 has the same ids ).
A chat from outside names a file inside captures/. Changes: the flash of the board. Only when the person asks for it.
Example: fw captures/g431.bin            then, the person agreeing: fw captures/g431.bin confirm=yes

## frontend @Stm32F103
fe                                 whether the analog front end is marked as fitted. Changes: nothing.
fe on|off                          what a change of the mark would do and what can go wrong; nothing is written
fe on|off confirm=yes              writes the mark, with the calibration as it is, to the flash of the instrument
on: voltages, ranges and offset are those of the front end. off: PA1 and PA3 are the inputs themselves, 0 .. 3.3 V.
Changes: the flash of the instrument. Only when the person says what is fitted.

## inputs @Stm32G4
ip <pins|all|none> [d=0-7|d0,d3|all|off]
Which pins are sampled, any set: ip a1,a3,b0 ; ip a0-a3 ; ip none d=all. d=: the logic lines.
The same in se: se mode=a1,a3 . Fewer inputs: each is sampled faster. Changes: the instrument.

## gain @Stm32G4
gn <pin> x1|x2|x4|x8|x16|x32|x64        the amplifier of a pin that has one ( also se range1= range2= ).
Changes: that input. Example: gn a1 x8

## probe @Stm32G4
pb <pin> <factor>        the switch of the probe on a pin, kept on this computer; volts are told at the tip.
                         Example: pb a1 10    ( `pb NAME spec=` measures a test point of a board )

## overclock @Stm32G4
oc rated|core208|core240|converters            the clocks of the chip; a rate= above the rated one raises them by itself.
Changes: the instrument, outside its data sheet beyond rated.

## join @Stm32G4
jn a1+b13 [a3+b14 ...] | off [confirm=yes]     wires the person fitted between pins, so converters share a signal and
                                    sample it faster; kept in the instrument. Changes: the flash of the instrument.
                                    Without confirm=yes it only says what it would do.

## table @Stm32G4
tl <file> [unit=v|code]       one period of an arbitrary waveform: numbers ( DAC codes 0..4095, or volts with unit=v ),
                              then se wave=table gen=1k. How many points it takes: the list of this instrument ( h ).

## calibration @Stm32G4
cb                            the calibration of the converters. Changes: nothing.
bs <file>                     keeps it as text
bl <file> [confirm=yes]       writes it into the flash of the instrument. Changes: the calibration. Without
                              confirm=yes it only says what it would do.

## boot @Stm32G4
bo confirm=yes           restarts into the USB bootloader ( DFU ) for new firmware: the instrument is gone from the
                         program until it is flashed or reset by hand. Only when the person asks for it.

## set @Stm32G4
mode=<pins> ( as inputs ); src= a pin, d0..d15, ch1 | ch2 ( the first, the second input on ); gen= duty= with
wave=square on the square pin; wave=sine|triangle|saw|square|noise|dc|table|off with gen= ampl= offset= on the analog
generator ( up to 7 MHz ); the pins are in the list of this instrument ( h ). On the analog generator duty= shapes
square and triangle only; given for another wave it is kept for those and a NOTE says so.

## auto @Stm32G4
a [pin | pin,pin | both | ch1 | ch2 | d0..]

## record @Stm32G4
rc <s> [rate=] [bits=8|12] [name=x]         values over all inputs together; the limits are in the list of this
                                            instrument ( h )
## sweep @Stm32G4
sw from=100 to=100k [points=10] [in=a1] [out=a3] [gen=sine|square]       in, out: pin names; sine to 7 MHz,
                                                                         square to 100 MHz

## set @Dso150
trig=free|auto|normal|single ( free: no trigger at all ); edge=rise|fall|both; ampl=3.3V|0.1V ( the test signal );
coupling1=gnd|dc|ac; mode=one|logic; src=ch1|d0

## range @Dso150
rg [0..11]               the input range by its number ( 0 grounds the input ); without one: all of them listed.
Changes: the input range.

## threshold @Dso150
th [d0] <volts>          where the logic line d0 ( ch1 ) is high. Changes: the threshold.

## zero @Dso150
zr | zc [confirm=yes]    zero calibration with the input shorted to ground ( ask the person to short it ); written to flash
zl [confirm=yes]         the factory zeros
Changes: the calibration of the instrument. Without confirm=yes nothing is written: it says what it would do.

## record @Dso150
rc <s> [rate=] [bits=8|12] [name=x]         rate 50k without rate=; 12 bits to 60k values/s on a serial port, 8 bits
                                            above; logic alone 8 instants a byte
## response @Dso150
ro [from=100] [to=100k] [points=10] [ampl=3.3|0.1] [save=name] [reference=name]
As sw, with the test signal of the instrument ( to 1 MHz ); reference: compares with a sweep kept before by save=.
Returns: a line a point, and the difference from the reference. Changes: the generator; settings are restored after it.

## sweep @Dso150
Up to 1 MHz, one input: the swing at the input against the amplitude of the generator. Settings are restored after it.

## calibration @Dso150
cb                                 uV per code and zero codes of every range, the gain. Changes: nothing.
bz [confirm=yes]                   input shorted: measures the zeros of all ranges, writes them to the flash
bv [volts=5] [confirm=yes]         a known DC voltage on the input: corrects the gain and writes it
bg <0.5..2> | br [confirm=yes]     writes that gain | the factory values
bk <name> | bt <name> [confirm=yes]   to / from captures/<name>.cal ( bt writes the flash )
Without confirm=yes nothing is written: it says what it would do. Add it only after the person agrees.

## key @Dso150
kp VDiv|SecDiv|Trigger|Ok|Knob|TurnLeft|TurnRight [long]       presses a key of the instrument. Changes: as the key does.

## set @Dso510
acq=sample|avg|off|low|medium|high ( avg and low..high: smoothing ); one analog input ch1; d0 = ch1 through a threshold.
duty= of the generator shapes the square only; given for another wave it is kept for the square and a NOTE says so.

## auto @Dso510
a                        the instrument's own Auto key, then a capture

## sweep @Dso510
1 Hz .. 50 kHz, sine; one input. The generator is put back after it; time base, trigger and range stay changed.

## record @Dso510
rc <s> [rate=] [name=x]           rate 1k..500k, 100k without rate=

## vertical channel @Dso510,Dso5012h
vt [vdiv=100mV] [coupling=dc|ac] [probe=1|10] [pos=] [smoothing=]              also: ch ch1 ...
vdiv: volts a division at the probe tip. pos: DSO-510 -4..4 divisions, DSO5012H -10..10 divisions.
smoothing=off|low|medium|high: DSO-510 only. Returns: the settings. Changes: the input and the instrument's screen.

## vertical channel @DsoTc3
vt [vdiv=10mV..10V] [probe=1|10] [coupling=ac|dc] [position=-99..99]           also: ch ch1 ...
vdiv: at probe x1; position: of the trace on the screen, its units. Changes: the input.

## horizontal timebase @Dso510
hz [tdiv=50ns..50ms] [column=0..299]             also: tb div= . column: of the screen where the trigger stands

## horizontal timebase @Dso5012h
hz [tdiv=1ms] [position=0] [ratelimit=0..13]            also: tb div= . tdiv in 1-2-5 steps; position: time of the
                                                        centre from the trigger; ratelimit: rate at most 125M >> limit
hz len <samples> | hz pre <%>    the window of the captures alone, kept on this computer, the instrument is not moved:
                                 len samples of its memory ( 0: what the screen shows ), pre: per cent of them before
                                 the trigger

## horizontal timebase @DsoTc3
hz [tdiv=1us..10s]             also: tb div= . 1-2-5 steps; 100 ms and slower is the roll mode

## trigger @DsoTc3
tg [mode=auto|normal|single] [edge=rise|fall] [level=-99..99] [running=on|off]
level: in units of the screen ( in volts: se level= ). Changes: the trigger.

## logic @Dso510,Dso5012h,DsoTc3
lc [inputs=analog|mixed|logic] [threshold=1.6V|mid]        d0 = ch1 through a threshold: what is taken, and where high
lc follow        DSO5012H: the threshold of the line beside the input follows the middle of each capture again

## threshold @Dso510,Dso5012h,DsoTc3
th d0 <volts|mid>              the same threshold, as other instruments take it

## table @Dso510
tl <file>                custom generator wave: 256 values 0..255 in a text file, then se wave=custom gen=1k

## measure @Dso510
ms [count]               the measurements the instrument makes itself. Changes: nothing.

## autoset zero autozero @Dso510
as                       the Auto key of the instrument
zr [confirm=yes]         zero of all ranges, 1-2 minutes; the person shorts the probe first. Writes into the instrument:
                         without confirm=yes it only says what it would do.

## settings @Dso510,F1013d,F2c53t
ss | rt [confirm=yes]    keeps the present settings in the instrument / restores the factory ones. Without
                         confirm=yes nothing is written: it says what it would do. Add it only after the person agrees.

## drive @Dso510
dv                       captures on the instrument's own drive
dw                       the instrument saves the present one
dg <n> [name]            copies it to captures/
dd <n> [confirm=yes]     deletes it on the instrument; without confirm=yes it only says so

## panel @Dso510
pn [slot1=] [slot2=] [slot3=] [autooff=never|5|10|30] [brightness=0..100] [view=trace|spectrum]
The instrument's own screen. slot: the measurement shown in that place ( a wrong name lists them ); autooff: minutes.

## key @Dso510
kp Power|Run|Up|Down|Mode|Auto|WheelRight|WheelPress|WheelLeft [long]       presses a key of the instrument
( kp Power switches it off: confirm=yes )

## beep @Dso510,F2c23t,F2c53t
be [ms]                  sounds the buzzer ( 10..2000 ms ): to find the instrument or call the person

## poweroff @Dso510,F2c23t,F2c53t
po confirm=yes           switches the instrument off; only the person can switch it on again

## network @Dso510
ne                       the state of the network module. Changes: nothing.

## set @Dso5012h
trig=auto|normal|single; edge=rise|fall|both; one analog input ch1; d0 = ch1 through a threshold; no generator

## auto @Dso5012h,DsoTc3
a [ch1|d0]               range, time base and level for the signal, then a capture

## single @Dso5012h,DsoTc3,F2c23t
sn [wait=10] [name=x]         arms one shot and waits for it; the instrument stays stopped ( r goes on ).
DSOTC3: not in the roll mode, span below 2.4 s.

## mem @Dso5012h
me [from=] [count=] [peak=1..4096] [name=x]      the memory of a stopped instrument ( x or sn first ): all of it,
or from: a time like -2ms or a sample number; count: samples; peak: one min-max pair of every that many.
Returns: the capture. Changes: nothing.

## record @Dso5012h
rc <s> [rate=] [name=x]         one gapless record from the memory of 131072 samples ( no stream ): up to 8.6 s at the
                                lowest rate. Settings are restored after it.

## settings @Dso5012h
rt [confirm=yes]         factory settings; the calibration stays. Without confirm=yes it only says what it would do.

## panel @Dso5012h
pn [brightness=0..100] [measurements=on|off]         the instrument's own screen

## log @Dso5012h,DsoTc3
lg <seconds> [every=1s] [name=log] [rows=20] [csv=file]     long record on this computer: lowest, mean, highest of every
                                                           interval ( every >= 0.1 s ), for hours; not for logic lines
lw [name] [rows=20]                                         a kept one. Changes: nothing.

## captures @Dso5012h,DsoTc3
cv <name> [n=]           every capture of a kept file; n= makes that one `last`

## calibration @Dso5012h
cb                       the tables of the ranges ( read only )

## set @DsoTc3
one analog input ch1; d0 = ch1 through a threshold; pre is fixed at 50 %; generator: gen=1..100k ( it can not be off:
wave=dc ampl=10mV instead ), wave=sine|square|pulse|triangle|ramp|dc, ampl=10mV..3.3V

## record @DsoTc3
rc <s> [rate=] [name=x]         the roll of the instrument, up to 250 values/s: rate picks the time base

## sweep @DsoTc3
1 Hz .. 100 kHz sine, one input: the swing at the input against ampl=, no phase. Everything is put back after it.

## key @DsoTc3
kp back|select|up|down|plus|minus|hold       a button of the instrument ( hold: the settings screen )

## frames @DsoTc3
fr [n=10] [name=frames] [wait=3]         n captures ( 1..10000; also: fr 20 ) one after another, a line each, all
                                         kept in one file
## tester @DsoTc3
te [stray=a,b,c,d,e,f] [scale=]          calibration of the component tester ( stray capacitances in pF, scale ), until
                                         power off

## set @F1013d
acq=sample|avg|boxcar|cic2|cic3|peak; probe=1|10|20|50|100|1000; generator: square only, gen=0.024..25M or off;
logic lines d0 = ch1, d1 = ch2 by their thresholds

## autoset @F1013d,F2c23t,Hantek2xx2,Zt703s
as                       the instrument's own automatic setup ( `a` is the computer's )
Changes: ranges, time base, trigger of the instrument.

## channel vertical @F1013d
ch ch1|ch2 [on=on|off] [mode=analog|logic|1v8|3v3|5v] [vdiv=] [probe=x0.5|x1|x10|x20|x50|x100|x1000]
        [coupling=dc|ac] [invert=on|off] [offset=-200..200]
mode: the input as volts, or as a logic line with that threshold. offset: codes, 25 a division.

## horizontal timebase @F1013d
hz [tdiv=] [divider=0..1048575] [filter=off|boxcar|cic2|cic3|peak] [fir=on|off]             also: tb div=
tdiv: a time base ( a wrong one lists them ); divider: the rate divider by itself; filter: how samples are made of the
faster converter; fir: the correcting filter.

## trigger @F1013d
tg [src=ch1|ch2|ext] [edge=rise|fall] [level=volts] [code=0..255] [mode=auto|single|normal] [samples=80..16382]
        [pre=samples] [kind=edge|pulse|nth|timeout] [longer=on|off] [time=] [count=] [idle=samples] [holdoff=]
        [running=on|off]
level in volts, or code raw. kind pulse: a pulse longer or shorter ( longer= ) than time= ( or count= samples ); nth:
the count-th edge after idle= quiet samples; timeout: no edge for count samples. holdoff: seconds.

## held peek @F1013d
pk [wait=1] [name=x]     the capture the screen of the instrument shows nothing is armed, RUN goes on

## segments @F1013d
gs [count=10] [slot=5..12] [circular=on] [holdoff=] [wait=3]           captures one after another in the instrument's
memory, their trigger times listed; slot: size of one as a power of two; circular: keeps the last ones.

## segment @F1013d
gm <n> [name=x]          one of them ( or one position of an average )

## average @F1013d
av <records 1..65536> [positions=1] [wait=5] [name=x]          the sum of that many captures, made in the instrument

## counter @F1013d
co [n=1] [src=trigger|ch1|ch2|ext] [gate=10ms|100ms|1s|off] [level=code] [hyst=code]          hardware frequency counter

## drive @F1013d
dv [pictures|waveforms]                    files on the card ( pictures without the word )
dg <n> [name] [pictures|waveforms]         copies one to captures/
dd <n> [pictures|waveforms] [confirm=yes]  deletes it; without confirm=yes it only says so
dw / dp                                    the instrument saves its waveform / its screen on the card

## screenshot shot @F1013d
sc [name] [file=path]              the screen of the instrument as captures/<name>.png

## report @F1013d
rp [name]                the diagnostics report, printed, or kept in captures/<name>.txt

## clock @F1013d
kk [yyyy-mm-dd hh:mm]         sets the clock of the instrument; without a time: that of this computer

## panel @F1013d
pn [brightness=0..100] [grid=0..100]        ( bright= too ) brightness of the screen and of its grid, per cent

## record @F1013d
rc <s> [rate=] [name=x]         0.001..3600 s over the USB serial port, about 500 KB/s; it can not join a running stream

## set @F2c23t
two inputs, probe=1|10; trig=auto|normal|single|free; d0 = ch1, d1 = ch2 by their thresholds; generator to 2 MHz

## record @F2c23t
rc <s> [rate=] [name=x]         the slow roll of the instrument, up to about 500 values/s

## zero autozero @F2c23t
zr [confirm=yes]         zero of the inputs, a minute or more: the person shorts both probes first. Writes the
                         instrument: without confirm=yes it only says what it would do.

## view @F2c23t,F2c53t,Zt703s,Hantek2xx2
vw [scope|meter|gen] [parallel=on|off]        what the instrument shows ( F2C53T also settings; parallel= ZT-703S only:
all three run together ). Changes: the mode of the instrument; the scope stops while the meter or generator has it.

## threshold @F2c23t
th d0|d1 <volts>              where an input becomes a logic line, -32..32 V ( ch threshold= )

## timebase horizontal @F2c23t
tb [tdiv=1ms] [pos=-120..120] [display=yt|roll|xy]           also: hz div=

## channel vertical @F2c23t
ch ch1|ch2 [on=on|off] [vdiv=] [probe=1|10] [coupling=dc|ac] [offset=-100..100] [logic=on|off] [threshold=]
offset: a zero trim of the input. Changes: that input.

## gen @F2c23t
ge [Hz|on|off] [wave=] [duty=1..100] [ampl=] [sweep=off|lin|log] [from=] [to=] [ms=100..9999]
    [fm=on|off] [fmsrc=sine|triangle|square] [fmhz=1..10]
wave: sine square saw halfwave fullwave posstep revstep exprise expfall dc multiaudio sinker lorentz triangle noise
custom. sweep with from, to and ms of one pass; fm: frequency modulation. Changes: the generator output.
duty: shapes square, triangle and sinker only; given for another wave it is kept for those and a NOTE says so.

## table @F2c23t,F2c53t
tl <file>                custom generator wave: 256 values 0..255 in a text file, then se wave=custom gen=1k

## wavefile @F2c23t
wf <name.csv> drive=path           puts a waveform on the drive for wave=custom: 1..2048 numbers 0..255, a name of 8
                                   characters at most, 8 files at most

## meter @F2c23t
mt [function] [n=1..1000] [hold=on|off] [rel=on|off]         a reading of the multimeter, or n of them
      function: auto dcv acv ohm diode cap live cont degc degf aca dca acma dcma
ml <seconds> [function] [save=name]              every reading with its time, statistics; kept in captures/meter/ ( name= )
mo <name> [list=on]                              a kept log; list: every reading
Changes: the instrument goes to the multimeter: the scope stops until vw scope.

## panel @F2c23t
pn [mode=meter|scope|generator] [brightness=0..4] [beep=0..4] [autooff=never|10|20|30] [startup=menu|meter|scope|generator]
( bright= and sleep= too; autooff in minutes )

## key @F2c23t
kp move|f2|f3|f4|auto|menu|left|right|up|down|ok|ch1|ch2|save [long] [n=1..100]       presses a key, n times

## screenshot shot @F2c23t
sc [drive=path]             the screen, saved on the drive of the instrument; drive= ( its drive letter here ) copies it

## drive @F2c23t
dv | dw | dg <n> [name] | dd <n> [confirm=yes]      captures on the instrument's own drive; dd deletes one: without
                                      confirm=yes it only says so

## settings @F2c23t
ss [confirm=yes]         keeps the settings in the instrument ( there is no reset from a computer ); without
                         confirm=yes it only says so

## update @F2c23t
up                       the state of a firmware update. Changes: nothing.

## set @F2c53t
two inputs; acq=sample|peak|avg ( stock FPGA: sample ); d0 = ch1, d1 = ch2 by their thresholds. duty= of the generator
shapes square and pulse only; given for another wave it is kept for those and a NOTE says so.

## auto @F2c53t
a [ch1|ch2|both|d0|d1]        range, time base and level for what is on the input, then a capture

## vertical channel @F2c53t
vt <1|2|ch1|ch2> [on=on|off] [range=0..9 | vdiv=500mV] [coupling=dc|ac] [probe=1|10] [input=analog|logic]
also: ch ... . Changes: that input.

## timebase horizontal @F2c53t
tb [0..20] [column=]          the time base by its code; without: they are listed with their rates. column: of the screen
                              where the trigger is ( 160 middle; -57184..1008; stock FPGA only moves the picture )

## calibration @F2c53t
cb                       volts per code of every range, as the instrument told them. Changes: nothing.

## zero autozero @F2c53t
zr [confirm=yes]         zero of every range, a few seconds: the person first shorts both probes, each tip to its own
                         ground clip. Kept in the instrument, which tells it with each capture; before it 0 V is taken at
                         code 128, and DC levels may be far off. Writes the instrument: without confirm=yes it only says
                         what it would do.

## threshold @F2c53t
th d0|d1 <volts|mid>          where the computer cuts a logic line ( or: th d0=1.4V d1=auto )

## sweep @F2c53t
The generator's range; to= defaults to its highest.

## meter @F2c53t
mt [mode] [view=big|graph|stats|fuse|limits] [hold=on|off] [rel=on|off] [save=name]         one reading
      mode ( also mode= ): dcv acv dcma dca acma aca res cont diode cap temp
mt auto                                          the meter chooses its function
ml <seconds> [every=1] [mode=] [save=name]             min, mean, max of every interval ( name= too )
mo <name>                                        a kept recording or reading
Changes: the instrument goes to the multimeter.

## panel @F2c53t
pn [screen=scope|meter|generator|settings] [view=time|spectrum|split|waterfall|xy] [active=1|2] [math=on|off]
      [mathop=add|subtract|multiply|invertch1|invertch2] [persist=on|off] [bars=always|auto|off]
      [theme=darkblue|classicgreen|highcontrast|nightred] [autooff=never|5|10|15|30|60] [startup=scope|meter]
      [brightness=0..100]
The instrument's own screen; without keys it is told. Changes: what the screen shows.

## light @F2c53t
lt <0..100>              the backlight of the screen, per cent

## key @F2c53t
kp CH1|CH2|Move|Select|Trigger|Prm|Auto|Save|Menu|Up|Down|Left|Right|Ok ...      presses those keys in turn ( power is
                                                                                refused )
## set @Hantek2xx2
two inputs; acq=sample only; d0 = ch1, d1 = ch2 by their thresholds

## channel vertical @Hantek2xx2
ch ch1|ch2 [on|off] [vdiv=1V] [probe=1|10|100|1000] [pos=-4..4] [coupling=dc|ac|gnd] [bw=on|off]
pos: divisions from the middle; bw=on: bandwidth limit. Also: vt ... . Changes: that input.

## timebase horizontal @Hantek2xx2
tb [div=1ms] [pos=-9..9] [view=yt|roll|xy|fft] [limit=off|grade100|grade80|grade40] [interleave=on|off]
also: hz tdiv= . div 5ns..500s in 1-2-5 steps; pos: divisions; limit: sample rate limit

## trigger @Hantek2xx2
tg [mode=auto|normal|single] [src=ch1|ch2] [edge=rise|fall|either] [level=V] [code=-100..100]

## threshold @Hantek2xx2,Zt703s
th d0|d1 <volts|mid>           where CH1 ( d0 ), CH2 ( d1 ) become logic lines
th d0|d1 line off|on|only      Hantek 2xx2: the input as volts, as volts and a logic line, or as the line alone
th d0|d1 use off|only|beside   ZT703S: the line none, in place of the analog input, or beside it

## spectrum @Hantek2xx2
fs [log=on|off] [window=rectangular|hann|flattop] [avg=off|of4|of16|of64|maxhold] [ref=-160..120] [db=10|5|2]
The spectrum on the instrument's screen ( shown with timebase view=fft ): log frequency axis, reference dBV, dB a division.

## gen @Hantek2xx2
ge [on|off] [hz=] [wave=sine|square|triangle|saw|ramp|trapezoid|custom] [duty=%] [sym=%] [rise=%] [high=%] [fall=%]
    [ampl=Vpp] [offset=V] [screen=on|off] [forced=on|off]
duty: of the square wave only ( the ramp is shaped by sym, the trapezoid by rise, high, fall ), given for another
wave it is kept for the square and a NOTE says so; sym, rise, high, fall: the shape, 0..100 %;
screen: the generator screen; forced: take a C model for a D one.
Changes: the generator output.

## table @Hantek2xx2
tl <file>                the custom wave: one period of numbers 0..255 ( stretched to 512 points ), then
                         se wave=custom gen=1k

## meter @Hantek2xx2
mt [vdc|vac|mvdc|res|cont|diode|cap|adc|aac|madc|maac|on|off] [hold=on|off] [rel=on|off] [n=1]        settings, readings
ml <seconds> [csv=file]             every reading of that time ( or: lg )
Changes: the multimeter stops the scope; `mt off` goes back to it.

## log @Hantek2xx2,Zt703s
lg <seconds> [csv=file]             the same as ml: every meter reading of that time

## resetstats @Hantek2xx2,Zt703s
zs                       the minimum, maximum, average the meter of the instrument keeps start anew

## screenshot shot @Hantek2xx2
sc [name] [file=path]               the screen as captures/<name>.png

## key @Hantek2xx2
kp f1|f2|f3|f4|menu|awg|dmm|scope|enter|up|down|left|right|multi|auto|trig|runstop|time|channel [ms=100]
ms: how long it is held, 0..10000.

## panel @Hantek2xx2
pn [brightness=1..10] [sound=on|off] [persist=off|seconds1|seconds5|infinite] [cursors=off|time|voltage|both]
      [xa=-150..149] [xb=] [ya=-99..100] [yb=] [remote=on|off]
xa xb: time cursors, columns; ya yb: voltage cursors, pixels; remote=off: the screen, dark while watched, is back.

## zero @Hantek2xx2
zr                       the measured zeros. Changes: nothing.
zc [confirm=yes]         zero calibration, both inputs at 0 V ( ask the person ), kept in the instrument
zl [confirm=yes]         removes it
Without confirm=yes zc and zl only say what they would do.

## settings reset @Hantek2xx2
rt [confirm=yes]         all settings of the instrument as at the first start; without confirm=yes it only says so

## diag @Hantek2xx2
di                       counters of the firmware. Changes: nothing.

## set @Zt703s
two inputs; d0 = ch1, d1 = ch2 by their thresholds; generator: waves and levels by the model ( the set keys tell them )

## channel vertical @Zt703s
ch ch1|ch2 [on|off] [vdiv=1V] [pos=0..160] [coupling=dc|ac] [probe=1..10000] [probediv=1..10000]
probe / probediv: the factor of the probe as a fraction; pos: on the screen. Also: vertical ... . Changes: that input.

## timebase horizontal @Zt703s
tb [div=] [len=64k|128k|256k|512k] [roll=on|off] [long=on|off] [interleave=on|off]           also: hz tdiv=
len: samples of the record; long: the long memory; interleave: both converters on one input.

## trigger @Zt703s
tg [mode=auto|normal|single] [src=ch1|ch2] [edge=rise|fall] [level=V] [code=-128..127] [pos=0..100] [reject=on|off]
        [type=edge|width|runt|transition|video] [cond=any|less|greater|inside|outside] [level2=V] [code2=]
        [min=time] [max=time] [video=pal|ntsc] [event=anyfield|field1|field2|anyline|line] [line=1..625]
pos: the trigger in the record, per cent; reject: noise rejection; width, runt, transition: with cond, min, max ( and
level2 for runt and transition ); video: standard, event, line.

## window @Zt703s
wn [first=0] [max=0] [wait=3] [name=x]          a capture of a part of the record: from sample first, max samples
                                                ( 0: all )

## meter @Zt703s
mt [vdc|vac|res|cont|diode|cap|adc|aac|mvdc|mvac|madc|maac|temp|loop] [auto=on|off] [range=0..31] [hold=on|off]
      [rel=on|off] [tc=B|E|J|K|N|R|S|T] [junction=manual|startup|live] [jt=25] [unit=c|f] [n=1]     settings, readings
ml <seconds> [csv=file]                         every reading of that time ( or: lg )
tc: thermocouple type; junction: the cold junction from jt= degrees C or from the chip.

## counter @Zt703s
co [seconds=1.2]         the hardware frequency counter

## gen @Zt703s
ge [on|off] [hz=] [wave=sine|square|triangle|halfsine|positivesine|saw|custom] [duty=0..100] [ampl=Vpp] [offset=V]
    [level=dedicated|low|high|custom] [codes=min..max] [dac=1000..2600] [drive=factory|pwm] [restore=on|off] [rate=]
    [sweep=continuous|linear|log|burst] [dir=up|down|updown] [from=Hz] [to=Hz] [time=s] [cycles=0..255] [idle=0..255]
Some models make only square. duty: of the square wave only, given for another wave it is kept for the square and a
NOTE says so; level: which output levels; codes: DAC codes 0..4095 of a custom level; dac: full scale
of the DAC in mV; restore: the generator comes back on after power on; rate: points a second of the custom wave;
sweep, dir, from, to ( nearest of its list ), time of a pass, cycles of a burst, idle between.
Returns: the generator and whether its output runs. Changes: the generator output.

## table @Zt703s
tl <file> [volts=on]         the custom wave, one period: DAC codes 0..4095, or volts with volts=on; then
                             se wave=custom gen=1k

## screenshot shot @Zt703s
sc [name] [file=path]              the screen as captures/<name>.bmp

## key @Zt703s
kp f1|f2|f3|f4|menu|up|down|left|right|mode|hold|auto|rel [ms=100]      presses a key, held 30..10000 ms

## panel @Zt703s
pn [brightness=10..100] [off=never|30s|1|2|5|10|30] [idle=dark|5|10|15|20|25] [autooff=never|15|30|60]
      [wake=keys|meter|scope|both]
off: backlight off after ( minutes ); idle: brightness when idle; autooff ( or poweroff= ): power off, minutes.

## zero @Zt703s
zr software|hardware [confirm=yes]     zeroes the scope with both inputs shorted ( ask the person ), kept in the
                                       instrument; without confirm=yes it only says what it would do
zx                                     stops it

## drive @Zt703s
dv | dw | dg <name> [file] | dd <name> [confirm=yes]      captures on the instrument's own drive; dd deletes one:
                                            without confirm=yes it only says so

## crash @Zt703s
cr                       the fault an earlier run of the firmware ended in. Changes: nothing.


## set @Vds3102
two inputs, src=ext: the trigger input; acq=sample|avg|peak ( avg: the computer's mean of captures ); no logic lines,
no generator but the square wave of ge, no stream. level=mid is the instrument's own ( not with src=ext or a video trigger; the noise reject stays
as it is ). len= is not taken: a capture is the screen; the record memory: tb depth=

## autoset @Vds3102
as                       the instrument's own automatic setup ( a is the computer's ), waited for until it is done.
                         Returns: the settings; an error when it found no signal ( the defaults are set then ) or did
                         not run. Changes: inputs, time base, trigger.

## force @Vds3102
fo                       a capture now, whatever the trigger says

## run stop @Vds3102
r | x                    captures go on / hold the present one. Returns: a line. A held capture keeps the
                         settings it was taken with: what is set afterwards shows in the next one, after r. u does not
                         take run and stop back.
sn [wait=10] [name=x]    one shot: armed, waited for, held; the trigger mode is then as before, r goes on. No event in
                         time: an error, the captures go on as before.

## channel vertical @Vds3102
ch ch1|ch2|both|ch1 ch2 [on|off] [range=V|vdiv=V] [coupling=dc|ac|gnd] [zero=div|V] [invert=on|off] [bw=on|off]
        [probe=1|10|100|1000] [volts=lo..hi] [rail=V]
volts=lo..hi: a signal of these volts is what comes ( volts=0..15V ): the program chooses range and zero; rail=V: the
same for a supply of V volts ( 0 .. 1.25 V ).
also: vt ... . ch alone: both inputs as they are. range: the full height, 10 divisions; zero: where 0 V stands above the middle, zero=2div or
zero=-1.5V; on the coarse ranges the instrument reaches only some 11 to 12 divisions: it takes that and the command says
so. A trigger level of this input stays at its voltage ( where that goes off the screen, it says where the level is
now ). bw=on: the 20 MHz limit; no setting: its state. Changes: that input, the codes of its trigger level.

## timebase horizontal @Vds3102
tb [div=1ms|span=20ms] [pre=%|delay=s] [acq=sample|avg|peak] [averages=4|16|64|128] [depth=1k|10k|100k|1M|10M]
        [envelope=on|off] [hires=on|off]
also: hz tdiv= . div: of the 20 divisions of the screen, span: all 20; pre: the trigger's place, under 0 or over 100 it is off
the screen; delay: from the trigger to the middle of the screen; depth: the record memory; envelope: records that come
faster than the link takes them are folded into a min/max envelope ( on after a start of the instrument, not stored );
hires: finer values of the same record, taken from 4 readings or more a screen column ( a deep record; not with
acq=peak or FFT sampling ). Changes: the time base.

## trigger @Vds3102
tg [mode=auto|normal|single] [src=ch1|ch2|ext] [kind=edge|video|slope|pulse|runt|window|dropout] [alternate=on|off]
        [edge=rise|fall] [level=V|mid] [code=-125..125] [hyst=1..60|0.2V|noise=auto] [holdoff=s] [tolerance=1..50] [try=4s]
try=: then counts the shots that fire within that time, mode as before. The numbers of the kind may go in the same line ( tg kind=dropout stuck=low time=10ms ). Under mode=normal or single
the answer warns when the last capture says this trigger cannot fire ( level outside the signal, hyst larger than it ).
kind= of the FPGA or mode=auto switches a runt, window or dropout trigger off.
code: the level as codes above the middle ( 25 a division; the external input has no volts ); hyst: the noise reject in
codes; noise=auto: an eighth of the signal's swing, 4..14; alternate: the inputs in turn, src= picks whose kind, level,
holdoff and numbers are meant; tolerance: per cent of a time taken as equal to it; level=mid: the instrument puts the
level in the middle of the signal ( not with src=ext or kind=video; while alternate it does so for both inputs ).
runt, window and dropout are qualified by the instrument's software on ch1 or ch2 ( not alternate, not ext ) and wait
as in normal mode: no event, no capture ( fo takes one anyway ). level= moves their thresholds together, edge= is the
polarity of runt. Their numbers: ru, bd, do. Changes: the trigger.

## pulse slope @Vds3102
pw [polarity=pos|neg] [when=longer|equal|shorter] [width=1us] [level=V] [src=ch1|ch2]
      the numbers of the pulse trigger ( tg kind=pulse uses them ); width: 10ns..10s
sl [polarity=rise|fall] [when=longer|equal|shorter] [time=1us] [upper=V] [lower=V] [uppercode=-125..125]
      [lowercode=-125..125] [src=ch1|ch2]
      the numbers of the slope trigger ( kind=slope ): the time from one threshold to the other; uppercode=, lowercode=:
      the thresholds as codes above the middle, the only way for the external input, which has no volts
src=: whose numbers, while the trigger is alternate. Changes: those numbers.

## runt band @Vds3102
ru [polarity=rise|fall] [upper=V] [lower=V] [uppercode=-125..125] [lowercode=-125..125]
      runt ( tg kind=runt ): a pulse of that polarity crosses the first threshold and turns back before the second
bd [when=leave|enter] [upper=V] [lower=V] [uppercode=-125..125] [lowercode=-125..125]
      window ( tg kind=window ): the signal leaves the band between the thresholds, or enters it
The upper threshold stays above the lower one: the one not given gives way. Changes: those numbers.

## dropout @Vds3102
do [stuck=low|high] [time=1us] [level=V] [code=-125..125]
The dropout trigger ( tg kind=dropout ): the signal stays below ( stuck=low ) or above ( stuck=high ) the level longer
than time, 10ns..10s. Changes: those numbers.

## video @Vds3102
vd [standard=ntsc|pal|secam] [sync=line|field|odd|even|number] [line=1..625] [src=ch1|ch2]
The numbers of the video trigger ( tg kind=video uses them ); line= goes with sync=number. Changes: those numbers.

## levelmid @Vds3102
lm                       the instrument puts the trigger level in the middle of the signal ( not with the external
                         source or a video trigger ). Changes: the level.

## fft @Vds3102
ff [off|ch1|ch2|both]              FFT sampling of the instrument: captures for a spectrum, then f; without a word:
                                   what is on. The mode turns on the inputs it takes and no other; ff off brings back
                                   those that were on. Changes: how the instrument samples, the inputs.

## outputs @Vds3102
op [sync=trigin|trigout|passfail] [passfail=on|off]          the sync connector, the pass/fail output
While tg src=ext the sync connector is the trigger input: sync=trigout and sync=passfail are refused, and choosing
src=ext turns the connector into an input. Changes: what the connectors do.

## counter @Vds3102
co [s=2]                 the frequency counter of the instrument, waited for that long ( also: co 5 ), with the
                         periods it counted and their time, and set against a capture: whether they agree, and which
                         to believe when they do not. It counts only an input the trigger has fired on; for another
                         one the frequency is measured here on a capture. Changes: nothing.

## gen @Vds3102
ge [on|off|<frequency>|freq=] [duty=%]   a square wave of 3.3 V out of the sync connector, 0.1 Hz .. 50 kHz; on, it
                                       sets the connector to pass / fail, off, it gets back what it was. ge alone: the
                                       state. Changes: the outputs.

## zoom @Vds3102
zm start:length [start:length ...] [name=x]   up to 4 parts of the record the instrument holds, each as finely as it
        has it ( at most 2000 samples an input ), times from the trigger, as zm 0:10us -5us:2us. Returns: a capture a
        part, with the times it covers; a part outside the record comes with nothing. name=x keeps them as x, x2, x3,
        x4 ( m name=x2 reads the second ); the last part is `last` too, without name= only it is kept. Changes: nothing.

## settings @Vds3102
sg                       the state, then every setting of the instrument with the command that changes it
sg save=name             all those settings kept on the computer under a name; changes nothing
sg load=name             sets them all again; u takes the load back. Returns: what changed, what did not come back.

## past @Vds3102
hy [on|off]              keeps the captures that were taken, or ends it; hy alone: how many are kept
hy back=n [name=x]       the capture n before the newest kept one; the acquisition is left stopped ( r goes on )

## mask @Vds3102
mk make [ch1|ch2|both] [up=0.2] [side=0.1] [stop=on|off]   limits around the present capture, that many divisions
        above and below, and left and right
mk on|off [stop=on|off]  tests every record against them; stop=on: the acquisition stops at the first failure
mk clear                 no limits
mk                       the state: records tested and failed. Changes: the instrument.

## memory @Vds3102
me [ch1|ch2|both] [offset=0] [length=n] [name=x] [resume=yes]
resume=yes: the captures go on after the record is read.
Stops and reads the record memory, up to 10M samples an input, as the last capture: every command after it reads all of
it ( the .adh file for the viewer holds 2M samples around the trigger, the rest lies beside it in a .smp file ).
offset=, length=: a part of it, in samples from the start of the record ( not from the trigger ). Told: the times from
the trigger that what was read covers, and where the record starts. Also told: what the frequency counter held with the record.
The record of a stopped instrument is as it was taken: its scales, time base and inputs, whatever has been set since.
An input that was off then is not in it ( asked alone: an error ). With acq=peak the samples are (lowest, highest)
pairs: n, fs, offset= and length= count both of a pair. Changes: the acquisition is left stopped ( r ).
After a single shot ( sn, or c under trig=single ) its screen capture is also name=shot, and me tells whether what it read is that shot's record, a later
one ( the acquisition ran in between ) or lacks what the shot showed. While a single shot is armed and not fired me
refuses.

## settings @Vds3102
sg                           the state, then every setting of the instrument with the command that changes it
ss confirm=yes               stores the settings in the instrument: it starts with them

## selfcal @Vds3102
sf confirm=yes           self calibration, minutes, take the probes off the inputs ( ask the person )
Changes: the calibration, for good. Without confirm=yes it only says what it would do.

## restorecal @Vds3102
rz confirm=yes           the factory calibration takes the place of the present one
Changes: the calibration, for good. Without confirm=yes it only says what it would do.

## net @Vds3102
ne [address=a.b.c.d] [mask=a.b.c.d] [router=a.b.c.d] [tcpport=n] [mac=xx:..] [enabled=on|off] [dhcp=on|off]
        [web=on|off] [name=text] confirm=yes
The network settings of the instrument ( router: its default gateway; tcpport: the port it listens on ), kept in it;
address, mask, router, port and dhcp are taken after a restart, web and name at once. dhcp=on: the address comes from
the DHCP server, the stored one while none answers. web=on: it serves its viewer page and a WebSocket to it on port 80.
name=: the owner's name, shown in network lists after the instrument's own; name= alone removes it. No setting: what is
stored, what is in effect now, the name it is found by and the stored page. A wrong address leaves it out of reach over
the LAN.

## keys @Vds3102
k                                     whether the LAN is encrypted, the fingerprints of the keys
ks [file=path] confirm=yes            new keys, over USB or the network: writes the key file ( gw key=FILE ) and gives
                                      the instrument its part ( only public keys cross the link ); from then on the LAN
                                      takes this key only; default file captures/vds3102-lan.key; a file that is there
                                      is not written over. Keys made over the open network: no firmware over the LAN
kc [file=path]                        whether a key file fits the keys the instrument has
kx confirm=yes                        removes the keys, over USB or an encrypted link: the LAN in the clear again

## firmware @Vds3102
fw <file> [confirm=yes]
A firmware ( the instrument restarts into it ) or the viewer page it serves itself ( a file of tools/web_page.py ).
Without confirm=yes the file is only checked. The instrument collects the image in memory, checks it whole, writes it
and reads it back; the boot loader is never written. Over the LAN only with encryption keys made over USB ( ks with
the cable ). A firmware damaged by a power cut is written again over USB with the flasher of the firmware.

## restart @Vds3102
rs confirm=yes           the instrument restarts: the link is gone meanwhile, the settings not stored are lost

## report @Vds3102
rp [file=path]           all of the instrument in one text: info, settings, network, keys. Changes: nothing.

## monitor @Vds3102
mn <s>                   what changes on the instrument ( another viewer, the trigger state, the counter )

## flash caltables calscript @Vds3102
fl [file=path] [offset=0] [length=n]        a copy of the flash memory of the instrument, 4 MB: boot loader, firmware,
                                            FPGA, factory files, settings ( the key store reads as FF ); into a new file,
                                            default in captures/; tells its SHA-256
ct [file=path]                              the calibration tables as the instrument keeps them, as text
cs [file=path]                              the calibration script, the factory calibration as text, into a new file
A file that is there is not written over. Changes: nothing. There is no command that writes a flash copy back: the
flasher program of the firmware does that.

## factory @Vds3102
The factory adjustment: every order here changes the calibration or the identity of the instrument. Ask the person, and
keep a copy first ( fl, ct, cs ). Without confirm=yes an order only says what it would do. The tables
are changed at once in the memory of the instrument and become permanent whenever it next stores its settings: at its
next start, at ss, sf or ne. There is no undo; rz brings the factory calibration back.
vdiv= is a division at the connector ( probe x1 ): 2mV 5mV 10mV 20mV 50mV 100mV 200mV 500mV 1V 2V 5V; clock=800m|1g.
yd ch1|ch2 set=zero|step vdiv=V clock=800m|1g value=n confirm=yes
        the zero code or the step of the offset converter; the offsets in use are those of clock=800m
ys ch1|ch2 multiple=n confirm=yes                                   the trigger shift of an input
yf table=which|range|two|one clock=800m|1g [index=0..10] value=n confirm=yes
        the full scale code of the converter; table=range: index= the range 0..10; table=which: index=0 the two channel
        code, 1 the one channel code
yg mode=0..3 branch=0..7 vdiv=V value=-128..127 confirm=yes                  the fine gain of a branch of the converter
yc ch1|ch2 vdiv=V value=n [one=on] confirm=yes                      the gain code ( one=on: the one channel table )
yv ch1|ch2 edge=rise|fall value=n confirm=yes                       the raw value of the trigger comparator
ya confirm=yes                                                      the next of the four phases of the converter
yi [hardware=text] [serial=a,b,c] confirm=yes                       the board and serial names, up to 32 characters
yt [factory=on] confirm=yes                 keeps the adjustments: with the settings; factory=on: writes them as the
        factory calibration in the flash, in the place of the old one, and restarts the instrument
yr file=path confirm=yes                    writes that calibration script ( see cs ) as the factory calibration
        in the flash and restarts the instrument
yo confirm=yes                              the calibration against the factory bench: a generator that you set as
        asked; at its end it writes a new factory calibration into the flash
yn [wait=10]                                what is asked for now: wave, frequency, amplitude, offset, output, buzzing;
        repeated until it tells that it is over
yk confirm=yes                              the generator gives what was asked: it measures
yj                                          it does not: next gives the request again
yx confirm=yes                              restarts the instrument: the way out of the calibration

## math
mx <expression> ... [rate=] [from=] [to=] [save=name] [csv=out.csv]      with save= the reply is one line
Makes a capture of expressions and keeps it: the channels ch1, ch2 ... are what was written, filtered and computed by
the program, and every command after it reads them. Without save= it becomes `last` ( what was last is `prev` ), with
save= it is kept under that name ( read with name= ). An expression may stand also wherever a source is asked, without
mx: `m ch1/lp:10k`, `wv ch1-ch2/med:5`. The units follow the math: ch1/freq is told in Hz, ch1/diff in V/s.
Two sources: ch1-ch2, ch1+ch2, ch1*ch2 of plain names; a quotient is ch1/over:ch2; after stages: /minus:ch2 /plus:ch2 /times:ch2
/over:ch2 ( ch1/lp:5k/times:ch2 ). Stages are applied left to right, each after a /:
  filters   lp:<f> hp:<f> bp:<f1>:<f2> bs:<f1>:<f2>   low, high, band pass, band stop; zero phase ( no delay )
            notch:<f>[:q]   mains:<50|60>[:harmonics]   one frequency out; the hum of the mains and its harmonics
            med:<n|time> ( spikes out, edges stay )  ma:<n|time> ( moving average )  sg:<n|time> ( keeps peaks )
            smooth:<1..4>  wden[:k] ( wavelet denoise )
  math      diff ( V/s )  int ( V*s from the start of the record; dc before it keeps it from running away )  abs  inv  dc ( mean out )
            x:<gain>  add:<volts>  clip:<lo>:<hi>  env:<time> ( envelope )  rms:<time>  hi:<time> lo:<time> ( highest,
            lowest of a sliding window )  shift:<time>  sch:<lo>:<hi> ( to a logic line with hysteresis )
  of a signal   freq  period  duty   ( the value of every cycle over the time: speed, PWM, a sensor that reports by frequency )
XY of two signals: xy. rate=: resampled ( lower: means, higher: lines ). from= to=: a piece, as times from the trigger
or sample numbers. Example: mx ch1-ch2/lp:20k ch1/env:1ms save=vr, then m name=vr.

## glitches
gl [src] [thr=] [limit=12]
Everything that happens rarely in the record: glitches, runts, spikes and dips, cycles missing, extra or weak, silences,
jumps, a converter stuck - with the moment of each, and whether they keep a beat of their own ( a cause to look for ).
The signal tells what it is ( logic, repeating wave, level ); thresholds come from it. thr=: volts a spike must stand
off its surroundings. limit=: how many are listed. Exit 2 when something is found. The gap of a toothed wheel is not
a fault ( vk judges the teeth ); a signal faster than the time base shows is not searched, and the answer says what to
set. Example: gl ch1. A rare fault needs a
long record ( rc, me ) or waiting ( w ).

## power
pf [v] [i] shunt=0.1 | scale=10 [v=ch1] [i=ch2]
Power of a load: rms and mean of voltage and current, real and apparent power, power factor, peak, energy of the record,
inrush. The current input holds volts of a shunt ( shunt=ohms ) or of a clamp ( scale=amps a volt: 100 mV/A is scale=10 ).
Both inputs share the ground: the shunt goes into the ground wire, or take a clamp. Over whole periods where the voltage
repeats. Example: pf ch1 ch2 shunt=0.1.

## take
vk|vc|vj|vi|vp|va|vb|vs|vo|ca|ln <inputs> take[=duration] [wait=60] [name=x]
One command in place of the chain: sets the inputs, ranges, time base and trigger for that analysis, takes a record of
its own into the record memory, judges it, and sets the settings back as they were. take=2s: a longer record. The record
is kept as name.adh ( without name=: vk-ch1, vk-ch1-2 ... ), so another analysis reads it with name=. Two inputs ( both
ends of a wire, four injectors in pairs ) need grounds=ok: the ground clips are one. vk and vc wait for the crank; vk
wait=60 also waits for a dropout ( h take ). Recorded by default:
vk vc vj vp 1 s, vi 1 s, va ln 200 ms, ca 40 ms, vb 4 s, vs 10 s, vo 12 s - for vs and vo tell the person to move the
sensor, or to hold the revs, before the command. vb with the engine at rest arms itself and waits ( wait= seconds ) for
the starter: ask the person to crank; with the engine already cranking it records at once. Set the probe switch first
( ch ch1 probe=10 ). What one analysis found ( the wheel, rpm, the voltage at rest, the bit rate ) is kept for the job
and used by the next ( jb shows it ). Example: vk ch1 take   vb ch1 take   vc ch1 ch2 take   ca ch1-ch2 take.

## crank
vk [src] [teeth=60-2] [edge=rise|fall] [limit=10]
Crankshaft sensor, VR ( inductive ) or Hall / optical: the wheel is found ( teeth=60-2, 36-1, 24 to tell it ), rpm and
its swing, turns with a wrong tooth count, teeth lost or added, a damaged or weak tooth by its number after the gap,
sensor voltage. Record two turns at least: 0.5 s while cranking. A VR sensor: probe across its two wires ( ch1-ch2 ).
A record too coarse for the teeth is refused, with what to set. The easy way: vk ch1 take.
edge=: which edge of a Hall sensor counts. Exit 2 on a fault. Example: vk ch1 take. Also for a camshaft or ABS wheel.

## cam
vc [crank] [cam] [crank=ch1] [cam=ch2] [teeth=] [expect=rise:75,fall:165] [ref=name] [tol=3]
Camshaft against crankshaft: the crank angle of every cam edge ( degrees from the first tooth after the gap, 0..720 ),
its spread from cycle to cycle, edges that drop out. expect=: the angles a good engine has; ref=: a kept capture of a
good engine ( sa good ) - told is how many degrees the cam is late or early, a fault beyond tol= degrees ( a jumped or
stretched timing chain or belt ). Both signals at once, two turns at least. Example: vc ch1 ch2 take; vc ch1 ch2 ref=good.

## injector
vj [src] [limit=8]
vj <src> <src>... [with=name,...]      side by side: a row an injector ( with=: those of kept captures too ), what differs
Injector, probed on its switched wire against ground: supply, on time and its spread, voltage left while on ( driver and
ground ), the kick at switching off ( winding, clamp ), the bump of the needle closing ( absent: stuck or clogged ), rpm
from the firing. Capture 100..500 ms at 100 kS/s or more; the kick is up to 80 V: x10 probe. Example: vj ch1 take.

## ignition
vi [src] [limit=8]
Ignition primary ( coil terminal 1 ): dwell, spike, burn time and burn voltage, the rings after it, rpm; a short burn,
weak spike, shorted turns, a module that does not switch. The spike is 300..400 V: a x100 probe or attenuator, never the
bare input, never the secondary ( kilovolts ). Example: vi ch1 take.

## actuator
vp [src] [side=low|high] [limit=8]
A switched load ( PWM valve, fan, pump, idle motor, heater ): frequency, duty and its course, pulses missing, voltage
left across the driver while on, the kick at off ( no clamp, open load ). side=: whether the ECU switches to ground or
to the supply ( found from the levels when not told ). Example: vp ch1 take.

## alternator
va [src]
Charging system, on the battery or the alternator's B+ with the engine running: voltage, ripple pp and rms, its
frequency, and pulses deeper than their neighbours - an open or shorted diode or a dead stator phase. Capture 50..200 ms
at 100 kS/s; DC coupling, x10 probe. An AC coupled record judges the ripple only. Example: va ch1 take.

## battery
vb [src] [cyls=4] [sync=ch2] [order=1342] [current=on]
Battery voltage while cranking ( 3..10 s, injectors off so that it does not start ): at rest, the first dip, the
cranking voltage, rpm, and the compression of the cylinders against one another by the depth of each dip. current=on:
the source is the starter current of a clamp. sync=: a signal once per two turns of cylinder 1 ( injector or coil ),
order=: the firing order - together they name the weak cylinder. Example: vb ch1 take; vb ch1 sync=ch2 order=1342 take.

## sensor
vs [src] [thr=] [min=] [max=] [limit=10]
A position or pressure sensor ( throttle, pedal, flap, air flow ) moved slowly from stop to stop for 5..10 s: its ends,
travel, noise, and every dropout or jump with the voltage it stood at ( the worn place of the track, or a bad contact ).
thr=: volts off the course that count; min= max=: the range it must stay in. A sensor that was not moved is not
judged. Example: vs ch1 min=0.3 max=4.7 take.

## lambda
vo [src]
Narrowband oxygen sensor ( 0.1..0.9 V ), 10 s with a warm engine at 2000..2500 rpm: swing, switching rate, share rich,
time to rich and to lean; flat at 0.45 V, stuck lean or rich, lazy, aged. Example: vo ch1 take.
