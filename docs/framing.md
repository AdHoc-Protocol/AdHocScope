# AdHoc framing has a price

AdHoc can put every pack in a frame: the mark `0xFF`, the bytes of the pack and their CRC-32C, in blocks that contain no
`0xFF` (`Connection.Transmitter.Framing` and `Connection.Receiver.Framing`). It is two lines of code, so it is easy to
turn on everywhere and never think about it again. AdHocScope did that, then measured what it costs, and took it out of
every link. Read this before you turn it on.

## What it costs

Measured on the Blue Pill oscilloscope (STM32F103 at 72 MHz, USB full speed): the same firmware sending the same stream,
with framing and without, with cycle counters around serialization and transport.

| | With framing | Without | |
|:--|--:|--:|:--|
| CPU cycles per byte sent | 46 | 17 | 2.7 times more |
| the same, large packs | 40 | 10 | 4 times more |
| Share of the CPU the framing alone takes at 900 kB/s | about a third | none | |
| Fastest 12-bit stream without a lost sample | 400 000 samples/s | 450 000 samples/s | |
| Firmware size | 54.3 KB | 51.8 KB | 2.5 KB of 64 KB |

The price is paid per byte, on both ends, for as long as the link runs. It grows with the speed of the link: at a few
kilobytes a second nobody notices it, at the speed of a data stream it decides what the instrument can do.

There are costs that no counter shows:

- A third layer to keep the same in every language: here C, C#, TypeScript and a Rust version of its own.
- More ways to be wrong. A hand-written framer in one of our scripts appended one empty block too many; the receiver
  reported distorted bytes although no byte of data was lost.
- On USB, TCP, WebSocket and Bluetooth the link already checks and resends. The framing repeats work that is done.

## What it buys

A plain stream has no marks. One byte lost, added or changed, and the receiver reads everything after it wrongly. The
parser notices much of this by itself, because sooner or later it meets a pack that does not exist. We damaged a recorded
stream 2000 times for each kind of fault:

| Fault | Without framing | With framing |
|:--|:--|:--|
| A byte lost, a byte added, 64 bytes lost | always noticed, but in 94–97 % of cases only after a damaged pack was already delivered | noticed at once, nothing wrong delivered |
| One bit flipped | 97 % **never noticed**: wrong data | noticed, nothing wrong delivered |
| What is lost | the session: the stream starts again | about one pack, the stream goes on |

So without framing you give up two things: silent bit errors go through, and one error costs a restart, not one pack.

## How AdHocScope works without it

- **A session begins on a signal of the line, not in the stream**: the DTR line of a serial port, a break on a UART, the
  open request of a USB device. At that moment the instrument drops everything it had queued, then sends the one byte
  that names its link. Not one byte of an earlier session may follow it: there is no mark to find the way back.
- **Bytes that do not parse end the session.** The side that sees them starts over; nothing guesses where the next pack
  begins.
- **What must be exact has its own check from end to end**: a firmware image carries the CRC of the whole image and is
  checked before it is written.
- **The gateway parses.** A viewer may join at any moment and a slow one has to skip data, so somebody has to know where
  packs end. The gateway reads them with the generated receivers and forwards the bytes themselves, untouched. This runs
  on the computer, where the cost does not matter.

## When you need framing

Use it when the above cannot be done:

- the sender transmits all the time and cannot be told to start over (a one-way line, a broadcast on RS-485, a radio
  modem);
- the line loses or changes bytes often enough that restarting the session is worse than dropping a pack;
- a silently wrong value is unacceptable and the link itself checks nothing (a bare noisy UART), and you do not protect
  the packs another way.

Otherwise leave it out. And before you decide, measure on your own hardware: the numbers above took an evening.
