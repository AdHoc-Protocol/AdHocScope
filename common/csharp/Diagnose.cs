// Verdicts: what is wrong with a signal or a bus, and what to do about it. Measured, not guessed: each line says the
// number it stands on. Pure.

namespace AdHocScope;

public static class Diagnose
{
    static string T(double seconds) => Units.Si(seconds, "s", 3);

    static double At(Capture c, double sample) => c.Time(sample);

    // ------------------------------------------------------------------------------------------- one signal

    /// <summary>The health of a digital signal: levels, edges, overshoot, noise, glitches, clipping, sampling.</summary>
    public static Report Signal(Capture c, string source)
    {
        var report = new Report();
        var v = c[source];
        var (min, max) = Measure.Range(v);
        report.Line($"{source}: {Units.Volts(min)}..{Units.Volts(max)}");
        var mean = v.Average(x => (double)x);
        // the top of a rail tells it better than the mean: a sagging one is still the same rail
        var nominal = new[] { 1.2, 1.8, 2.5, 3.3, 5, 9, 12, 24 }.FirstOrDefault(n => Math.Abs(max - n) <= n * 0.12);
        var asRail = $"ra {source}{(nominal > 0 ? " nominal=" + Units.Fixed(nominal, nominal % 1 == 0 ? 0 : 1) : "")}";
        if (max - min < 0.2)
            return min < 0.5
                ? report.Problem($"the line does not move, it stays at {Units.Volts(min)}: nothing is being sent, the wrong point is probed, or the line is held low ( short to ground, or no supply / no pull-up )")
                : report.Warning($"{source} is a DC level, {Units.Volts(mean)} with {Units.Volts(max - min)} pp: a supply rail is judged by {asRail}; a signal line that stays so is idle, shorted to the supply, or not the one that carries the signal");
        // never near ground and not resting on two levels: a supply with ripple or an analog signal, no logic rules fit it
        if (min > 0.5 && min > max * 0.3 && !c.Faster(v) && Dsp.TwoLevels(v).Share < 0.75)
            return report.Warning($"{source} is not a logic signal ( it stays away from 0 V and does not rest on two levels ): mean {Units.Volts(mean)}, {Units.Volts(max - min)} pp, so logic levels and edges are not judged. A supply rail: {asRail}; else id {source} names it");
        Check(report, c, source, v, false);
        return report;
    }

