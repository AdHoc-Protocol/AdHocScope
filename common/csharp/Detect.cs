// What runs on several lines at once: which of them is the clock, which the data and the select, and the protocol by
// its name - SPI, I2S, USB, PS/2, SWD, JTAG, MDIO, Wiegand, I2C. Told only when the lines themselves leave no doubt,
// else nothing: a guess is worse than silence. The tests of the web viewer ( viewer/page/detect.ts ), JTAG apart: a change
// there is a change here. Pure.

namespace AdHocScope;

/// <summary>A wire of a bus that was told: its name on the bus, the key the command takes it by, the source.</summary>
public sealed record BusWire(string Name, string Key, string Source);

/// <summary>A bus told from the lines. Id - the command that reads it. Mode - of SPI.</summary>
public sealed record BusFound(string Id, string Name, BusWire[] Wires, int? Mode = null)
{
    /// <summary>The command that reads this bus, with its wires.</summary>
    public string Command => Codes.Of(Id) + " " + string.Join(' ', Wires.Select(w => $"{w.Key}={w.Source}")) + (Mode is { } m ? $" mode={m}" : "");

    public override string ToString() => Name + string.Concat(Wires.Select(w => $" · {w.Name} {w.Source}"));
}

public static class Detect
{
    /// <summary>The buses that run on the lines, the surest first, no line in two of them. Empty: none can be told.
    /// sources: logic lines, inputs or expressions; none given - every logic line and every input of the capture.</summary>
    public static BusFound[] Buses(Capture c, params string[] sources)
    {
        var (lines, names) = Read(c, sources);
        if (lines.Length < 2)
            return [];
        return [.. Find(lines, c.Count, c.Rate).Select(f => Told(f, names))];
    }

    /// <summary>A clock and what goes by it, whatever the protocol, of the lines that are in none of the buses given:
    /// such a line is not a serial line of its own, though it may read like one.</summary>
    public static (string Clock, string Data)[] Pairs(Capture c, string[]? sources = null, BusFound[]? buses = null)
    {
        var (lines, names) = Read(c, sources ?? []);
        var taken = (buses ?? []).SelectMany(b => b.Wires.Select(w => w.Source)).ToHashSet();
        var found = new List<(string, string)>();
        var seen = new HashSet<(int, int)>();
        for (var line = 0; line < lines.Length; line++)
        {
            if (lines[line].At.Length < 2 || taken.Contains(names[line]))
                continue;
            if (Bond(lines, line, c.Count) is var (clock, other) && !taken.Contains(names[clock]) && !taken.Contains(names[other]) &&
                seen.Add((Math.Min(clock, other), Math.Max(clock, other))))
                found.Add((names[clock], names[other]));
        }
        return [.. found];
    }

    /// <summary>The sources a capture offers: the logic lines, then the inputs.</summary>
    internal static string[] Sources(Capture c) =>
        [.. Enumerable.Range(0, c.Logic != null ? c.LogicLines : 0).Select(i => $"d{i}"), .. c.Channels.Select(x => x.Name)];

    static (Track[] Lines, string[] Names) Read(Capture c, string[] sources)
    {
        var names = sources.Length > 0 ? sources : Sources(c);
        return ([.. names.Select(n => new Track(Bus.AsLine(c[n])))], names);
    }

    static BusFound Told(Candidate f, string[] names)
    {
        var (name, wires) = f.Id switch
        {
            "spi" => ("SPI", new[] { ("CLK", "clk"), ("MOSI", "mosi"), ("MISO", "miso"), ("CS", "cs") }),
            "i2s" => ("I²S", [("SCK", "clk"), ("WS", "ws"), ("SD", "data")]),
            "swd" => ("SWD", [("SWCLK", "clk"), ("SWDIO", "dio")]),
            "jtag" => ("JTAG", [("TCK", "tck"), ("TMS", "tms"), ("TDI", "tdi"), ("TDO", "tdo")]),
            "usb" => ("USB LS", [("D+", "dp"), ("D−", "dm")]),
            "ps2" => ("PS/2", [("CLK", "clk"), ("DATA", "data")]),
            "mdio" => ("MDIO", [("MDC", "mdc"), ("MDIO", "mdio")]),
            "wiegand" => ("Wiegand", [("D0", "d0"), ("D1", "d1")]),
            _ => ("I²C", [("SCL", "scl"), ("SDA", "sda")]),
        };
        return new BusFound(f.Id, name, [.. f.Pins.Select((pin, i) => (pin, i)).Where(x => x.pin >= 0).Select(x => new BusWire(wires[x.i].Item1, wires[x.i].Item2, names[x.pin]))],
            f.Id == "spi" ? f.Mode : null);
    }

    // ------------------------------------------------------------------------------------------- the lines

