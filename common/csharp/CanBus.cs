// CAN and CAN FD ( ISO 11898-1:2015 ) off any source: RXD of a transceiver, CAN_H, CAN_L or the difference ch1-ch2.
// Which level is recessive is told by the idle line; the bit rates, classic and fast, are found when not given: the
// frames are tried at the likely rates and the one with the most sound frames wins. Pure.

namespace AdHocScope;

/// <summary>One CAN frame: From / To - samples; Dlc - the code sent; Data - what it carried ( empty for a remote
/// frame ); Fault - what is wrong with it, null: sound.</summary>
public sealed record CanFrame(double From, double To, uint Id, bool Extended, bool Fd, bool Brs, bool Esi, bool Remote, int Dlc, byte[] Data, bool Acked, string? Fault)
{
    public string Name => Extended ? $"id={Id:X8} ext" : $"id={Id:X3}";

    public string Text => $"{Name}{(Fd ? Brs ? " FD brs" : " FD" : "")}{(Esi ? " esi ( sender is error passive )" : "")} " +
                          (Remote ? $"remote dlc={Dlc}" : $"[{Data.Length}] {Bus.Hex(Data, 64)}") + (Acked ? "" : " nak");

    public Decoded Unit => new(From, To, Text, Fault, Data);
}

/// <summary>What a capture of a CAN bus gave: Rate and DataRate in bits a second ( DataRate 0: no fast phase seen ).</summary>
public sealed record CanRead(double Rate, double DataRate, CanFrame[] Frames, Digital Line, bool RateGiven);

public static partial class Bus
{
    static readonly double[] CanRates = [10_000, 20_000, 33_333, 47_619, 50_000, 83_333, 95_238, 100_000, 125_000, 250_000, 500_000, 800_000, 1_000_000];
    static readonly double[] CanDataRates = [500_000, 1_000_000, 2_000_000, 4_000_000, 5_000_000, 8_000_000];
    static readonly int[] CanFdLength = [0, 1, 2, 3, 4, 5, 6, 7, 8, 12, 16, 20, 24, 32, 48, 64];

    /// <summary>CAN frames as units; see <see cref="CanFrames"/> for all that is known of each.</summary>
    public static (double Rate, Decoded[] Frames) Can(Capture c, string source, double? bitrate = null)
    {
        var read = CanFrames(c, source, bitrate);
        return (read.Rate, [.. read.Frames.Select(f => f.Unit)]);
    }