    static void Check(Report report, Capture c, string source, float[] v, bool brief)
    {
        if (c.Faster(v))
        {
            report.Warning($"{source} is {c.FasterText}: levels, edges and pulses cannot be judged on this capture");
            return;
        }
        var d = Digital.Of(v);
        var m = Measure.Of(v, c.Rate);
        var line = source.Length > 1 && source[0] == 'd' && source.AsSpan().IndexOfAny("/-+*") < 0;
        var shortest = d.Shortest;
        if (shortest > 0 && shortest < 4)
            report.Warning($"{source}: the shortest pulse is {Units.Fixed(shortest, 1)} samples: what follows is rough, raise rate= ( 10 samples a pulse or more )");
        var runts = Search.Find(c, source, ["runt"], 4);
        if (runts.Places.Count > 0)
            report.Problem($"{source}: pulses that do not reach the other level: two drivers on the line or a weak driver{(shortest < 6 ? ", or a rate too low" : "")}; see fd {source} runt", runts.Places[0]);
        var glitches = d.Pulses().Where(p => p.Width <= 2 && shortest > 8).ToList();
        if (glitches.Count > 0)
            report.Problem($"{source}: {glitches.Count} glitches of 1-2 samples beside pulses of {T(shortest / c.Rate)}: crosstalk or a missing ground; see fd {source} 'pulse<{T(3 / c.Rate)}'",
                new Place(At(c, glitches[0].From), At(c, glitches[0].To), Text: "glitch"));
        if (!brief)
        {
            var rises = d.Pulses(true).Where(p => p.High && p.From > 0).Select(p => p.From).ToArray();
            var periods = rises.Zip(rises.Skip(1), (a, b) => b - a).ToArray();
            if (periods.Length >= 8)
            {
                var usual = periods.Order().ElementAt(periods.Length / 2);
                var steady = periods.Count(p => Math.Abs(p - usual) <= Math.Max(2, usual * 0.02));
                var odd = Enumerable.Range(0, periods.Length).Where(i => Math.Abs(periods[i] - usual) > Math.Max(3, usual * 0.05)).ToArray();
                // the gap of a crankshaft wheel comes once a turn on purpose
                if (odd.Length > 0 && steady >= periods.Length * 0.8 && Vehicle.Wheeled(c, source) is { } wheel)
                {
                    odd = [.. odd.Where(i => !wheel.Within(rises[i], rises[i + 1]))];
                    report.Line(wheel.Told(source));
                }
                // pauses between bursts of a clock are not a fault
                if (steady >= periods.Length * 0.8 && odd.Length > 0 && odd.All(i => periods[i] > usual * 3))
                    report.Line($"{source}: bursts with a period of {T(usual / c.Rate)} pauses between them: {odd.Length}");
                else if (steady >= periods.Length * 0.8 && odd.Length > 0)
                    report.Problem($"{source}: a steady period of {T(usual / c.Rate)} with {odd.Length} of {periods.Length} periods of another length, the first {T(periods[odd[0]] / c.Rate)}: see fd {source} 'period>{T(usual * 1.05 / c.Rate)}' and od {source}",
                        new Place(At(c, rises[odd[0]]), At(c, rises[odd[0] + 1]), Text: $"period {T(periods[odd[0]] / c.Rate)}"));
            }
        }
        if (line)
        {
            if (!brief)
                report.Line($"{source} is a logic input: levels, overshoot and edge shape show only on an analog input ( ch1 )");
            return;
        }

        // the levels as settled: the most frequent ones
        double bottom = m.Base, top = m.Top, swing = top - bottom;
        if (swing < 0.2)
            (bottom, top, swing) = (d.Low, d.High, d.High - d.Low);
        if (!brief)
        {
            var family = top is > 4.3 and < 5.6 ? "5V logic" : top is > 2.9 and < 3.7 ? "3.3V logic" : top is > 2.2 and < 2.8 ? "2.5V logic" : top is > 1.6 and < 2.0 ? "1.8V logic" :
                         bottom < -3 && top > 3 ? "RS-232 levels" : null;
            report.Line($"levels: low {Units.Volts(bottom)}, high {Units.Volts(top)}{(family != null ? $" ( {family} )" : "")}");
        }
        if (bottom > 0.4 && top < 5.6 && bottom > top * 0.2)
            report.Warning($"{source}: the low level is {Units.Volts(bottom)}: a pull-up too strong for the driver, a series resistor, or grounds apart");
        if (bottom > -1 && top > 1.2 && top < 2.6 && top is not (> 1.6 and < 2.0) && top is not (> 2.3 and < 2.7))
            report.Warning($"{source}: the high level {Units.Volts(top)} is of no logic family: a loaded output, two drivers against each other, or a weak pull-up");

        var over = (max(v) - top) / swing * 100;
        var under = (bottom - min(v)) / swing * 100;
        if (over > 15 || under > 15)
            report.Warning($"{source}: overshoot {Units.Fixed(over, 0)}%, undershoot {Units.Fixed(under, 0)}%: a long ground clip of the probe shows this too; if it stays with a short ground, add a series resistor ( 22..100 Ohm ) at the driver");

        if (shortest > 0 && m.Rise is { } rise && m.Fall is { } fall)
        {
            var pulse = shortest / c.Rate;
            // under three samples ( of pairs: three instants ) the capture does not show how fast an edge is
            var seen = 3 * c.Resolution;
            string Edge(double t) => t >= seen ? T(t) : "<" + T(seen);
            if (rise > pulse * 0.35 && rise >= seen || fall > pulse * 0.35 && fall >= seen)
                report.Problem($"{source}: edges ( rise {T(rise)}, fall {T(fall)} ) take a large part of the shortest pulse {T(pulse)}: too much capacitance, too weak a driver or pull-up for this speed");
            else if (!brief)
                report.Ok($"edges: rise {Edge(rise)}, fall {Edge(fall)}");
            if (fall >= seen && rise > fall * 3)
                report.Warning($"{source}: rising edges are {Units.Fixed(rise / fall, 0)} times slower than falling ones: an open-drain line, a smaller pull-up resistor makes them faster");
        }

        // noise where the line should be still
        double square = 0;
        var n = 0;
        foreach (var x in v)
        {
            var near = Math.Abs(x - top) < Math.Abs(x - bottom) ? top : bottom;
            var off = x - near;
            if (Math.Abs(off) < swing * 0.25)
            {
                square += off * off;
                n++;
            }
        }
        var noise = n > 0 ? Math.Sqrt(square / n) : 0;
        if (noise > swing * 0.06 && noise > 0.03)
            report.Warning($"{source}: noise on the levels {Units.Volts(noise)} rms, {Units.Fixed(noise / swing * 100, 0)}% of the swing: check the ground and the supply; look with f {source}");

        var channel = c.Channels.Find(x => x.Name == source);
        if (channel != null && (max(v) >= channel.High - (channel.High - channel.Low) / 500 || min(v) <= channel.Low + (channel.High - channel.Low) / 500 && channel.Low < -0.05))
            report.Warning($"{source}: the signal touches the end of the input range: clipped, raise range1= ( or probe x10 )");

        static float min(float[] a) => Measure.Range(a).Min;
        static float max(float[] a) => Measure.Range(a).Max;
    }