    /// <summary>A line as its states and its changes: the level before the first change and the samples it turns at.</summary>
    internal sealed class Track
    {
        public readonly bool[] Bits;
        public readonly int First;
        public readonly int[] At;

        public Track(bool[] bits)
        {
            Bits = bits;
            First = bits.Length > 0 && bits[0] ? 1 : 0;
            var at = new List<int>();
            for (var i = 1; i < bits.Length; i++)
                if (bits[i] != bits[i - 1])
                    at.Add(i);
            At = [.. at];
        }

        /// <summary>How many changes are at or before a sample.</summary>
        public int Past(int i)
        {
            int low = 0, high = At.Length;
            while (low < high)
            {
                var mid = low + high >> 1;
                if (At[mid] <= i) low = mid + 1;
                else high = mid;
            }
            return low;
        }

        public int Level(int i) => First ^ Past(i) & 1;
        /// <summary>The level the line has after its change k.</summary>
        public int After(int k) => First ^ (k + 1) & 1;

        int? period;
        /// <summary>The samples from a change to the next one the same way, the middle one.</summary>
        public int Period
        {
            get
            {
                if (period is { } known)
                    return known;
                var v = new int[Math.Max(0, At.Length - 2)];
                for (var i = 0; i < v.Length; i++)
                    v[i] = At[i + 2] - At[i];
                Array.Sort(v);
                return (period = v.Length > 0 ? v[v.Length >> 1] : 0).Value;
            }
        }

        int[]? falls;
        public int[] Falls => falls ??= [.. At.Where((_, k) => After(k) == 0)];

        public bool ClockKnown;
        public Clock? Beat;
    }

    // samples from the change of the clock before sample i, or at it, to i
    static double Lag(Track c, int i) => c.Past(i) is var n and > 0 ? i - c.At[n - 1] : double.PositiveInfinity;

    /// <summary>A run of even beats: its first and last change; Whole: the line was quiet before and after within the record.</summary>
    internal sealed record Burst(int From, int To, bool Whole);
    internal sealed record Clock(int Period, List<Burst> Bursts);

    // a line that beats evenly, in one run or in several
    static Clock? Beats(Track t, int length)
    {
        if (t.ClockKnown)
            return t.Beat;
        t.ClockKnown = true;
        var at = t.At;
        if (at.Length < 16)
            return null;
        var period = t.Period;
        var half = period / 2.0;
        if (half < 2)
            return null; // too few samples a beat to tell on which side of it the data turn
        var split = Math.Max(period * 0.75, half + 1);
        var bursts = new List<Burst>();
        var uneven = 0;
        for (int i = 1, from = 0; i <= at.Length; i++)
        {
            if (i < at.Length && at[i] - at[i - 1] <= split)
            {
                if (at[i] - at[i - 1] < half * 0.5 - 1)
                    uneven++;
                continue;
            }
            var to = i - 1;
            bursts.Add(new Burst(from, to, at[from] - (from > 0 ? at[from - 1] : 0) > split && (i < at.Length ? at[i] : length) - at[to] > split));
            from = i;
        }
        return t.Beat = uneven > at.Length * 0.05 ? null : new Clock(period, bursts);
    }

    // ------------------------------------------------------------------------------------------- the protocols

    // the changes stand at even distances, give or take a sample
    static bool Even(int[] at)
    {
        int low = int.MaxValue, high = 0;
        for (var i = 1; i < at.Length; i++)
        {
            var apart = at[i] - at[i - 1];
            low = Math.Min(low, apart);
            high = Math.Max(high, apart);
            if (high - low > 2)
                return false;
        }
        return true;
    }

    /// <summary>The lower the rank and the higher the score, the surer. Pins: the line of each wire, -1 - not there.</summary>
    sealed record Candidate(string Id, int[] Pins, int Rank, int Score, int Mode = 0);

