# AI access to the instruments, in C#

One description for every instrument of this repository: they all speak one protocol, are watched by one viewer and read
by one program. What differs ( the connection, the pins, the limits ) is told by the instrument itself, and the few things
the program can not tell are in the folder of the instrument.

An AI model ( Claude or any other one that can run commands ) works with an instrument through short commands and C#
scripts. They run on your computer, and only their short answers come back into the conversation. The command is
[adhocscope](../tool/).

**The model does not press buttons: it programs the instrument**, on the same SDK and the same protocol that everything
else runs on.

- Everything is open to it: there is no cut-down set of functions for AI, and what is missing it writes itself ( a
  decoder of an unknown signal, a filter, an analysis of a recording ).
- The data does not pass through the model: samples, spectra and recordings go as binary AdHoc packs into the program it
  wrote, and it sees its code and a few lines of result.
- Numbers do not turn into text and back: types, limits and names are declared once, in the protocol description, and the
  same classes serve the live instrument, the recording and saved data.
- There is nothing to reconnoitre: on connecting it gets the whole description of the instrument and of the SDK.

Code for those who can run it, [MCP](#when-there-is-nowhere-to-run-code-mcp) for those who cannot, one AdHoc protocol
under both.

Every command is a code of one or two letters or digits, and only the code is typed; `h` lists the commands with their
names.

## Start

```
adhocscope gw device=<port of the instrument>                 the instrument for the viewer and the AI, with a recorder
adhocscope l                                                 from another window: the instrument, its settings, a capture
adhocscope h                                                 what this instrument can do
adhocscope fn                                                every function, a line each
adhocscope h <word>                                          the functions, guides and API methods about a word
```

Without an instrument, the same commands read data files of any of them ( `file=`, `rec=` ).

`h` and `ap` are written from the connected instrument: a generator it does not have is not offered, a range it does
not take is refused with the ranges it does take.

## What a model can do

| Task | Commands | Manual |
|:--|:--|:--|
| look and measure now | `a` `c` `m` `f` `wv` `w` `sw` `se` | `h` |
| read a bus, find the rare and odd, filter, decode | `ua` `i2` `sp` `ca` `ck` `fd` `od` `lk` `bi` | [ANALYSIS.md](ANALYSIS.md), `h analysis` |
| record, look back over hours, every message of a bus | `tp` `hi` `tr` `pa` `rec=` | [DIAGNOSIS.md](DIAGNOSIS.md), `h diagnosis` |
| check a board against its specification with the person holding the probe | `vf` `pb` `pp` | [DIAGNOSIS.md](DIAGNOSIS.md), [worked examples](../scenarios/) |
| show a place on the screen, get what the person shows | `pt` `nt` `sh`, **Show to AI** | [GATEWAY.md](GATEWAY.md), `h pt`, `h sh` |
| keep a result for another program | `sa`, data files, CSV, Excel | [GATEWAY.md](GATEWAY.md) |
| anything else | a script: `ap` prints the types and how to start | |

The codes are the same on every instrument that has the function: `sn`, `x` / `r`, `zr`, `sc`, `dv`,
`ss`, `rt`, `be`, `po`, `ml`, `mn`. `h` lists the ones of the connected instrument.

A model should not decode samples by hand: the ready analysis gives verdicts ( "nobody answers at address 0x48", "baud
error 3.6 %" ), and every answer is short.

## A script

```csharp
using var scope = Instrument.Open();                 // through the running gateway
var c = scope.Auto("ch1");
Console.WriteLine(c);                                // the summary, never the samples
History night = scope.LoadHistory("night");          // a recording on one time line
foreach (var x in night.Outside("ch1/med:5", 3.135, 3.465))
    Console.WriteLine($"{night.Stamp(x.From)} {x.Worst}");
```

`adhocscope ap` prints the whole API for the connected instrument, with the lines a script starts with.

## Why code, and not a list of tools

This is not a matter of taste. For an instrument that makes a lot of data, code that the model writes and the computer
runs is the best way we know to give a model access. Anthropic describes the approach in
[Code execution with MCP: building more efficient agents](https://www.anthropic.com/research/code-execution-with-mcp).
The article shows two costs of direct tool calls: every tool description takes space in the context of the model, and
every result passes through the model. With code execution, the model reads only what it needs, and the data is filtered
where it is. In the example of the article, this cuts 150,000 tokens to 2,000 (98.7% less).

For an oscilloscope the difference is as large or larger:

| With one tool call for each action                          | With code, as here                                            |
|:------------------------------------------------------------|:--------------------------------------------------------------|
| A capture of 4,000 samples goes through the model as about ten thousand tokens. | The samples stay on the computer. The summary is about a hundred tokens. |
| A stream of one second is hundreds of thousands of samples. It does not fit. | `rc` keeps it in a file. The model asks questions about it. |
| A frequency response or a wait for a rare fault needs a call for each step, at the speed of the model. | A loop runs on the computer, at the speed of the instrument. |
| All tool descriptions stay in the context all the time.     | A short [instruction](#what-the-model-reads); more help only on demand. |
| A new question needs a new tool.                            | A new question is a few lines of code.                        |

## When there is nowhere to run code: MCP

A chat in a browser that cannot run code is not left out: the gateway answers it over MCP, at `/m`, with the same
commands. From outside it comes in only after the person has switched that on in the web page. It is the spare entrance, not the main one. There are only a few tools ( run a command line, help, files ), so
their descriptions take little of the context, but every answer goes as text through the model, and large amounts of data
are handled poorly. How to publish the gateway for such a chat, and who then has access:
[docs/MCP.md](../../docs/MCP.md).

## Why C#

The article does not choose a language. We chose C#:

- **The compiler checks a script before it touches the instrument.** A wrong name or type is an error at once, not in the
  middle of an experiment.
- **One language from the protocol to the script.** The protocol description is C#, the generated code is C#, and the
  script uses the same types and enumerations.
- **Exact data types.** 12-bit codes, unsigned rates and lengths, and enumerations stay what they are.
- **One file is a program.** `dotnet run script.cs`, without a project file.
- **Fast.** Records of millions of samples are measured and decoded on the computer without extra libraries.

## What the model reads

The manuals are built into the program and printed when the model asks: `h` ( the commands of the connected
instrument ), `h analysis`, `h diagnosis`, `h scenarios`, `h gateway` ( `h http`, `h mcp`, `h recorder`, `h viewer` ),
`h manual`.

It does not have to read them whole. `fn` lists every function a line each, and marks what the connected
instrument can not do; `h <word>` searches the commands, the manuals and the methods of the API, and says where to
read more. A new command or method is found with no change to this ( `Discover.cs` ). Whoever has only the address of
the gateway reads the same there: `http://127.0.0.1:8510/h`.

## The parts

| File | What it holds |
|:--|:--|
| `Scope.cs`, `Profile.cs` | what every instrument is to a script: settings, captures, streams, auto setup, watching, frequency response, files; what one of them can |
| `Capture.cs`, `Measure.cs`, `Signal.cs` | a capture in volts, its measurements, spectrum, filters and math |
| `Decoders.cs`, `Bus.cs`, `Diagnose.cs` | UART, I2C, SPI and other buses, and verdicts on them |
| `CanBus.cs`, `CanReport.cs`, `Diag.cs`, `Car.cs`, `BoardBus.cs` | CAN and CAN FD, DBC, OBD-II / UDS / J1939, LIN, K-line, J1850, SENT, PSI5, PWM; SMBus / PMBus, USB PD, CEC, FlexRay |
| `Digitize.cs`, `Decode.cs`, `Shown.cs`, `Probe.cs` | levels and edges of a noisy line; the decoder commands; how much of a result is told; which protocol is on a line |
| `Search.cs`, `Rules.cs`, `Compare.cs` | find, rules of a specification, a capture against a kept one |
| `History.cs`, `Across.cs` | a recording on one time line: trends, messages, checks over all of it; the points of a board |
| `Tool.cs`, `Analysis.cs` | the command line, the same for every instrument |
| `Wires.cs` | SWD, I2S, DShot, SBUS, CRSF, DHT, servo and PPM, Wiegand, PS/2, MDIO |
| `Discover.cs` | `fn`, `h <word>`, the help the gateway serves |
| `Link.cs`, `UsbPipe.cs`, `SerialPipe.cs` | the bytes: USB (WinUSB or usbfs, no driver to install), a serial port, TCP |
| `GatewayPipe.cs` | the WebSockets of the gateway |
| `Tape.cs`, `Talk.cs` | through the gateway: the recorder ( `tp` ), pointing and what the person shows ( [GATEWAY.md](GATEWAY.md) ) |

These files know no protocol. [adhocscope](../tool/) adds the reader and writer of the data files, the driver of each
instrument, the gateway and the recorder.

## Build

You need the .NET 10 SDK and the generated code of the viewer (run `AdHocAgent AdHocScope.cs` in
[`common/protocol`](../protocol/)). The first build also downloads one package, `AdHoc.Crypto`, from GitHub.

    cd ../tool
    dotnet build -c Release