    static Report Ending(Report report)
    {
        if (report.Problems == 0 && report.Warnings == 0)
            report.Ok("nothing wrong found in this capture");
        return report;
    }

    // ------------------------------------------------------------------------------------------- UART

    public static Report Uart(Capture c, string source, double? baud = null, string? format = null)
    {
        var report = new Report();
        var v = c[source];
        if (format != null)
            Decoders.Format(format);
        var d = Digital.Of(v);
        // edges that noise and spikes do not multiply
        var edges = Bus.Digitize(v, minSwing: 0.3).Edges.Select(e => (int)Math.Round(e)).ToList();
        var bit = Decoders.BitWidth(edges);
        if (bit <= 0 || edges.Count < 4)
            return report.Problem($"{source}: too few edges to judge: send more, or take a longer record");
        var measured = c.Rate / bit;
        var nearest = Decoders.Bauds.MinBy(b => Math.Abs(Math.Log(b / measured)));
        var off = (measured / nearest - 1) * 100;
        report.Line($"{source}: bit {T(bit / c.Rate)}, {Units.Si(measured, "Bd")} measured, {Units.Fixed(bit, 1)} samples a bit, levels {Units.Volts(d.Low)}..{Units.Volts(d.High)}, idle {(d.Idle ? "high" : "low")}");
        if (bit < 5)
            report.Warning("under 5 samples a bit: raise rate= before trusting what follows");
        if (baud is { } expected)
        {
            var wrong = (measured / expected - 1) * 100;
            if (Math.Abs(wrong) > 15)
                report.Problem($"the line runs at {Units.Si(measured, "Bd")}, not {Units.Si(expected, "Bd")}: the sender is set to another speed ( or its clock is configured for another crystal )");
            else if (Math.Abs(wrong) > 2.5)
                report.Problem($"baud error {Units.Fixed(wrong, 1)}% against {Units.Si(expected, "Bd")}: over 2.5% a receiver set to {Units.Si(expected, "Bd")} breaks some bytes now and then ( this decoder follows the sender, so here they read clean ); the sender's clock divider or crystal is off");
            else
                report.Ok($"baud error {Units.Fixed(wrong, 1)}% against {Units.Si(expected, "Bd")}");
        }
        else if (Math.Abs(off) > 2.5)
            report.Warning($"{Units.Si(measured, "Bd")} is no standard speed ( nearest {Units.Si(nearest, "Bd")}, {Units.Fixed(off, 1)}% off ): an inexact clock divider, or an unusual speed");

        if (d.Low < -2)
            report.Warning("negative levels: this is the RS-232 side; a logic UART must not be wired here without a level converter");
        else if (!d.Idle)
            report.Warning("the line rests low: inverted UART, or the wrong wire of a pair ( RS-485 A/B swapped )");

        // at the expected speed if given, else at the measured one: what formats read it clean?
        var use = baud ?? nearest;
        if (Math.Abs(measured / use - 1) > 0.04)
            use = Math.Round(measured);
        var results = new List<(string Format, Uart Read)>();
        foreach (var f in format == null ? ["8N1", "8E1", "8O1"] : new[] { format.ToUpperInvariant(), "8N1", "8E1", "8O1" }.Distinct())
            try
            {
                results.Add((f, Decoders.Uart(v, c.Rate, use, f, !d.Idle))); // the polarity is what the idle line says
            }
            catch (ScopeException)
            {
            }
        if (results.Count == 0)
            return Ending(report.Problem("no whole byte could be read"));
        var asked = format != null ? results.FirstOrDefault(r => r.Format.Equals(format, StringComparison.OrdinalIgnoreCase)).Read : null;
        var best = results.MinBy(r => (double)r.Read.Errors / Math.Max(1, r.Read.Bytes.Length) + (r.Format == "8N1" ? 0 : 0.01));
        var mismatch = asked != null && asked.Errors > 0 && best.Read.Errors == 0 && !best.Format.Equals(format, StringComparison.OrdinalIgnoreCase);
        if (mismatch)
            report.Problem($"with {format} {asked!.Errors} of {asked.Bytes.Length} bytes are broken, with {best.Format} none: the parity setting differs", BadByte(c, v, asked, use));
        var read = mismatch ? best.Read : asked ?? best.Read;
        var spoiled = (double)read.Errors / Math.Max(1, read.Bytes.Length);
        if (read.Errors > 0)
            report.Problem($"{read.Errors} of {read.Bytes.Length} bytes with a framing or parity error" +
                           (spoiled > 0.3 ? ": speed, format or polarity do not match" : ": single broken bytes, look for noise and glitches"),
                BadByte(c, v, read, use));
        else if (read.Bytes.Length < 4)
            report.Warning($"only {read.Bytes.Length} byte(s) read: too little to judge the format, or this is not a UART at all ( a clock, a PWM: see pu {source} )");
        else
            report.Ok($"{read.Bytes.Length} bytes read clean as {Units.Si(read.Baud, "Bd")} {read.Format}{(read.Invert ? " inverted" : "")}");
        report.Line("data on the line: " + Show.Bytes(read.Bytes, false, 200, read.Pauses));
        if (format == null && read.Also != null)
            report.Line($"also fits {read.Also}: {read.AlsoRead()}");
        Check(report, c, source, v, true);
        return Ending(report);
    }