    // SCL and SDA: SDA turns while SCL is high only to start and to stop a message, between two such turns the clock
    // rises nine times a byte and once more, and no byte goes on after one that was not acknowledged
    static Candidate? I2c(Track[] lines, int scl, int sda)
    {
        Track c = lines[scl], d = lines[sda];
        // turns at even distances are a divider of the clock or a wave in step with it, not data
        if (c.At.Length < 18 || d.At.Length < 2 || d.At.Length >= 4 && Even(d.At))
            return null;
        var soon = c.Period / 4.0 + 1;
        bool open = false, seen = false, rested = false;
        int rises = 0, within = 0, addressed = 0, late = 0, nak = 0, good = 0, data = 0; // nak: the beat of the byte that was not acknowledged
        for (int i = 0, j = 0; i < c.At.Length || j < d.At.Length;)
        {
            int ci = i < c.At.Length ? c.At[i] : int.MaxValue, dj = j < d.At.Length ? d.At[j] : int.MaxValue;
            if (ci <= dj) // the clock turns, maybe with the data set in the same sample
            {
                if (ci == dj)
                {
                    if (open) within++;
                    j++;
                }
                if (rested)
                    return null; // between a stop and the next start the clock does not turn
                if (c.After(i) != 0 && open && ++rises % 9 == 0)
                {
                    if (nak != 0)
                        return null;
                    if (d.Level(ci) != 0)
                        nak = rises;
                }
                i++;
                continue;
            }
            if (c.Level(dj) == 0)
            {
                if (open)
                {
                    within++;
                    if (rises < 8) addressed++;
                    if (Lag(c, dj) > soon) late++;
                }
                j++;
                continue;
            }
            var start = d.After(j++) == 0;
            if (open)
            {
                if (rises < 10 || rises % 9 != 1)
                    return null; // a message is whole bytes, each with its acknowledge
                good++;
                data += within;
            }
            else if (!start && seen)
                return null; // a stop on a resting bus
            seen = true;
            open = start;
            rested = !start;
            rises = within = addressed = late = nak = 0;
        }
        if (good > 0 && data >= 2)
            return new Candidate("i2c", [scl, sda], 3, good);
        // one message that goes on past the capture: its start and two bytes or more and, with no stop to vouch for it, an
        // address that turns the data twice at least and the data set soon after the clock fell
        if (good == 0 && open && rises >= 19 && within >= 4 && addressed >= 2 && late == 0)
            return new Candidate("i2c", [scl, sda], 6, rises);
        return null;
    }

    // CLK, MOSI, MISO, CS: the clock beats in whole bytes, the data turn on one side of it, the select, if there is one,
    // frames the bytes. Which data line is MOSI the signal does not say: the lower one is taken.
    static Candidate? Spi(Track[] lines, int clk, int length)
    {
        var c = lines[clk];
        if (Beats(c, length) is not { } beat)
            return null;
        var spans = beat.Bursts.Select(b => (From: c.At[b.From], To: c.At[b.To])).ToArray();
        var whole = beat.Bursts.Where(b => b.Whole).ToArray();
        if (whole.Length == 0)
            return null;
        // the select: quiet during every run of the clock, at one level, with whole windows around runs; of several such
        // lines the one that stands closest around the runs
        var cs = -1;
        var slack = double.PositiveInfinity;
        var windows = new List<(int From, int To)>();
        for (var s = 0; s < lines.Length; s++)
        {
            var d = lines[s];
            if (s == clk || d.At.Length == 0 || d.At.Length > 2 * spans.Length + 2)
                continue; // it turns twice a run at most
            var active = d.Level(spans[0].From);
            if (spans.Any(p => d.Level(p.From) != active || d.Past(p.From) != d.Past(p.To - 1)))
                continue;
            var around = new List<(int, int)>();
            double spare = 0;
            for (var k = 0; k + 1 < d.At.Length; k++)
            {
                if (d.After(k) != active)
                    continue;
                var inside = spans.Where(p => p.From >= d.At[k] && p.To <= d.At[k + 1]).ToArray();
                if (inside.Length == 0)
                    continue;
                around.Add((d.At[k], d.At[k + 1]));
                spare += d.At[k + 1] - d.At[k] - (inside[^1].To - inside[0].From);
            }
            if (around.Count > 0 && spare / around.Count < slack)
            {
                cs = s;
                slack = spare / around.Count;
                windows = around;
            }
        }
        if (cs >= 0)
        {
            foreach (var (from, to) in windows) // 8 beats are 16 changes
            {
                var changes = c.Past(to) - c.Past(from);
                if (changes == 0 || changes % 16 != 0)
                    return null;
            }
        }
        else if (whole.Any(b => (b.To - b.From + 1) % 16 != 0))
            return null;
        var idle = c.After(whole[0].From) ^ 1;
        if (whole.Any(b => c.After(b.From) == idle))
            return null; // the clock rests at one level
        // the data lines: within the runs of the clock they turn at one level of it, once a beat at most
        var turns = new List<(int Line, int[] At)>();
        for (var s = 0; s < lines.Length; s++)
        {
            if (s == clk || s == cs)
                continue;
            var d = lines[s];
            var at = new int[2];
            var last = -1;
            bool twice = false, late = false;
            var within = 0;
            foreach (var (from, to) in spans)
            {
                for (var k = d.Past(from - 1); k < d.At.Length && d.At[k] <= to && !twice && !late; k++)
                {
                    var changes = c.Past(d.At[k]);
                    late = Lag(c, d.At[k]) > beat.Period / 4.0 + 1;
                    twice = changes == last;
                    last = changes;
                    at[c.Level(d.At[k])]++;
                    within++;
                }
                if (twice || late)
                    break; // no data line: the rest of it says nothing more
            }
            if (twice || late)
                continue;
            // while the bus rests - not selected, or with no select far from the runs - a data line is at rest too, but for a
            // turn now and then: one that goes on as it does within the runs is another's line
            var selected = cs >= 0 ? lines[cs].Level(spans[0].From) : 0;
            var outside = d.At.Count(i => cs >= 0 ? lines[cs].Level(i) != selected : spans.All(p => i < p.From - beat.Period || i > p.To + beat.Period));
            if (outside > within / 2.0 + 1)
                continue;
            if (!(at[0] > 0 && at[1] > 0) && within >= 2)
                turns.Add((s, at));
        }
        int Sum(int at) => turns.Sum(t => t.At[at]);
        var side = Sum(0) >= Sum(1) ? 0 : 1;
        var data = turns.Where(t => t.At[side] > 0).Select(t => t.Line).ToArray();
        if (data.Length is 0 or > 2 || Sum(side) < (cs >= 0 ? 3 : 6))
            return null;
        var mode = side != 0 ? idle != 0 ? 2 : 1 : idle != 0 ? 3 : 0;
        var (mosi, miso) = (data[0], data.Length > 1 ? data[1] : -1);
        // at least one byte is read with these wires
        var words = new ushort[length];
        for (var i = 0; i < length; i++)
            words[i] = (ushort)((c.Bits[i] ? 1 : 0) | (lines[mosi].Bits[i] ? 2 : 0) | (miso >= 0 && lines[miso].Bits[i] ? 4 : 0) | (cs >= 0 && lines[cs].Bits[i] ? 8 : 0));
        if (Decoders.Spi(words, 0, 1, miso >= 0 ? 2 : null, cs >= 0 ? 3 : null, mode).Transfers.Count == 0)
            return null;
        return new Candidate("spi", [clk, mosi, miso, cs], 5, Sum(side) + (cs >= 0 ? 1000 : 0), mode);
    }

