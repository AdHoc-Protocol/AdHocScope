## adhocscope: the program of the computer side

One program for every instrument of this repository: the gateway between an instrument and its viewers, the recorder, the
AI access, and the data files.

Every command is a code of one or two letters or digits, and only the code is typed; `h` lists the commands with their
names.

```
adhocscope gw [device=<port>]               the gateway and its recorder; its window lists what to connect to
adhocscope l                                from another window: the instrument, its settings, one capture
adhocscope wh <file.adh>                    no instrument needed: who wrote the file, what it holds
```

The roles and their options: `h gateway`; the recorder: `h recorder`; showing places to the person: `h pt`, `h sh`
( [GATEWAY.md](../csharp/GATEWAY.md) ).

An AI that can run code uses these commands and scripts. For a chat that cannot run code, the gateway also answers over
MCP with the same commands, at `http://127.0.0.1:8510/m` ( or `adhocscope mc`, for a chat program that starts its servers
itself ). From outside it comes in through a second server under a secret path, once the person has switched that on in
the web page ( [docs/MCP.md](../../docs/MCP.md) ).

The [OWON VDS3102](../../VDS3102/) is reached by `adhocscope gw device=vds3102` ( USB ) or
`device=<address>:<port>` ( network; the port is 3000 from the factory, its owner may have set another: `ne` over USB
tells it; with `key=FILE` if its owner switched encryption on ).
Its firmware of 31.12.2026 and later also sends parts of a record finer than a capture ( `zm` ), keeps a history of
its captures ( `hy` ), tests every record against a mask ( `mk` ) and puts a square wave on the sync connector ( `ge` ).

## Commands

A command is short and prints a short text. Captures are kept in `./captures` (or `SCOPE_DATA`); the last one is `last`.
`h` lists what the connected instrument takes: its inputs, ranges, rates, generator and its own commands. To find a
function without reading it all:

```
fn                                    every function, a line each, by group; what this instrument can not do is marked
h <word>                              searches commands, guides, API methods: h sd, h rise time
h <topic>                             a whole guide: analysis, diagnosis, gateway, manual, scenarios
```

The gateway serves the same as plain text: `http://127.0.0.1:8510/h`, and `/h/<word>` for one command or word.

The common ones:

```
l                                     where, settings as they are, one capture; changes no setting
in / s                                firmware, rates, inputs / the settings now
se k=v ...                            changes only what is given; units: 10ms 400k 1.6V
u [n] / re [n] / cg                   takes back what the last commands changed in the settings / does it again / the list
a [src]                               finds range and time base, takes a capture
c [k=v ...] [wait=s] [avg=n] [smooth=1..4] [name=x]       one capture, its summary
rc <s> [rate=] [name=x]               the stream without gaps ( where the instrument has one )
wv [src] [cols=64] [from= to=]        the shape, two rows of digits
m [src] / f [src]                     measurements / spectrum, harmonics, THD
ua [src] [baud=] [fmt=8N1] / i2 scl= sda= / sp clk= [mosi= miso= cs=] / la
w <s> [src=] pulse<2us vmax>3.2 ...                       catches rare events
sw from=100 to=100k [points=10]       frequency response by the generator ( where there is one )
sa <name> / ld <name> / fi            kept captures
cm <ref> [other] [tol=0.1V]           against a kept capture
gr <point> [start=ch2] [sync=ch2]     the sample of a good board or car, a point at a time, with its settings
                                       ( two points: grounds=ok, once the person was told the clips are one )
gc <point> [live grounds=ok]          the one under test against it: SAME, DIFFERS or INCONCLUSIVE, and why
gb [set] [unit=] / gp <point>         the whole board against the sample ( export=, import= ) / a picture
im [name]                             the instruments of this repository and what one of them can
```

Analysis of a capture ( `h analysis`, [ANALYSIS.md](../csharp/ANALYSIS.md) ): `ck`, `fd`, `od`, `lk`, `dy`,
`tf`, `vf`, `ca`, `ow`, `ir`, `ws`, `ln`, `dx`, `et`, `mb`, `nm`, `bi`, `cc`, `sd`, `is`,
`ds`, `sb`, `cf`, `dh`, `sv`, `wg`, `ps`, `md`.

Recordings and diagnosis ( `h diagnosis`, [DIAGNOSIS.md](../csharp/DIAGNOSIS.md); worked examples
[scenarios](../scenarios/) ):

```
ts / tx / tp                          record everything through the gateway
hi <name>                             what a recording holds
tr rec=x [src] [expect=3.3+-5%]       how it went over the time, every excursion
pa <bus> [src] rec=x [grep=]          every message of a bus ( the bus by its code: ua, i2, sp, ... )
<analysis> rec=x [at=12s]             over every capture of the recording, or one moment
pb <point> spec=f / pp spec=f         a board point by point against its specification
```

A file instead of the instrument: `file=<path.adh or .csv>`, `name=<kept one>` or `rec=<recording>`. Channels of a file
of another instrument are `ch1`, `ch2`, ... (`wh` tells their names); logic lines are `d0`..`d15`.

`u` goes by the settings the commands of the program changed, not by what the web page did; what `confirm=yes` guards
can not be undone. It needs a driver that can tell its settings as commands: so far the VDS3102 has one.

The exit code is 0 on success, 1 when a command failed ( the reason is printed, and what to do ), 2 when a check found a
problem. `ap` prints the C# API for scripts.

## Build

The C# code of the viewer is generated from [../protocol/AdHocScope.cs](../protocol/AdHocScope.cs) with the deployment
file beside it ( `-p:AdHocCode=<folder>/` for another place ), then:

```
dotnet build -c Release
```

The program is `out/adhocscope` (`out/adhocscope.exe` on Windows).