    // the first byte whose stop bit is not there
    static Place? BadByte(Capture c, float[] v, Uart u, double baud)
    {
        var bit = c.Rate / baud;
        var d = Digital.Of(v);
        var length = u.FrameBits - 0.5;
        foreach (var start in u.Starts)
            if (start + bit * length < v.Length && d.At(start + bit * length) == u.Invert)
                return new Place(At(c, start), At(c, start + bit * (length + 0.5)), Text: "no stop bit");
        return null;
    }

    // ------------------------------------------------------------------------------------------- I2C

    public static Report I2c(Capture c, string scl, string sda)
    {
        var report = new Report();
        float[] clock = c[scl], data = c[sda];
        foreach (var (name, v) in new[] { ($"SCL ({scl})", clock), ($"SDA ({sda})", data) })
        {
            var (min, max) = Measure.Range(v);
            if (max - min < 0.2)
                report.Problem($"{name} does not move, it stays {(min < 0.8 ? $"LOW ( {Units.Volts(min)} ): no pull-up or no supply, a short, or a slave holding the bus - then clock SCL 9 times or power the slave off" : "high: nobody drives the bus in this record")}");
        }
        if (report.Problems > 0)
            return report;
        var ds = Digital.Of(clock);
        var messages = c.I2c(scl, sda);
        if (messages.Length == 0)
        {
            report.Problem(c.I2c(sda, scl).Length > 0 ? "no message, but with the two lines exchanged there are: SCL and SDA are swapped" : "no start condition and address found: a record too short, or not I2C");
            return report;
        }

        // the speed, from the usual period of the clock
        var rises = ds.Pulses(true).Where(p => p.High && p.From > 0).Select(p => p.From).ToArray();
        if (rises.Length > 2)
        {
            var periods = rises.Zip(rises.Skip(1), (a, b) => b - a).Order().ToArray();
            var usual = periods[periods.Length / 4];
            var speed = c.Rate / usual;
            report.Line($"{messages.Length} messages, SCL {Units.Si(speed, "Hz")} ( {(speed <= 105e3 ? "standard mode" : speed <= 420e3 ? "fast mode" : speed <= 1.05e6 ? "fast mode plus" : "over 1 MHz: beyond most parts")} )");
            var stretches = ds.Pulses().Count(p => !p.High && p.Width > usual * 2.5 && p.Width < usual * 40);
            if (stretches > 0)
                report.Line($"SCL is held low long {stretches} times: clock stretching by a slave, or a slow master");
            if (usual < 12)
                report.Warning($"{Units.Fixed(usual, 1)} samples a clock period: raise rate=");
        }
        else
            report.Line($"{messages.Length} messages");

        foreach (var group in messages.Where(m => m.Nak[0]).GroupBy(m => m.Address))
        {
            var first = group.First();
            var ten = group.Key is >= 0x78 and <= 0x7B;
            report.Problem($"nobody answers at address 0x{group.Key:X2} ( {group.Count()}x; the address byte on the wire: {group.Key << 1:X2} to write, {(group.Key << 1) | 1:X2} to read ): " +
                           (messages.Any(m => !m.Nak[0]) ? "other addresses answer, so the bus is alive: this address is wrong, or that part is not powered or busy" :
                           "no address answers: wrong address ( if 0x" + group.Key.ToString("X2") + " is twice the one in the data sheet, the 8-bit form was given to a library that wants 7 bits ), part not powered, or SDA not connected to it") +
                           (ten ? " ( a 10-bit address )" : ""), new Place(first.Time, Text: "no ACK"));
        }
        var naks = messages.Where(m => !m.Nak[0] && !m.Read && m.Nak.Skip(1).Any(n => n)).ToArray();
        if (naks.Length > 0)
            report.Problem($"{naks.Length} writes where the slave refused a data byte: a register that does not exist, a read-only one, or the part is busy ( EEPROM writing )", new Place(naks[0].Time, Text: "data NAK"));
        var open = messages.Count(m => !m.Stopped);
        var restarts = messages.Count(m => m.Restart);
        if (open > restarts + 1)
            report.Warning($"{open - restarts} messages end without a stop condition: the master gives up, or the record cut them");
        if (messages.All(m => !m.Nak[0]) && naks.Length == 0)
            report.Ok("every address and written byte is acknowledged");
        report.Line("addresses: " + string.Join(' ', messages.GroupBy(m => m.Address).OrderBy(g => g.Key).Select(g => $"0x{g.Key:X2}x{g.Count()}")));

        // the shape of the lines, where they are analog: the limits of the bus
        foreach (var (name, source, v) in new[] { ("SCL", scl, clock), ("SDA", sda, data) })
        {
            if (source.Length > 1 && source[0] == 'd')
                continue;
            var m = Measure.Of(v, c.Rate);
            if (m.Rise is { } rise && rise > 0 && rises.Length > 2)
            {
                var speed = c.Rate / rises.Zip(rises.Skip(1), (a, b) => b - a).Order().ElementAt((rises.Length - 1) / 4);
                var allowed = speed <= 105e3 ? 1000e-9 : speed <= 420e3 ? 300e-9 : 120e-9;
                if (rise > allowed && rise * c.Rate > 2)
                    report.Problem($"{name} rises in {T(rise)}, the bus at this speed allows {T(allowed)}: pull-up resistor too large or too much capacitance - try 2.2k..4.7k");
            }
            if (m.Base > 0.4)
                report.Warning($"{name} low level is {Units.Volts(m.Base)}, over 0.4V: pull-up too strong, or a level converter / series resistor in the way");
        }
        if (scl.StartsWith('d') && sda.StartsWith('d'))
            report.Line("on logic inputs the pull-ups cannot be judged: look at the lines with ch1 and ch2 for rise time and levels");
        return Ending(report);
    }