    // SCK, WS, SD: a clock without a pause, the word select turns every 16, 24 or 32 beats, both it and the data turn as
    // the clock falls
    static Candidate? I2s(Track[] lines, int sck, int length)
    {
        var c = lines[sck];
        if (c.At.Length < 64 || Beats(c, length) is not { } beat || beat.Bursts.Count != 1)
            return null;
        bool OnFalls(Track d) => d.At.All(i => c.Level(i) == 0);
        for (var ws = 0; ws < lines.Length; ws++)
        {
            var w = lines[ws];
            if (ws == sck || w.At.Length < 3 || !OnFalls(w))
                continue;
            var bits = (c.Past(w.At[1]) - c.Past(w.At[0])) / 2.0;
            if (bits != 16 && bits != 24 && bits != 32 || w.At.Where((v, i) => i > 0 && c.Past(v) - c.Past(w.At[i - 1]) != 2 * bits).Any())
                continue;
            for (var sd = 0; sd < lines.Length; sd++)
            {
                var d = lines[sd];
                if (sd == sck || sd == ws || d.At.Length < 8 || !OnFalls(d))
                    continue;
                var apart = d.At.Skip(1).Select((v, i) => c.Past(v) - c.Past(d.At[i])).ToArray();
                // data that turn at even distances are a divider of the clock, not samples of anything
                if (apart.Contains(0) || apart.All(n => n == apart[0]))
                    continue;
                if (I2sWords(c.Bits, w.Bits) >= 2)
                    return new Candidate("i2s", [sck, ws, sd], 4, d.At.Length);
            }
        }
        return null;
    }

    // the words of a standard I2S line: one begins one clock after the word select turns
    static int I2sWords(bool[] sck, bool[] ws)
    {
        var side = -1;
        var bits = 0;
        var whole = false;
        var found = 0;
        foreach (var i in Bus.Turns(sck, true))
        {
            var now = ws[i] ? 1 : 0;
            if (side < 0) side = now;
            bits++;
            if (now == side)
                continue;
            if (whole && bits is > 1 and <= 32)
                found++;
            side = now;
            bits = 0;
            whole = true;
        }
        return found;
    }

    static readonly string[] DpRead = ["IDCODE", "CTRL/STAT", "RESEND", "RDBUFF"], DpWrite = ["ABORT", "CTRL/STAT", "SELECT", "reserved"];