    /// <summary>bitrate, dataRate: of arbitration and of the fast data phase of CAN FD; found when not given.
    /// samplePoint: where in a bit it is read.</summary>
    public static CanRead CanFrames(Capture c, string source, double? bitrate = null, double? dataRate = null, double samplePoint = 0.7)
    {
        var line = Digitize(c[source], minSwing: 0.3);
        if (line.Edges.Count < 8)
            throw new ScopeException("ca: under eight edges, no frame fits", "take a longer record ( se range / cap with a longer span, or rc 1 )");
        // recessive is what the bus rests at: the level of its longest stretch
        var recessive = line.Idle;

        var candidates = new List<double>();
        var measured = 0.0;
        if (bitrate is { } given)
            candidates.Add(given);
        else
        {
            // the unit of the pulses; a bit is stuffed after five alike. Noise leaves short pulses: they are taken out first
            var unit = Deglitch(line, 2.5).Unit(5);
            if (unit > 0)
                measured = c.Rate / unit;
            candidates.AddRange(CanRates.Where(r => c.Rate / r >= 4));
            if (measured > 0 && !candidates.Exists(r => Math.Abs(measured / r - 1) < 0.02) && c.Rate / measured >= 4)
                candidates.Add(measured);
            if (candidates.Count == 0)
                throw new ScopeException($"ca: {Units.Si(c.Rate, "Hz")} is under 4 samples a bit at any CAN rate", "raise the sample rate: 10 samples a bit or more");
        }

        double best = 0;
        var bestScore = double.NegativeInfinity;
        var bestLine = line;
        foreach (var rate in candidates)
        {
            var bit = c.Rate / rate;
            if (bit < 3)
                throw new ScopeException($"ca: {Units.Fixed(bit, 1)} samples per bit are too few", "raise rate= to 10 samples a bit");
            var clean = Deglitch(line, bit * 0.3);
            // the first frames are enough to judge a rate
            var trial = CanScan(clean, recessive, bit, dataRate is { } d ? c.Rate / d : bit, samplePoint, 24, 4000);
            static double Sound(List<CanFrame> frames) => frames.Sum(f => f.Fault == null || f.Fault.StartsWith("no acknowledge") ? 10 : -1);
            var score = Sound(trial);
            // CAN FD with a faster data phase reads whole only at both rates: the flag of the switch is read at this one
            if (dataRate == null && trial.Any(f => f.Brs))
                foreach (var data in CanDataRates.Where(r => r > rate && c.Rate / r >= 3.5))
                {
                    var finer = Deglitch(line, c.Rate / data * 0.3);
                    var sound = Sound(CanScan(finer, recessive, bit, c.Rate / data, samplePoint, 24, 4000));
                    if (sound > score)
                        (score, clean) = (sound, finer);
                }
            // of rates that read alike the one the pulses show
            score -= measured > 0 ? Math.Abs(Math.Log(rate / measured)) * 2 : 0;
            if (score > bestScore)
                (bestScore, best, bestLine) = (score, rate, clean);
        }

        var nominal = c.Rate / best;
        var fast = nominal;
        var fastRate = 0.0;
        var probe = CanScan(bestLine, recessive, nominal, dataRate is { } asked ? c.Rate / asked : nominal / 4, samplePoint, 8, 100_000);
        if (probe.Any(f => f.Brs) || dataRate == null && probe.Any(f => f.Fd && f.Fault != null))
        {
            if (dataRate is { } set)
            {
                fastRate = set;
                fast = c.Rate / set;
                // the edges of the fast phase are shorter than the deglitching of the slow one
                bestLine = Deglitch(line, fast * 0.3);
            }
            else
            {
                var score = double.NegativeInfinity;
                foreach (var rate in CanDataRates.Where(r => r >= best && c.Rate / r >= 3.5))
                {
                    var bit = c.Rate / rate;
                    var clean = Deglitch(line, bit * 0.3);
                    var trial = CanScan(clean, recessive, nominal, bit, samplePoint, 16, 100_000);
                    double s = 0;
                    foreach (var f in trial)
                        s += !f.Fd ? 0 : f.Fault == null || f.Fault.StartsWith("no acknowledge") ? 10 : -1;
                    if (s > score)
                        (score, fastRate, fast, bestLine) = (s, rate, bit, clean);
                }
                if (fastRate == 0)
                    throw new ScopeException("ca: CAN FD frames with a faster data phase, and the capture is too slow for it", "raise the sample rate to 5 samples a bit of the data phase, or give dbitrate=");
            }
        }

        var frames = CanScan(bestLine, recessive, nominal, fast, samplePoint, int.MaxValue, int.MaxValue);
        // nothing whole and pulses of one or two samples all over: the bit rate would be invented
        if (bitrate == null && !frames.Any(f => f.Fault == null || f.Fault.StartsWith("no acknowledge")) && Unresolved(c, line) is > 0.2 and var narrow)
            throw new ScopeException($"ca: the record is too coarse for what is on {source}: {Units.Fixed(100 * narrow, 0)} % of its pulses are two samples or less ( one sample every {Units.Si((c.Pairs ? 2 : 1) / c.Rate, "s", 3)} ), no bit rate can be told from it. A bus of 500kbit/s needs a sample every 400ns at the most",
                $"ca {source} take ( sets the input, records and decodes ), or a shorter tb div= and me; bitrate= when it is known and the record has 5 samples a bit");
        return new CanRead(best, frames.Any(f => f.Brs) ? fastRate : 0, [.. frames], bestLine, bitrate != null);
    }

    // the share of the pulses that are no longer than two instants of the record: then it does not follow the signal
    static double Unresolved(Capture c, Digital line)
    {
        var edges = line.Edges;
        var most = c.Pairs ? 5.0 : 2.5;
        var narrow = 0;
        for (var i = 1; i < edges.Count; i++)
            if (edges[i] - edges[i - 1] <= most)
                narrow++;
        return edges.Count > 8 ? (double)narrow / (edges.Count - 1) : 0;
    }