    // ------------------------------------------------------------------------------------------- SPI

    public static Report Spi(Capture c, string clk, string? mosi, string? miso, string? cs, int? mode)
    {
        var report = new Report();
        var clock = Digital.Of(c[clk]);
        if (clock.Edges.Count < 8)
            return report.Problem($"the clock {clk} has {clock.Edges.Count} edges: not a transfer - wrong line, or nothing sent in this record");
        var widths = clock.Pulses().Select(p => p.Width).Order().ToArray();
        var half = widths[widths.Length / 4];
        report.Line($"clock {Units.Si(c.Rate / half / 2, "Hz")}, {clock.Edges.Count} edges, rests {(clock.Idle ? "high ( CPOL 1 )" : "low ( CPOL 0 )")}");
        if (half < 3)
            report.Warning($"{Units.Fixed(half, 1)} samples in half a clock period: raise rate=, the judgement of edges is rough");

        // data changes on one edge of the clock and is read on the other: where do the changes fall?
        var names = new[] { mosi, miso }.Where(x => x != null).Select(x => x!).ToArray();
        int leading = 0, trailing = 0, between = 0;
        foreach (var name in names)
        {
            Digital d;
            try
            {
                d = Digital.Of(c[name]);
            }
            catch (ScopeException)
            {
                var (min, _) = Measure.Range(c[name]);
                report.Problem($"{name} never changes, it stays {(min < 1 ? "low" : "high")}: {(name == miso ? "the slave does not drive MISO - not selected, not powered, wrong wiring, or it wants another mode or a command first" : "the master sends nothing on this line")}");
                continue;
            }
            foreach (var change in d.Edges)
            {
                var k = clock.Edges.BinarySearch(change);
                if (k < 0)
                    k = ~k;
                var near = -1;
                for (var j = Math.Max(0, k - 1); j <= Math.Min(clock.Edges.Count - 1, k); j++)
                    if (Math.Abs(clock.Edges[j] - change) < half * 0.45 && (near < 0 || Math.Abs(clock.Edges[j] - change) < Math.Abs(clock.Edges[near] - change)))
                        near = j;
                if (near < 0)
                    between++;
                else if (clock.At(clock.Edges[near] + 0.01) != clock.Idle)
                    leading++;
                else
                    trailing++;
            }
        }
        var idle = clock.Idle ? 1 : 0;
        int? shows = null;
        if (leading + trailing > 4 && Math.Max(leading, trailing) > (leading + trailing) * 0.8)
            // data moving with the leading edge is read on the trailing one: CPHA 1
            shows = idle * 2 + (leading > trailing ? 1 : 0);
        if (shows is { } s)
        {
            if (mode is { } given && given != s)
                report.Problem($"the lines show mode {s} ( data changes on the {(leading > trailing ? "leading" : "trailing")} edge of the clock ), you expect mode {given}: set both sides to one mode");
            else
                report.Ok($"mode {s} ( CPOL {s >> 1}, CPHA {s & 1} ): data changes with the {(leading > trailing ? "leading" : "trailing")} edge and is stable at the other");
        }
        else if (leading + trailing > 4)
            report.Problem($"data changes near both edges of the clock ( {leading} leading, {trailing} trailing ): master and slave drive with different phases, or the rate is too low to tell the edges apart");
        else if (names.Length > 0)
            report.Line("data changes away from the clock edges: the mode is not shown by this record, both phases read the same");

        foreach (var name in names)
            if (name == cs || name == clk)
                report.Warning($"{name} is given as a data line and as {(name == cs ? "CS" : "the clock")}: what is read from it is not data");
        Digital? select = null;
        if (cs != null)
            try
            {
                select = Digital.Of(c[cs]);
            }
            catch (ScopeException)
            {
                var (min, _) = Measure.Range(c[cs]);
                report.Problem($"CS {cs} never changes, it stays {(min < 1 ? "low: no transfer begins or ends in this record ( CS shorted, or held low by the master )" : "high: the slave is never selected ( wrong line, or CS is active high )")}");
            }
        var use = mode ?? shows ?? idle * 2;
        var (_, transfers) = Decoders.Spi(Logic(c, out var bits, clk, mosi, miso, cs), bits[0], mosi != null ? bits[1] : null, miso != null ? bits[2] : null, cs != null ? bits[3] : null, use);
        var selections = 0;
        if (select != null)
        {
            var sampleLevel = (use >> 1 ^ use & 1) == 0;
            // clock edges counted inside each selection
            var selected = select.Pulses().Where(p => !p.High).ToArray();
            selections = selected.Length;
            var partial = selected.Select(p => (P: p, N: clock.Edges.Count(e => e > p.From && e < p.To && clock.At(e + 0.01) == sampleLevel))).Where(x => x.N % 8 != 0).ToArray();
            if (partial.Length > 0)
                report.Problem($"{partial.Length} of {selected.Length} selections carry a number of clocks that is not a multiple of 8 ( first: {partial[0].N} ): noise on the clock, CS released too early or too late, or 16-bit / odd word sizes",
                    new Place(At(c, partial[0].P.From), At(c, partial[0].P.To), Text: $"{partial[0].N} clocks"));
            var outside = clock.Edges.Count(e => select.At(e));
            if (outside > clock.Edges.Count / 2)
                report.Problem("most clock edges come while CS is high: CS is not the select of these transfers, or it is active high");
            foreach (var p in selected)
            {
                var first = clock.Edges.FirstOrDefault(e => e > p.From && e < p.To);
                if (first > 0 && first - p.From < half * 0.3 && half > 4)
                {
                    report.Warning($"the first clock comes {T((first - p.From) / c.Rate)} after CS falls: some parts need a setup time", new Place(At(c, p.From), At(c, first), Text: "short CS setup"));
                    break;
                }
            }
        }
        if (transfers.Count > 0)
            report.Line($"{transfers.Count} transfers read in mode {use}: " + string.Join(", ", transfers.Take(4)));
        else if (names.Length == 0)
            report.Warning($"no words are read, as no data line is named: give mosi= and / or miso={(select != null ? $" ( CS goes low {selections} time(s) in the record )" : "")}");
        else if (select != null)
            report.Problem(selections == 0
                ? $"no words are read: CS {cs} does not go low and back within the record ( it changes {select.Edges.Count} time(s) ): a longer record, or trigger on CS"
                : $"no words are read: none of the {selections} selections of CS holds 8 clocks");
        else if (cs == null)
            report.Problem("no words are read: the clock does not give 8 edges of one kind in a row");
        var back = transfers.SelectMany(t => t.Miso).ToArray();
        if (back.Length > 2 && (back.All(b => b == 0xFF) || back.All(b => b == 0)))
            report.Problem($"MISO answers only {back[0]:X2}: the slave does not drive it ( not selected, not powered, MISO not connected ) or ignores the command");
        foreach (var name in new[] { clk }.Concat(names))
            if (name.Length < 2 || name[0] != 'd')
                Check(report, c, name, c[name], true);
        return Ending(report);
    }