    // the words of SWD as the viewer reads them
    static List<(int From, int To, string Text, string Short, bool Bad)> SwdWords(bool[] clk, bool[] dio)
    {
        var edge = Bus.Turns(clk, true);
        var b = edge.Select(i => dio[i - 1] ? 1 : 0).ToArray();
        var found = new List<(int, int, string, string, bool)>();
        uint Take(int from, int n)
        {
            uint v = 0;
            for (var i = 0; i < n; i++)
                v |= (uint)b[from + i] << i;
            return v;
        }
        for (var i = 0; i + 8 < b.Length;)
        {
            var ones = 0;
            while (i + ones < b.Length && b[i + ones] == 1)
                ones++;
            if (ones >= 50)
            {
                found.Add((edge[i], edge[i + ones - 1], "line reset", "RESET", false));
                i += ones;
                continue;
            }
            // start, APnDP, RnW, A2, A3, parity, stop, park
            int start = b[i], ap = b[i + 1], rnw = b[i + 2], a2 = b[i + 3], a3 = b[i + 4], parity = b[i + 5], stop = b[i + 6], park = b[i + 7];
            if (!(start == 1 && stop == 0 && park == 1 && (ap ^ rnw ^ a2 ^ a3) == parity))
            {
                i++;
                continue;
            }
            if (i + 12 > b.Length)
                break;
            var ack = Take(i + 9, 3);
            var at = a2 | a3 << 1;
            var reg = ap == 1 ? $"AP {at * 4:X1}" : $"DP {(rnw == 1 ? DpRead : DpWrite)[at]}";
            found.Add((edge[i], edge[i + 7], $"{reg} {(rnw == 1 ? "read" : "write")}", reg, false));
            var answer = ack == 1 ? "OK" : ack == 2 ? "WAIT" : ack == 4 ? "FAULT" : "no answer";
            found.Add((edge[i + 9], edge[i + 11], answer, answer, ack != 1));
            if (ack != 1)
            {
                i += 12;
                continue;
            }
            var data = i + (rnw == 1 ? 12 : 13); // a write gets the line back first
            if (data + 33 > b.Length)
                break;
            var v = Take(data, 32);
            var sum = System.Numerics.BitOperations.PopCount(v) & 1;
            var good = sum == b[data + 32];
            found.Add((edge[data], edge[data + 32], v.ToString("X8") + (good ? "" : " parity!"), v.ToString("X8"), !good));
            i = data + 33 + (rnw == 1 ? 1 : 0);
        }
        return found;
    }

    // SWCLK, SWDIO: transfers with their parity right that take up much of the beats of the clock
    static Candidate? Swd(Track[] lines, int clk, int io)
    {
        Track c = lines[clk], d = lines[io];
        if (c.At.Length < 90 || d.At.Length < 8)
            return null;
        // either end sets the line right after a change of the clock: a line that turns at any time has nothing to do with it
        double soon = c.Period / 8.0 + 1, most = d.At.Length * 0.05;
        for (int k = 0, off = 0; k < d.At.Length; k++)
            if (Lag(c, d.At[k]) > soon && ++off > most)
                return null;
        var good = 0;
        var told = 0;
        var reset = false;
        double beats = 0;
        foreach (var w in SwdWords(c.Bits, d.Bits))
        {
            beats += (c.Past(w.To) - c.Past(w.From - 1) + 1) / 2.0;
            reset |= w.Text == "line reset";
            if (w.Text == "no answer")
                return null; // chance finds headers, not the three bits that answer them
            if (w.Short.Length != 8)
                continue; // a word of data is eight hexadecimal digits, a mark of its parity after them
            if (w.Bad)
                return null;
            if (w.Text != w.Short)
                continue;
            good++;
            if (w.Text != "00000000" && w.Text != "FFFFFFFF")
                told++; // a resting line reads as these
        }
        return told > 0 && (good >= 2 || reset) && beats >= c.At.Length / 2.0 * 0.4 ? new Candidate("swd", [clk, io], 2, good) : null;
    }

