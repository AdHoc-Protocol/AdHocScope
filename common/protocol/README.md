# One protocol and one data file for every instrument

`AdHocScope.cs` describes them: the viewer is one host, every instrument is another, and each instrument's connection to the
viewer carries only the packs that instrument has. The firmware of all 13 instruments and the one viewer are built from it.

**Each instrument keeps its own packs**, declared inside its host: its link to the viewer carries what it always sent and
received. Packs and enums that several instruments have word for word are declared once, before the hosts. The data file
has packs of its own, wide enough for every instrument.

**A new instrument** is a host with its packs and a link to the viewer, at the end of `AdHocScope.cs`, and that link in
the list of `ViewerPort`. It does not change the data file.

**One port for every instrument.** `ViewerPort` is a multiplexer of all the links. An instrument opens a session with one
byte, the `MUX_ID` of its link, and the viewer takes the connection of that link: it knows who is there before the first
pack, whatever cable brought it. [port.ts](../typescript/core/port.ts) does that in the viewer
( `node common/typescript/test/port.test.mjs` ). Every firmware and the viewer speak so.

**What an instrument can** is declared as constants of the viewer, a set per instrument: `Viewer.Instruments.DSO510`
and so on: inputs, ranges, time bases, records, trigger, generator, meter, keys. The viewer knows the instrument by its
link, so a connected instrument need not tell these things, and it does not carry them: the constants are declared in the
viewer's host and reach the viewer alone. A new instrument adds its set there. [common/tool](../tool/README.md) shows
them: `adhocscope instruments DSO510`.

**Types** are as narrow as the values: a number of TypeScript rather than a `BigInt` ( `longJS`, `ulongJS`, a `[MinMax]`
within 53 bits ), `[Decimal]` where it is smaller and exact enough.

- A data file (`.adh`) starts with `Signature`: the instrument, the viewer made for it, the format number. Its fields
  never change, so a viewer of any version can say whose a file is and what opens it.
- `Passport` follows: what the instrument the data was taken with can, so that a viewer of a file builds its controls.
- The data packs say themselves what their numbers mean: channel, volts of a code, code of 0 V, times.

**The format number** is `FORMAT` in the description. After any change that changes the bytes:

```shell
node common/protocol/format.mjs          # fails when FORMAT did not go up
node common/protocol/format.mjs --write  # records the new one in format.lock
```

**The code**: `AdHocAgent AdHocScope.cs` here (it needs the generator, see [Get the code and build](../../README.md#get-the-code-and-build)). Reading and writing the file:
`common/typescript/core/files.ts`, its test: `node common/typescript/test/files.test.mjs`. In C#, with no instrument:
[common/tool](../tool/README.md).