    /// <summary>The named sources as logic lines: bit k of a word is the k-th name ( null: left empty ).</summary>
    internal static ushort[] Logic(Capture c, out int[] bits, params string?[] names)
    {
        var words = new ushort[c.Count];
        bits = new int[names.Length];
        for (var k = 0; k < names.Length; k++)
        {
            bits[k] = k;
            if (names[k] is not { } name)
                continue;
            var v = c[name];
            var (low, high) = Digital.Levels(v);
            // a line that never moves keeps its level
            float mid = high - low < 0.2f ? 1.4f : (low + high) / 2, band = (high - low) * 0.1f;
            var on = v[0] > mid;
            for (var i = 0; i < words.Length; i++)
            {
                on = on ? v[i] >= mid - band : v[i] > mid + band;
                if (on)
                    words[i] |= (ushort)(1 << k);
            }
        }
        return words;
    }

    // ------------------------------------------------------------------------------------------- CAN

    public static Report Can(Capture c, string source, double? bitrate = null)
    {
        var report = new Report();
        var (speed, frames) = Bus.Can(c, source, bitrate);
        var v = c[source];
        var d = Digital.Of(v);
        report.Line($"{source}: {Units.Si(speed, "bit/s")}, {frames.Length} frames, levels {Units.Volts(d.Low)}..{Units.Volts(d.High)}, recessive {(d.Idle ? "high" : "low")}");
        if (frames.Length == 0)
            report.Problem("edges but no frame: wrong bit rate ( give bitrate= ), no quiet between frames, or not CAN");
        foreach (var group in frames.Where(f => f.Fault != null).GroupBy(f => f.Fault!.Split(':')[0]))
        {
            var first = group.First();
            var advice = group.Key.StartsWith("no acknowledge") ?
                             frames.Any(f => f.Fault == null) ? "other frames are acknowledged, so bit rate and wiring are right: at that moment no node took this one ( a node off or bus-off, a sender cut off from the others ). A normal controller repeats such a frame: see whether it comes again" :
                             "the sender is alone: other node off or at another bit rate, transceiver not enabled, CAN_H/CAN_L not connected, or termination missing" :
                         group.Key.StartsWith("error frame") ? "a node rejects the traffic: bit rates differ, a node with a bad clock, or wiring / termination" :
                         group.Key.StartsWith("CRC") || group.Key.StartsWith("stuffing") || group.Key.StartsWith("form") ? "bits get damaged: termination ( 120 Ohm at both ends ), stubs too long, common ground, or bit timing" : "";
            report.Problem($"{group.Count()} of {frames.Length} frames: {group.Key}{(advice.Length > 0 ? " - " + advice : "")}", new Place(At(c, first.From), At(c, first.To), Text: group.Key));
        }
        if (frames.Length > 0 && frames.All(f => f.Fault == null))
            report.Ok($"all frames are whole, acknowledged and their CRC agrees; identifiers: {string.Join(' ', frames.Select(f => f.Text.Split(' ')[0][3..]).Distinct().Take(12))}");
        if (source.Contains('-'))
        {
            var swing = d.High - d.Low;
            if (swing < 1.5)
                report.Problem($"the difference CAN_H - CAN_L swings {Units.Volts(swing)}, a dominant bit needs 1.5V or more: weak transceiver, too many terminations ( under 60 Ohm in all ), or a short");
            else if (swing > 3)
                report.Warning($"the difference swings {Units.Volts(swing)}: a termination is missing");
        }
        if (bitrate == null)
            report.Line("the bit rate was found from the pulses: give bitrate= to check against the expected one");
        return Ending(report);
    }
}