    // CLK, DATA of a device that talks: eleven beats of 60 to 110 µs a byte, the data set while the clock is high, parity
    // and stop right
    static Candidate? Ps2(Track[] lines, int clk, int dat, int length, double rate)
    {
        Track c = lines[clk], d = lines[dat];
        if (c.At.Length < 22 || d.At.Length < 2)
            return null;
        var falls = c.Falls;
        var pause = rate * 150e-6;
        int whole = 0, other = 0;
        for (int i = 1, from = 0; i <= falls.Length; i++)
        {
            if (i < falls.Length && falls[i] - falls[i - 1] <= pause)
                continue;
            int first = falls[from], last = falls[i - 1], n = i - from;
            from = i;
            if (first <= pause || length - last <= pause)
                continue;
            var period = (last - first) / 10.0 / rate;
            if (n != 11 || period < 55e-6 || period > 110e-6)
            {
                other++; // the host asking, or a byte cut
                continue;
            }
            var moved = false; // the data moving while the clock is low: the host is the one sending
            for (var k = d.Past(first); k < d.At.Length && d.At[k] < last && !moved; k++)
                moved = c.Level(d.At[k]) == 0;
            if (moved)
                other++;
            else
                whole++;
        }
        if (whole == 0 || other * 3 > whole)
            return null;
        // every byte: its parity and stop bit
        int count = 0, lastFall = 0, damaged = 0;
        var bits = new List<int>(11);
        foreach (var i in Bus.Turns(c.Bits, false))
        {
            if (bits.Count > 0 && i - lastFall > rate * 150e-6)
                bits.Clear();
            lastFall = i;
            var b = d.Bits[i] ? 1 : 0;
            if (bits.Count == 0 && b != 0)
                continue;
            bits.Add(b);
            if (bits.Count < 11)
                continue;
            var sum = 0;
            for (var k = 0; k < 8; k++)
                sum ^= bits[1 + k];
            if ((sum ^ bits[9]) != 1 || bits[10] == 0)
                damaged++;
            else
                count++;
            bits.Clear();
        }
        return count > 0 && damaged * 4 <= count ? new Candidate("ps2", [clk, dat], 1, count) : null;
    }

    // MDC, MDIO: frames after a preamble of 32 ones that take up much of the beats of the clock
    static Candidate? Mdio(Track[] lines, int mdc, int io, int length)
    {
        Track c = lines[mdc], d = lines[io];
        if (c.At.Length < 128 || d.At.Length < 4)
            return null;
        // the preamble first, cheap to look for: the data high for 32 beats of the clock
        var preamble = d.First != 0 && c.Past(d.At[0]) >= 62;
        for (var k = 0; k < d.At.Length && !preamble; k++)
            preamble = d.After(k) != 0 && c.Past(k + 1 < d.At.Length ? d.At[k + 1] : length) - c.Past(d.At[k]) >= 62;
        if (!preamble)
            return null;
        var rises = c.At.Where((_, k) => c.After(k) != 0).ToArray();
        var b = rises.Select(i => d.Level(i - 1)).ToArray();
        int frames = 0, good = 0;
        var broken = false;
        for (int k = 0, ones = 0, end = -1; k + 32 <= b.Length; k++)
        {
            if (b[k] != 0)
            {
                ones++;
                continue;
            }
            var before = ones;
            ones = 0;
            if (!(before >= 32 || before > 0 && (before == k || end >= 0 && before == k - end)))
                continue;
            var c45 = b[k + 1] == 0;
            var op = b[k + 2] * 2 + b[k + 3];
            if (!c45 && op != 1 && op != 2)
                continue;
            var read = c45 ? op >= 2 : op == 2;
            var ok = b[k + 15] == 0 && (read || b[k + 14] != 0);
            frames++;
            if (ok && before >= 32)
                good++;
            broken |= !ok && !read; // a read nobody answers is a frame as well: a PHY is looked for at every address
            end = k + 32;
            k += 31;
        }
        if (good == 0 || broken || good < 2 && rises.Length > 66 || frames * 64 < rises.Length / 2.0)
            return null;
        return new Candidate("mdio", [mdc, io], 2, good);
    }

    // D0, D1 of a Wiegand reader: both rest high, short pulses all alike and far apart, never both at once, and a frame
    // of 26 or 34 bits with its parities right - which the lines the other way round would not have
    static Candidate? Wiegand(Track[] lines, int d0, int d1, double rate)
    {
        Track a = lines[d0], b = lines[d1];
        if (a.First == 0 || b.First == 0 || a.At.Length < 2 || b.At.Length < 2 || a.At.Length + b.At.Length < 52)
            return null;
        var pulses = new List<(int From, int To, int Bit)>();
        int narrow = int.MaxValue, wide = 0;
        foreach (var (t, value) in new[] { (a, 0), (b, 1) })
            for (var k = 0; k + 1 < t.At.Length; k += 2)
            {
                var width = t.At[k + 1] - t.At[k];
                if (width > rate * 500e-6)
                    return null;
                narrow = Math.Min(narrow, width);
                wide = Math.Max(wide, width);
                pulses.Add((t.At[k], t.At[k + 1], value));
            }
        if (wide < rate * 10e-6 || wide > 2 * narrow + 2)
            return null;
        pulses = [.. pulses.OrderBy(p => p.From)];
        if (pulses.Where((p, i) => i > 0 && p.From - pulses[i - 1].From < wide * 4).Any())
            return null;
        // the frames, as they are read: of 26 and 34 bits the parities
        var good = 0;
        var bad = 0;
        var frame = new List<int>();
        var broken = false;
        var end = 0;
        void Close()
        {
            var n = frame.Count;
            if (broken)
                bad += n > 0 ? 1 : 0;
            else if (n is 26 or 34)
            {
                if (frame.Take(n / 2).Sum() % 2 == 0 && frame.Skip(n / 2).Sum() % 2 == 1) good++;
                else bad++;
            }
            frame.Clear();
            broken = false;
        }
        foreach (var p in pulses)
        {
            if (p.To - p.From > rate * 1e-3)
            {
                Close();
                bad++;
                continue;
            }
            if (frame.Count > 0 && p.From - end > rate * 25e-3) Close();
            else if (frame.Count > 0 && p.From < end) broken = true;
            frame.Add(p.Bit);
            end = p.To;
        }
        Close();
        return good > 0 && (bad == 0 || good >= 2 && good >= bad * 2) ? new Candidate("wiegand", [d0, d1], 1, good) : null;
    }