    // every frame of the line at these bit times ( samples ); stops after so many frames or tries
    static List<CanFrame> CanScan(Digital d, bool recessive, double bit, double fast, double point, int maxFrames, int maxTries)
    {
        var found = new List<CanFrame>();
        var edges = d.Edges;
        var first = d.First;
        // the start of the record counts as the line turning recessive there: a frame soon after it is taken only when sound
        var rested = 0.0;
        var clear = 0.0;
        for (var e = 0; e < edges.Count && found.Count < maxFrames && maxTries > 0; e++)
        {
            var level = first ^ (e & 1) == 0; // after edge e
            if (level == recessive)
            {
                rested = edges[e];
                continue;
            }
            var sof = edges[e];
            if (sof < clear)
                continue;
            var idle = sof - rested >= bit * 7.5;
            if (!idle && !(found.Count == 0 && rested == 0))
                continue;
            maxTries--;
            var frame = CanOne(d, recessive, e, bit, fast, point);
            if (frame == null)
                break; // cut by the end of the record
            if (!idle && frame.Fault != null)
                continue; // the record began inside a frame
            found.Add(frame);
            clear = frame.Fault == null ? frame.To - bit : frame.From + bit * 6;
        }
        return found;
    }

    // one frame from the start of frame at edge e; null: the record ends within it
    static CanFrame? CanOne(Digital d, bool recessive, int e, double bit, double fast, double point)
    {
        var edges = d.Edges;
        var first = d.First;
        var sof = edges[e];
        var time = bit;
        var next = sof + bit * point;
        var sampled = 0.0;
        var edge = e + 1;
        var at = e + 1; // the level of the line: the changes before `next`
        int run = 0, last = -1;
        string? fault = null;
        var ended = false;
        var covered = new List<int>(128);

        int Raw()
        {
            // every change to dominant sets the clock of the reader again
            while (edge < edges.Count && edges[edge] < next)
            {
                if ((first ^ (edge & 1) == 0) != recessive)
                    next = edges[edge] + time * point;
                edge++;
            }
            if (next >= d.Length)
            {
                ended = true;
                return 1;
            }
            while (at < edges.Count && edges[at] <= next)
                at++;
            var value = (first ^ (at & 1) == 1) == recessive ? 1 : 0;
            sampled = next;
            next += time;
            return value;
        }

        void Stuffed()
        {
            if (run != 5)
                return;
            var stuff = Raw();
            if (stuff == last && !ended)
                fault ??= last == 0 ? "error frame on the bus ( six dominant bits )" : "stuffing error";
            covered.Add(stuff);
            (last, run) = (stuff, 1);
        }

        uint Field(int count)
        {
            uint value = 0;
            for (var i = 0; i < count && fault == null && !ended; i++)
            {
                Stuffed();
                var b = Raw();
                run = b == last ? run + 1 : 1;
                last = b;
                covered.Add(b);
                value = value << 1 | (uint)b;
            }
            return value;
        }

        Field(1); // start of frame
        var id = Field(11);
        var remote = Field(1) == 1;
        var extended = Field(1) == 1;
        bool fd, brs = false, esi = false;
        if (extended)
        {
            id = id << 18 | Field(18);
            remote = Field(1) == 1;
            fd = Field(1) == 1;
            Field(1);
        }
        else
            fd = Field(1) == 1;
        if (fd)
        {
            if (extended == false)
                Field(1); // res
            brs = Field(1) == 1;
            if (brs && fault == null && !ended)
            {
                // the rate changes at the sample point of BRS. The error state bit that follows is dominant as a rule: its
                // edge says where the BRS bit of this sender ends; without it the point assumed is taken
                var brsAt = sampled;
                time = fast;
                next = brsAt + fast;
                for (var k = edge; k < edges.Count && edges[k] < brsAt + bit * (1 - point) + fast * point; k++)
                    if (edges[k] > brsAt && (first ^ (k & 1) == 0) != recessive)
                    {
                        next = edges[k] + fast * point;
                        edge = k + 1;
                        break;
                    }
            }
            esi = Field(1) == 0 ? false : true;
        }
        var dlc = (int)Field(4);
        var length = fd ? CanFdLength[dlc] : remote ? 0 : Math.Min(dlc, 8);
        var data = new byte[length];
        for (var i = 0; i < length; i++)
            data[i] = (byte)Field(8);

        var acked = false;
        if (!fd)
        {
            var computed = CanCrc(covered, 0x4599, 15, 0, skipStuff: true);
            var sent = (int)Field(15);
            if (fault == null)
                Stuffed();
            if (fault == null && !ended)
            {
                var delimiter = Raw();
                acked = Raw() == 0;
                var after = Raw();
                if (!ended)
                {
                    if (sent != computed)
                        fault = $"CRC wrong: {sent:X4} sent, {computed:X4} computed";
                    else if (delimiter != 1 || after != 1)
                        fault = "form error at the acknowledge";
                    else if (!acked)
                        fault = "no acknowledge: no other node took it";
                }
            }
        }
        else if (fault == null && !ended)
        {
            // fixed stuff bits: before the stuff count and after every four bits of what follows, each the inverse of the
            // bit before it
            var width = length > 16 ? 21 : 17;
            var stuffed = 0;
            {
                // the dynamic stuff bits of the frame so far
                int r = 0, l = -1;
                foreach (var b in covered)
                {
                    if (r == 5)
                        stuffed++;
                    r = r == 5 ? 1 : b == l ? r + 1 : 1;
                    l = b;
                }
            }
            var before = last;
            uint Fixed(int count)
            {
                uint value = 0;
                for (var i = 0; i < count && !ended; i++)
                {
                    var b = Raw();
                    value = value << 1 | (uint)b;
                    before = b;
                }
                return value;
            }
            void Stuff()
            {
                var was = before;
                var b = (int)Fixed(1);
                if (b == was && !ended)
                    fault ??= "stuffing error in the check sum field";
            }
            Stuff();
            var count = (int)Fixed(4);
            var gray = count >> 1;
            var plain = gray ^ gray >> 1 ^ gray >> 2;
            for (var i = 3; i >= 0; i--)
                covered.Add(count >> i & 1);
            var computed = CanCrc(covered, width == 17 ? 0x1685Bu : 0x102899u, width, 1u << (width - 1), skipStuff: false);
            uint sent = 0;
            for (var got = 0; got < width && !ended; got += 4)
            {
                Stuff();
                var take = Math.Min(4, width - got);
                sent = sent << take | Fixed(take);
            }
            var delimiter = (int)Fixed(1);
            // back to the arbitration rate, at the sample point of the delimiter
            time = bit;
            next = sampled + bit;
            acked = !ended && Raw() == 0;
            var after = Raw();
            if (!ended && fault == null)
            {
                if (((plain ^ stuffed) & 7) != 0 || (System.Numerics.BitOperations.PopCount((uint)count) & 1) != 0)
                    fault = $"stuff count wrong: {plain} sent, {stuffed % 8} counted ( a sender of the older non ISO CAN FD, or damaged bits )";
                else if (sent != computed)
                    fault = $"CRC wrong: {sent:X} sent, {computed:X} computed";
                else if (delimiter != 1)
                    fault = "form error at the CRC delimiter";
                else if (!acked)
                    fault = "no acknowledge: no other node took it";
            }
        }
        if (ended)
            return null;
        return new CanFrame(sof, next, id, extended, fd, brs, esi, remote && !fd, dlc, data, acked, fault);
    }

    // the check sum of a frame; classic CAN leaves the stuff bits out of it
    static uint CanCrc(List<int> bits, uint poly, int width, uint init, bool skipStuff)
    {
        var crc = init;
        var mask = (1u << width) - 1;
        int run = 0, last = -1;
        foreach (var b in bits)
        {
            if (skipStuff && run == 5)
            {
                (run, last) = (1, b);
                continue;
            }
            run = b == last ? run + 1 : 1;
            last = b;
            var feed = (uint)b ^ (crc >> (width - 1) & 1);
            crc = crc << 1 & mask;
            if (feed != 0)
                crc ^= poly;
        }
        return crc;
    }
}
