# Through the gateway

One program, `adhocscope`, does everything on the computer side. Every command is a code of one or two letters; a name
typed instead of a code is answered with the code. The words the program is started with choose what it does:

```
adhocscope gw [ai]                   the gateway, with its recorder; in the same process also the AI access, if asked
adhocscope ai                        the AI access as a long-running viewer: a command a line from its input
adhocscope mc [port=<n>]             MCP on its input, for a chat program that starts its servers itself
adhocscope <code> ...                one command: live on the instrument, or on a data file ( h lists the codes )
```

`rc <seconds>` is the command that records the stream. On Windows, a double click on the program starts the gateway
with the page of the repository it was built in.

| Option | For | Default |
|:--|:--|:--|
| `device=g431`, `g474`, `f103` or `vds3102` (the OWON VDS3102) over USB ( `:<serial number>` where several of one kind are connected ); a serial port name (`COM4@921600` sets the speed of a UART, 115200 otherwise); `tc3:<serial port>` (the DSO-TC3) or `zt703s:<serial port or host:port>` (the ZT703S, which speaks SCPI until told otherwise): the sessions of these two the gateway has to open; or `host:port`: an instrument on the network (the VDS3102: its port is 3000 from the factory, `ne` over USB tells the one it listens on) or a virtual instrument | `gw` | the one chosen last on this port, else the only one connected, else [the console](#the-console) asks |
| `key=FILE` with `device=host:port`: the LAN link of a VDS3102 whose owner switched encryption on (`adhoc_client.py key new FILE` over USB makes the file) | `gw` | in the clear |
| `port=<n>`, where the gateway listens | `gw` | 8510; if it is taken, 8520, 8530 and so on |
| `page=<file.html>`, the web page it serves at `/`; with it the gateway is also [shown in the local network](#in-the-local-network) | `gw` | none |
| `lan=off`: the local network neither sees nor reaches the gateway ( `lan=on`, the usual way, needs `page=` to do anything ) | `gw` | `on` |
| `records=<n>`, where the recorder serves its recordings over HTTP | `gw` | the port of the gateway + 1 |
| `gateway=host:port`, the variable `SCOPE_GATEWAY`, or once for a folder `us host:port` | `ai`, commands | `127.0.0.1:8510` |

The gateway has up to three servers. The **local** one listens on 127.0.0.1 only ( `port=` ), serves the programs of this
computer and lets a browser in from a page of this computer; what came through a tunnel or a proxy it refuses. The
**server for outside** ( 8512 ) is off until it is switched on in the web page; everything on it is under a secret path.
A tunnel points at it, or, if the person chooses so, the local network reaches it over plain HTTP
( [MCP](#a-chat-that-cannot-run-code-mcp) ). The **open port** ( 8514 ) is there when the gateway has a `page=`: the
page and the instrument for the [local network](#in-the-local-network), with no secret.

## The console

The window of the gateway is its log, and it says what the gateway is connected to and what else there is:

```
 The gateway runs on port 8520. The viewer: http://127.0.0.1:8520/
 Connected: FNIRSI DSO-510 ( COM7 )

   1  STM32F103 on USB   - the gateway on port 8510 has it
   2  OWON VDS3102 on USB
 > 3  COM7  FNIRSI DSO-510
   4  COM11  Silicon Labs CP210x USB to UART Bridge
   5  192.168.1.60:3000  ( the network )

 1-5: connect   A: an address in the network   V: open the viewer   Enter: this list again
```

A digit connects to that instrument: the gateway goes on, its pages dial again and show the new one. The list is printed
anew when a cable is plugged or pulled and when the link comes or goes. It holds the instruments with a USB interface of
their own, every serial port, and the addresses chosen before. Nothing is opened to be listed. A serial port that does
not tell what is on it asks once when chosen: an instrument that speaks AdHoc, a DSO-TC3 or a ZT703S.

The choice is kept for the port of the gateway and taken again at the next start. **Several gateways run side by side**,
one a window: each takes a port of its own, names what it holds in its title, and marks in its list what the others
hold. Without a console ( the input or output goes to a file or a pipe, or with `ai` ) the list is not printed and no
key is taken: name the instrument with `device=`.

## In the local network

Started with `page=`, the gateway is shown in the local network the way the VDS3102 shows itself ( mDNS and SSDP ),
under the instrument's name with "Gateway" in front, or "USB Gateway" when it has the instrument by a cable ( USB or a serial port ); an
instrument that has no network name goes by its product name. The two are separate entries, also on one computer.
Windows lists it in the **Network** folder of Explorer, and a double click opens the oscilloscope page, which connects
through this gateway by itself. It is announced once the instrument has answered ( a VDS3102: once it has also told that
its own network link is open ).

Windows shows it there with its router icon: it announces itself as a UPnP Internet gateway device that offers no
services, so a port-mapping program may see a router that can do nothing for it. A second gateway of that computer that
would go under the same name ( two boards of one product, say ) is "Gateway ... 2".

The open port is the gateway's port + 4 ( 8514 ), or one of the next ones if that is taken. When it starts, the gateway
prints the addresses it opens at. The first time, Windows Firewall on the computer of the gateway may ask to allow the
program; without that, other computers do not reach it. The computer of the gateway itself, coming by the icon or by a
network address, is sent on to the full page at `http://127.0.0.1:8510/`; other computers get the restricted one below.

**Everyone in that network can view and control the instrument, with no password**, as with the VDS3102's own web
server. The link is plain HTTP, not encrypted. Use `lan=off` where not everyone may touch the instrument, and do not
forward this port in your router.

From the network there are only the page and the instrument: no commands, files, recordings, repair jobs, MCP or
settings of the access, and what the page counts only through the program ( **Analysis**, **Show to AI** ) is done on the
computer of the gateway. The **AI** card of the page says only that AI can not be set up over that connection.

Every pack that comes from the network is checked. Those that write a firmware or the web page into the instrument,
restart it into a boot loader, or make or clear its keys or pairings are not passed on. **Everything else is**: on a
VDS3102 that includes the saved settings, the network settings and the calibration.

It is not opened and not announced with `lan=off`, without `page=`, or with `key=FILE` ( the gateway would hand the
encrypted link on in the clear ). The same holds while a VDS3102 has encryption of its network link on, whatever cable
the gateway holds it by: if it is switched on while the gateway runs, the name is taken back and those from the network
are let go. The `lan=` option is not the **Local network** choice of the server for outside.

## A page opened from a file

The web page saved as a file, or served by another site, reaches the gateway by the address the gateway prints when it
starts:

```
gateway: a page opened from a file connects to 127.0.0.1:8510/<key>
```

Press **Gateway** on the page and paste it. The page keeps a list of the gateways it has reached and shows the
instrument each one holds now, so several gateways can run side by side, each on its `port=`. The key is made once and
kept in the user's application data ( `AdHocScope/gateway.key` ); delete the file for a new one. Without the key such a
page is refused: any web site could reach the instrument otherwise.

## Every path

A path is one letter: programs and AI read the paths, not people, and a server tells them apart by that letter. All of
them are here, with what each takes and gives. `GET /h` shows this section.

**The gateway**, port 8510 ( `port=` ). On the server for outside every path is under `/<secret>`, without it nothing is
found, and `/c` is not there at all. On the local server a page opened from a file puts `/<key>` in front.

| Path | Method | Takes | Gives |
|:--|:--|:--|:--|
| `/` | GET | | the page of the viewer ( `page=` ) |
| `/i` | WebSocket | binary messages of whole packs | the instrument: what it says goes to every viewer, what a viewer sends goes to it. The first byte of a session is the id of its link |
| `/v` | WebSocket | whole packs | the viewers among themselves: a message of one goes to all the others |
| `/s` | WebSocket | | only for `device=host:port` without `key=`: a connection of its own to the instrument for a page that holds its key; the bytes pass as they are, `/i` goes on beside it |
| `/c` | GET, POST | the server for outside; POST: text lines `access=on\|off`, `secret=new\|<22..128 of letters, digits, - _>`, `port=<n>`, `lan=on\|off`, `address=<URL of the tunnel>` | text: the lines `access=`, `secret=`, `port=`, `lan=`, `address=`, `listening=on\|off`, `taken=yes\|no`, `here=<IPv4 addresses>`. Only for a page of this computer: not found from outside and under the secret |
| `/j` | GET, POST | a repair job ( `h repair` ): GET the page of the person; `/j/state` the job as JSON; `/j/photo?id=p1` a JPEG; POST `/j/photo?upload=&part=&of=&name=` a PNG in parts; POST `/j/answer?verdict=done\|cant\|unsure\|note&taps=p1:812:440` with the words as body; GET `/j/unread` the NOTE line of what the person sent and no AI has read ( `?job=1`: and the job in a line ); POST `/j/run` a job command, a word a line | HTML; JSON; JPEG; text: the exit code, then what it tells |
| `/d` | GET, POST | POST: lines - `file <name>`, `rec <name>` or `instrument`, then a command, a word a line | GET: the commands the page has a form for ( tab separated ); POST: `code <n>`, then `place from to low high bad text`, `made <capture>`, `file <name>` lines, an empty line and the text of the command |
| `/b/<name>` | GET, POST | POST `?at=<offset>`: a piece of a .adh or .csv into `captures/view/`; GET `?columns=&from=&to=` a window of a data file, `?part=1&from=&to=` that window as a data file, plain the file | a file of the folder of the captures; a window: binary, little endian ( `common/tool/RecordIndex.cs` ) |
| `/n` | GET | | text: `network` when `/i` comes over the network with no key, so nothing proves who says it; else `direct` |
| `/h` | GET | | text: what can be done, and this table |
| `/h/<word>` | GET | the words of `h`, joined by `+` | text: a command by its code ( `rc`, `ck` ) all of it; `fn`; a guide: `analysis`, `diagnosis`, `gateway`, `manual`, `scenarios`; `reference`; `ap`; other words search |
| `/m`, `/` | POST | JSON-RPC of the Model Context Protocol, `application/json` | JSON: one tool, `c` { c: a command line that begins with its code } |
| `/m/<id>/<name>` | GET | | a file that an MCP command made or `fg` gave; the answer has the link, it lives an hour |
| `/q` | GET | | text: `there` or `lost`, since how many seconds, since what time, how many pages are joined, and why it is lost |

**The open port**, 8514 ( `port=` + 4 ), for the [local network](#in-the-local-network). No secret and no key; GET only;
a request must name this computer by an address or a local name, and come from no page but this one.

| Path | Takes | Gives |
|:--|:--|:--|
| `/` | | the page of the viewer ( `page=` ), told that it is this gateway's own; the computer of the gateway is redirected to `http://127.0.0.1:8510/` |
| `/i` | WebSocket | as on port 8510, but every pack a page sends is checked ( [above](#in-the-local-network) ) |
| `/s` | WebSocket | as on port 8510, but only an encrypted session passes |
| `/n`, `/q` | | as on port 8510 |
| `/upnp.xml` | | the UPnP description that the Network folder of Windows reads |

**The recorder**, port 8511 ( `records=` ; the gateway runs it ). GET only. `<name>` is a recording,
`tp` lists them. `from=`, `to=`: seconds of the recording. `date=`: `ymd`, `dmy.`, `dmy/`, `mdy/`; `hours=`: `24`, `12`.

| Path | Takes | Gives |
|:--|:--|:--|
| `/r/<name>` | | the data file |
| `/x/<name>` | `from`, `to`, `date`, `hours` | a workbook |
| `/q/<name>` | `what=samples`, else equal parts of the time; `from`, `to`; `rows` of the parts ( 1000 ) | text: the Power Query that loads the next two, with the names of its columns |
| `/o/<name>` | `from`, `to`, `rows` ( 1000 ) | rows of float64 LE: date, seconds; min, max, mean, rms of every input; share high of every line; samples, lost |
| `/f/<name>` | `from`, `to` | rows of float64 LE: seconds, volts of every input, every line; at most 1048575 rows |
| `/r`, `/x`, `/q`, `/o`, `/f` | as with `<name>` | the same of the newest recording |
| `/w` | `what=signal` or `trend`; `rows` ( signal 2000: 10..100000; trend 3600: 1..86400 ); `every`, minutes between refreshes ( 1: 1..1440 ); `date`, `hours` | a workbook of the instrument now, which asks again by itself |
| `/p` | `what`, `rows`, `every` | text: the query alone |
| `/g` | `rows`, `inputs=A,B`, `unit=ns`/`us`/`ms`/`s`, `lines=0..16` | a table: the last capture |
| `/t` | `rows`, `inputs` | a table: the measurements over time, a row a second |
| `/u` | `what`, `inputs` | a table: the measurements of every input |
| `/a` | `what` | a table: the instrument, the sample rate, when |
| `/k` | `what` | a table: how the instrument is set |

A table ( `/g`, `/t`, `/u`, `/a`, `/k` ): a byte, the number of columns; of every column a byte of its kind ( 0 a number, 1 a date
as Excel counts days, 2 a text ), a byte of length and the name in UTF-8; then the rows to the end. A number or a date
is a float64 LE ( NaN: none ), a text is a uint16 LE of length and UTF-8.

## Who is who

The **gateway** is a two-way proxy between the cable of the instrument and WebSockets. It reads every pack that passes,
both ways, with the generated receivers, and passes the bytes on as they are. So it knows where each pack ends:

- a page that joins is given the link id and then the stream from the beginning of a pack; while no captures arrive, the
  last ones it has seen;
- a page that falls behind loses only the captures and stream data that newer ones replace;
- the messages of several pages never mix in the instrument, and what comes from the local network is checked pack by
  pack ( [above](#in-the-local-network) );
- bytes that do not parse end the session, and so does an instrument that answers nothing: the gateway opens it anew.

To a VDS3102 it also speaks itself: it answers the keep-alive pulses and tells the addresses of its computer, and it
hears the instrument's names in the network and whether its network link is encrypted.

A [Blue Pill](../../STM32F103/README.md#turbo-for-one-capture-at-a-time) takes its Turbo captures only while its USB is
silent. The gateway holds the cable, so it gives the pauses: it reads in the packs that a capture is asked above the
rates of the normal clock, and rests the line then. The page needs nothing of its own for it.

All other programs are **viewers**: the web page a person looks at, the AI access, the recorder. They share one
instrument. What one of them changes is changed for all, and every one of them is told.

## A chat that cannot run code: MCP

An AI that can run code uses `adhocscope` and writes scripts: that is the main way, and the data stays on the computer.
A chat that has only a browser and nowhere to run code uses the MCP server, which every gateway has at `/m`. It has one
tool, `c`, with one string: a command of `adhocscope` by its code, with its arguments ( `l`, `se span=10ms`, `c` ),
several lines ( at most 32 ) for several commands in order; the argument named `command` or `cmd` is taken as `c` too. `h` lists the codes, `h <code>` tells all of one. Three codes are of this
server alone:

```
fg [name] [from=n]     the folder of the captures, for who has no file system: what it holds, a text file of it, and a
                       link the person downloads any file by
fp <name>              writes a small text file from the lines after the first: rules of vf, the specification of pb,
                       a .csv ( .rules .spec .csv .txt .md .cal .note )
wj [number] [cancel]   a command that takes longer than 25 s answers with the lines done, the line that runs, how long
                       it may still wait, and a number; this gets the rest ( no number: of the running one ), cancel ends
                       a waiting line ( sh, jw, w ) and drops the lines after it
```

A file that a command made comes with its answer ( a picture as an image ) and is a resource of the protocol. Numbers go
as text through the model, so large amounts of data are handled poorly this way. `tp` lists the recordings of the gateway.

**What an AI is told on connecting.** Both ways start with `h guide`: what the instrument is, how it takes data, what
costs time, the usual tasks, what stops it and what to do about errors; then `l`, then `h <code>`. The server says so
in its instructions and names the instrument there. A command also tells, in a `NOTE:` line, what was changed on the
instrument since the one before by the person or another program ( where the driver can list its settings ): an MCP
command and a line of `ai` go by what the process kept, a command line of its own by `captures/seen-<instrument>.txt`.
What is of one instrument alone is the `Notes` of its driver; the rest of `h guide` is common.

A program on this computer connects to `http://127.0.0.1:8510/m`: no secret and no switch. A program that starts its
servers itself ( Claude Desktop ) starts `adhocscope mc`, which passes the messages to the gateway that runs.

**A chat on the internet** comes to the server for outside. It is switched on in the web page of the viewer, and nowhere
else: the **AI** key of its top line ( **AI in a browser: access by a secret link (MCP)** ). There the secret, the port and the local
network are set; the gateway keeps them over a restart. A person does this; a program or an AI on the computer should ask
them.

```
adhocscope gw device=<port> page=<AdHocScope.html>        then switch the access on in the web page
cloudflared tunnel --url http://127.0.0.1:8512            in a second window
```

The chat gets the link the web page puts together, `https://random-words.trycloudflare.com/<secret>/`. The whole guide,
with a check after each step: [docs/MCP.md](../../docs/MCP.md).

**The link with the secret is a password.** Whoever has it controls everything the gateway does, including what writes
into the memory of the instrument, and nothing is asked at the computer. Everything the chat reads goes to the servers of
its provider. Files are the exception: a chat from outside names them only inside the folder of the captures
( `captures/` ).

## The recorder and `tp`

The recorder writes what the instrument sends into `captures/<name>.adh`, in the folder it was started in (or
`SCOPE_DATA`). Any viewer orders it, and it goes on after that viewer is gone.

```
tp                                   the recordings, and the one being made
ts [name] [seconds=] [rate=]         record from now on; no name: the date and the time. It records what runs:
                                     captures, or the stream; rate= starts the stream first ( sm off ends it )
tx                                   stop recording
tv <name> [from= to= cols=]          a look into a recording: its captures a row each, or the shape of its stream
tt <name> [save=tape]                a copy as a kept capture: then m, wv, f, ua, la name=<save>
tw [name] [save=] [from= to=]        a workbook of Excel, ready to read; no name: the newest recording
tq [name] [samples] [from= to= rows=]   the query of Power Query for Excel; no name: the newest recording
```

It is passive. A stream that runs is recorded as a stream; otherwise the captures are. Only when nobody had asked for
captures does it ask. A recording is of one kind: when another viewer starts, changes or ends the stream, the recording
ends and the viewers are told why. A stopped trigger (`single` that fired, `stop`) gives nothing to record.

The recordings over HTTP, on the computer of the recorder:

```
http://127.0.0.1:8511/r/<name>          the data file
http://127.0.0.1:8511/x/<name>          a workbook of Excel, ready to read ( or: tw <name> )
http://127.0.0.1:8511/q/<name>          a query for Excel ( or: tq <name> ): paste it into Power Query
                                              ( Data > Get Data > Blank Query > Advanced Editor ); it loads binary
                                              tables, so the settings of the computer change nothing
http://127.0.0.1:8511/q                 the same for the newest recording, whichever it is at a Refresh
http://127.0.0.1:8511/x                 the workbook of the newest recording
```

The workbook is made by the recorder itself; no spreadsheet program takes part. Its first sheet, **Overview**, has the
instrument, when it was recorded, the sample rate and the time span, a table of the inputs ( lowest, highest, mean, RMS,
peak to peak, frequency, duty ) and of the logic lines, the signal and the whole recording drawn, and how the instrument
was set when the recording began. **Summary** has equal parts of the time, **Samples** every sample ( over several
sheets when one does not take them ). `date=` ( `ymd`, `dmy.`, `dmy/`, `mdy/` ) and `hours=` ( `24`, `12` ) say how
days and times are written; without them as the computer of the recorder writes them.

## The instrument of this moment in Excel

The recorder also gives Excel what the instrument shows now. On the web page: **Save and open → Live data in Excel**, then
what, how many rows, how often, and **Excel**. The workbook carries its query inside: press **Enable Content** once, and it
asks again as it opens and every so many minutes while it is open ( **Data → Refresh All** asks at once ). Excel does not
refresh a query oftener than once a minute.

```
http://127.0.0.1:8511/w?what=signal&rows=2000&every=1      the last capture: the signal, the measurements, the settings
http://127.0.0.1:8511/w?what=trend&rows=3600&every=1       the measurements over time, a row a second at most
http://127.0.0.1:8511/p?what=signal                        the query alone, to paste into Power Query
```

`date=` and `hours=` as above. The instrument is read only while somebody asks: ten minutes without a request and the
recorder lets it go, with the history of the trend.

## Excel for the person

When the person wants the data, tell them the steps that fit ( Excel 2016 or later ).

**Live, read again by itself** - Excel on the computer of the gateway, the gateway started as `adhocscope gw`:
1. Get the workbook, one of: they open `http://127.0.0.1:8511/w?what=signal` in a browser ( it downloads ); they press
   Save and open → Live data in Excel → Excel on the page of the gateway; or you run `ex` and give them the path.
2. They open it, press Enable Editing if asked, then Enable Content.
3. Sheets: Live ( measurements ), Data ( samples ), Settings. Excel reads anew every minute while the file is open
   ( `every=` minutes, 1 the least; at once: Data → Refresh All ).
`what=trend`: the measurements over time; `rows=` how many. Into a workbook of theirs: `http://127.0.0.1:8511/p?what=signal`
is the query; Data → Get Data → From Other Sources → Blank Query → Advanced Editor, paste, Done.

**A file, no refresh** - `sa name.xlsx` ( the capture now ) or `ex name=kept` / `ex file=x.csv`: opens without a gateway.
A recording: `ts`, `tx`, then `tw` ( workbook ) or `tq` ( query ); the gateway with rc.

**The person is at another computer** ( you reach the gateway over MCP ): live does not reach them, the workbook asks
127.0.0.1 of the gateway's computer. Give them `sa name.xlsx` or `tw`: the reply holds a download link ( 1 h ).

## Show places to the person: `pt`

The web page draws marks on its screen. A place is a time from the trigger, a level at the probe, or both, with words
after a colon:

```
pt 1.2ms:glitch                             a moment of the last capture: the page shows that capture, marked
pt 1ms..2ms:burst 3.3V:rail                 a span of time and a level
pt 1ms..2ms/0.8V..2V:undefined              an area
pt name=fault 40us:start say="look"         on a kept capture, with a line of words
pt live 2V:threshold                        on the screen as it runs
pt off                                      take the marks off
nt the generator is on 1 kHz now            a line of words on the page
```

A command that finds places marks them itself with `mark=on` (`h analysis`). The marks reach the pages that are open
at that moment.

## What the person shows you: `sh`

The key **Show to AI** of the page ( in **Save and open** ) sends what is on the screen, with the places marked there
and the words typed. `sh` waits for it (`wait=` seconds, 120 by default) and keeps the capture as `shown` (`save=` for another
name). The long-running `ai` also keeps what was shown while it was busy: there `sh` without `wait=` gives the last.

## The long-running AI access

`adhocscope ai` reads a command a line (`se mode=a1 rate=1M`, `c`, `sh wait=300`; "quotes" keep words together).
Every answer ends with a line `[0]`, `[1]` (failed: the reason is above) or `[2]` (a check found a difference). `q`
ends the process.

## From a script

A script is one file, run by `dotnet run script.cs` from a folder inside the repository (its `nuget.config` names the
place of one package):

```csharp
#:project <AdHocScope>/common/tool/AdHocScope.csproj
using AdHocScope;

using var scope = Instrument.Open();                       // or Open("127.0.0.1:8510")
var c = scope.Capture(new() { Mode = "one", Rate = 1e6 });

scope.TapeStart("night");                                  // the recorder goes on after the script ends
scope.TapeStop();
scope.TapeGet("night", save: "n");  var n = scope.Load("n");
string m = scope.TapeExcel("night");                         // the query that gives it to Excel

scope.Point([new Spot(From: 1.2e-3, Text: "glitch")], "look here", c);
var shown = ((ITalk)scope).Shown(wait: 120);               // what the person showed; null: nothing
```

## For who writes a viewer

The packs on `/v` are those of the connection `DataFile` of the description
([../protocol/AdHocScope.cs](../protocol/AdHocScope.cs)), not framed, whole packs in every WebSocket message. A sender
does not receive its own.

| Who | Sends | Answer |
|:--|:--|:--|
| any viewer | `Record` | the recorder: `Recording` with a name, or `Problem` |
| any viewer | `StopRecording` | the recorder: `Recording` without a name |
| any viewer | `ListRecordings` | the recorder: `Recording` (its port; a name if one runs), then `Recordings` |
| the recorder | `Recording` | at the start, each second, at the end; also when it joins the viewers |
| the recorder | `Problem`, then `Recording` without a name | a recording it had to end by itself |
| the AI | `Note`, `by` = `AI` | a mark (`from_s`, `to_s`, `low_v`, `high_v`), or words (none of them). One `Note` with empty words and no mark: take the marks off |
| the AI | one message: `Signature`, `Passport`, `Capture` or the parts of a stream, `Note` ... | a capture to show, with the marks |
| a person's page | one message: `Signature`, `Passport`, the captures or stream shown, `Note` ... | what `sh` takes; the last pack is a `Note` |

On `/i`: the first byte is the id of the link of the instrument, the packs behind it follow one another with nothing
around them. Send whole packs in every message. All viewers receive every answer and every capture, so a viewer
takes the settings from what arrives, not from what it sent. Do not send `Subscription.frames = false` and do not end a
stream you did not start: another viewer may be reading.