    // D+, D- at low speed: the two are each other's opposite, and packets pass their checks
    static Candidate? Usb(Track[] lines, int dp, int dm, int length, double rate)
    {
        Track p = lines[dp], m = lines[dm];
        if (rate < 4_500_000 || p.At.Length < 8 || m.At.Length < 8)
            return null;
        var same = 0;
        for (var i = 0; i < length; i++)
            if (p.Bits[i] == m.Bits[i])
                same++;
        if (same > length * 0.2)
            return null;
        var read = Bus.UsbPackets(p.Bits, m.Bits, rate);
        // a token and data carry a sum: a handshake alone is one byte and proves little
        var checked_ = read.Count(u => u.Fault == null && u.Bytes is { } b && ((b[0] & 0xF) is 3 or 11 || b.Length == 3));
        var damaged = read.Count(u => u.Fault != null);
        return checked_ > 0 && (damaged == 0 || checked_ >= 3 && damaged * 6 <= read.Length) ? new Candidate("usb", [dp, dm], 0, checked_) : null;
    }

    // TCK, TMS, TDI, TDO: the TAP followed from a reset ( five ones on TMS ) reaches a shift of DR of whole 32 bit words,
    // and another line carries an IDCODE in the first of them - lowest bit one, a maker of JEDEC. That line is TDO, of the
    // rest the one that changes most is TDI
    static Candidate? Jtag(Track[] lines, int tck, int tms)
    {
        Track c = lines[tck], m = lines[tms];
        if (c.At.Length < 80 || m.At.Length < 3)
            return null;
        var rises = c.At.Where((_, k) => c.After(k) != 0).ToArray();
        int state = 1, ones = 0, codes = 0, tdo = -1;
        var armed = false; // a reset was seen and no shift since
        var shift = new List<int>();
        foreach (var i in rises)
        {
            var mode = m.Level(i - 1);
            if (armed && state == 4)
                shift.Add(i - 1);
            ones = mode == 1 ? ones + 1 : 0;
            state = Bus.Tap[state][mode];
            if (ones >= 5)
            {
                (state, armed) = (0, true);
                shift.Clear();
            }
            else if (state == 11)
                armed = false; // an instruction was loaded: what DR holds is no longer the IDCODE
            else if (armed && shift.Count > 0 && state != 4 && state is not (6 or 7))
            {
                armed = false;
                if (shift.Count % 32 != 0)
                    continue;
                for (var line = 0; line < lines.Length; line++)
                {
                    if (line == tck || line == tms || tdo >= 0 && line != tdo)
                        continue;
                    var id = 0u;
                    for (var k = 0; k < 32; k++)
                        id |= (uint)lines[line].Level(shift[k]) << k;
                    if ((id & 1) != 0 && id != 0xFFFFFFFF && (id >> 1 & 0x7FF) != 0 && (id >> 1 & 0x7F) != 0x7F)
                    {
                        (tdo, codes) = (line, codes + 1);
                        break;
                    }
                }
            }
        }
        if (tdo < 0)
            return null;
        var tdi = Enumerable.Range(0, lines.Length).Where(l => l != tck && l != tms && l != tdo && lines[l].At.Length > 0)
            .OrderByDescending(l => lines[l].At.Length).Select(l => (int?)l).FirstOrDefault();
        return tdi is { } t ? new Candidate("jtag", [tck, tms, t, tdo], 0, codes) : null;
    }

    static List<Candidate> Find(Track[] lines, int length, double rate)
    {
        var all = new List<Candidate>();
        void Add(Candidate? c)
        {
            if (c != null)
                all.Add(c);
        }
        var live = Enumerable.Range(0, lines.Length).Where(i => lines[i].At.Length >= 2).ToArray();
        foreach (var a in live)
        {
            Add(Spi(lines, a, length));
            Add(I2s(lines, a, length));
            foreach (var b in live)
            {
                if (a == b)
                    continue;
                Add(Usb(lines, a, b, length, rate));
                Add(Ps2(lines, a, b, length, rate));
                Add(Swd(lines, a, b));
                Add(Jtag(lines, a, b));
                Add(Mdio(lines, a, b, length));
                Add(Wiegand(lines, a, b, rate));
                Add(I2c(lines, a, b));
            }
        }
        var sorted = all.OrderBy(c => c.Rank).ThenByDescending(c => c.Score).ToList();
        var found = new List<Candidate>();
        var taken = new HashSet<int>();
        for (var i = 0; i < sorted.Count; i++)
        {
            var c = sorted[i];
            if (c.Pins.Any(taken.Contains))
                continue;
            // the same lines read as surely with the wires the other way round: which is which is not told
            var twin = sorted.Skip(i + 1).Any(o => o.Id == c.Id && o.Score == c.Score && o.Rank == c.Rank && o.Pins.All(c.Pins.Contains));
            foreach (var p in c.Pins)
                if (p >= 0)
                    taken.Add(p);
            if (!twin)
                found.Add(c);
        }
        return found;
    }

    // the pair a line is of: [ clock, other ]
    static (int Clock, int Other)? Bond(Track[] lines, int line, int length)
    {
        // how many turns of the other line go by the beats of the clock; 0: it does not go by them
        int Locked(int clk, int other)
        {
            Track c = lines[clk], d = lines[other];
            if (d.At.Length < 2 || Beats(c, length) is not { } beat)
                return 0;
            var at = new int[2];
            int inside = 0, twice = 0, last = -1;
            foreach (var b in beat.Bursts)
                for (var k = d.Past(c.At[b.From] - 1); k < d.At.Length && d.At[k] <= c.At[b.To]; k++)
                {
                    var changes = c.Past(d.At[k]);
                    if (changes == last) twice++;
                    last = changes;
                    at[c.Level(d.At[k])]++;
                    inside++;
                }
            return inside >= 6 && Math.Max(at[0], at[1]) >= inside * 0.85 && twice <= inside * 0.1 ? inside : 0;
        }
        // the other line turns only in the pauses of the clock, as a select around it does
        bool Framed(int clk, int other)
        {
            Track c = lines[clk], d = lines[other];
            if (d.At.Length < 2 || Beats(c, length) is not { } beat || d.At.Length > 2 * beat.Bursts.Count + 1 || !beat.Bursts.Any(b => b.Whole && b.To - b.From >= 15))
                return false;
            var active = d.Level(c.At[beat.Bursts[0].From]);
            return beat.Bursts.All(b => d.Level(c.At[b.From]) == active && d.Past(c.At[b.From]) == d.Past(c.At[b.To]));
        }
        // of several partners the one that goes by the beats the most: a wave in step with the clock by chance turns seldom
        (int, int)? pair = null;
        var most = 0;
        for (var other = 0; other < lines.Length; other++)
        {
            if (other == line)
                continue;
            int leads = Locked(line, other), follows = Locked(other, line), score = Math.Max(Math.Max(leads, follows), Framed(line, other) ? 1 : 0);
            if (score > most)
            {
                most = score;
                pair = follows > leads ? (other, line) : (line, other);
            }
        }
        return pair;
    }

    // ------------------------------------------------------------------------------------------- for the command

    /// <summary>detect [sources]: what was told, with the command that reads each bus.</summary>
    internal static Report Told(Capture c, string[] sources, bool another = false)
    {
        var names = sources.Length > 0 ? sources : Sources(c);
        var report = new Report();
        if (names.Length < 2)
            return another ? report : report.Line($"de: nothing proven on {string.Join(' ', names)} ( no link with a check sum; buses of several lines take two sources ): id {string.Join(' ', names)} tells what it looks like");
        var buses = Buses(c, names);
        report.Line($"de over {string.Join(' ', names)}: {(buses.Length == 0 ? "no bus of several lines told" : $"{buses.Length} {(buses.Length == 1 ? "bus" : "buses")}")}");
        foreach (var b in buses)
        {
            report.Line($"{b}\n  read it: {b.Command}");
            if (b.Id == "spi" && b.Wires.Any(w => w.Key == "miso"))
                report.Line("  which data line is MOSI the signal does not say: swap mosi= and miso= if the other way round");
        }
        foreach (var (clock, data) in Pairs(c, names, buses))
            report.Line($"clock and data: {clock} · {data} - the protocol is not recognized; try pl clk={clock}, sp, i2 or jg");
        if (buses.Length == 0 && !another)
            report.Line("told only when the lines leave no doubt ( SPI I2S I2C SWD JTAG MDIO PS/2 Wiegand USB ): id reads one line, a longer capture may show more");
        return report;
    }
}
