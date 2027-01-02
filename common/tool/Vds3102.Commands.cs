// What only the VDS3102 has: every setting of the instrument, its auto set, the record memory, the frequency counter,
// the calibrations, the network and the keys of an encrypted LAN link, as typed methods for scripts and as words of the
// command line. What writes the instrument for good, or can cut the link or lock one out, is done with confirm=yes
// only. The copy of the flash and the factory adjustment: the words are here, what they do is in Vds3102.Service.cs.
// Triggers of the instrument's software are in Vds3102.Qualified.cs, the update of it in Vds3102.Firmware.cs.

using System.Security.Cryptography;
using System.Text;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using On = org.unirail.AdHocScope.VDS3102Link.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.VDS3102Link;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.VDS3102;
using X25519 = org.unirail.X25519;

namespace AdHocScope;

public sealed partial class Vds3102
{
    // try=: single shots one after another for so long, the trigger as it is set; mode and run as before after it
    string Fires(double seconds)
    {
        Refresh();
        if (alternate)
            throw new ScopeException("tg: try= while the trigger is alternate", "tg alternate=off src=ch1|ch2");
        var (before, went) = (mode, running);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (count, first) = (0, 0.0);
        try
        {
            Set(new Setup { Trigger = "single" });
            using var step = Busy.Step("counting triggers", seconds);
            while (seconds - watch.Elapsed.TotalSeconds > 0.05)
            {
                Busy.Halt();
                if (Take(seconds - watch.Elapsed.TotalSeconds) == null)
                    break;
                if (count++ == 0)
                    first = watch.Elapsed.TotalSeconds;
            }
        }
        finally
        {
            Change(new D.Trigger { channel = (Packs.TwoChannels)Edited, mode = before });
            Refresh();
            if (running != went)
                Acquiring(went);
        }
        return count == 0 ? $"try: never fired in {Units.Fixed(seconds, 1)}s"
            : $"try: fired {count} times in {Units.Fixed(watch.Elapsed.TotalSeconds, 1)}s ( one shot at a time, not every event is counted ), first after {Units.Fixed(first, 1)}s";
    }

    uint tookRecord; // the number the instrument gave the record of the capture taken last

    /// <summary>The single shot of this folder: the number of its record and when it was taken.</summary>
    static string ShotFile => Path.Combine(Folder, "shot.record");

    /// <summary>A capture taken under trig=single is the single shot of this folder, whichever command took it.</summary>
    protected override bool Shot(Capture c)
    {
        if (alternate || mode != Packs.BasicTriggerMode.Single)
            return false;
        Refresh(); // the capture comes before the state that says the shot has stopped the acquisition
        Save("shot", c); // me and whatever captures next do not take it away
        File.WriteAllText(ShotFile, $"{tookRecord} {DateTime.Now:HH:mm:ss}");
        return true;
    }

    /// <summary>What me says of the record it has read, against the single shot taken before it: that it is that shot's,
    /// or that it is not, or does not show what the shot showed; null: no shot to compare with. The shot itself is kept
    /// as the capture "shot".</summary>
    string? AgainstShot(Capture record)
    {
        if (!File.Exists(ShotFile) || File.ReadAllText(ShotFile).Split(' ') is not [var number, var at] || !uint.TryParse(number, out var shot))
            return null;
        Forget();
        Frames(); // a stopped instrument sends the capture it holds: its number is that of the record memory
        if (Next(2) is not { } held)
            return $"NOTE: not checked against the single shot of {at} ( the instrument sent no held capture ): the shot is name=shot";
        if (held.record != shot)
        {
            File.Delete(ShotFile); // told once
            return $"NOTE: NOT the single shot of {at}: the acquisition has run since, this is a later record. The shot's screen capture is name=shot";
        }
        return File.Exists(Local(PathOf("shot"))) && Lacks(Load("shot"), record) is { } what
            ? $"WARNING: the record of the shot of {at} does not show what the shot showed: {what}. The shot's screen capture is name=shot"
            : $"this is the record of the single shot of {at}";
    }

    /// <summary>An input that moved on the screen of the shot and stands still in the record at the same time.</summary>
    static string? Lacks(Capture shot, Capture record)
    {
        double from = Math.Max(shot.Time(0), record.Time(0)), to = Math.Min(shot.Time(shot.Count), record.Time(record.Count));
        foreach (var was in shot.Channels)
        {
            if (record.Channels.FirstOrDefault(c => c.Name == was.Name) is not { } now)
                continue;
            (float Low, float High)? Ends(Capture c, float[] volts)
            {
                var a = (int)Math.Clamp(Math.Ceiling((from - c.Time(0)) * c.Rate), 0, volts.Length);
                var b = (int)Math.Clamp((to - c.Time(0)) * c.Rate, a, volts.Length);
                if (b - a < 2)
                    return null;
                var part = volts.AsSpan(a, b - a);
                var (low, high) = (part[0], part[0]);
                foreach (var v in part)
                    (low, high) = (Math.Min(low, v), Math.Max(high, v));
                return (low, high);
            }
            if (Ends(shot, was.Volts) is { } on && Ends(record, now.Volts) is { } kept &&
                on.High - on.Low > 0.08 * (was.High - was.Low) && kept.High - kept.Low < 0.35 * (on.High - on.Low))
                return $"{was.Name} {Units.Volts(on.Low)}..{Units.Volts(on.High)} in the shot, {Units.Volts(kept.Low)}..{Units.Volts(kept.High)} in the record";
        }
        return null;
    }

    static readonly string[] DepthWords = ["1k", "10k", "100k", "1M", "10M"];                    // Depth
    static readonly string[] SpectrumWords = ["off", "ch1", "ch2", "both"];                     // SpectrumSource
    static readonly string[] SyncWords = ["trigin", "trigout", "passfail"];                     // SyncOutput
    static readonly string[] KindWords = ["edge", "video", "slope", "pulse"];                   // TriggerKind
    static readonly string[] Standards = ["ntsc", "pal", "secam"];                              // VideoStandard
    static readonly string[] VideoSyncs = ["line", "field", "odd", "even", "number"];           // VideoSync
    static readonly string[] Conditions = ["longer", "equal", "shorter"];                       // TimeCondition
    const long MostUnits = 1_000_000_000;       // of a holdoff ( 100 ns ) and of the trigger times ( 10 ns )
    const int BlockSamples = 65536, MostBlocks = 32; // what a Capture of a data file holds

    /// <summary>One input of the record memory as it comes.</summary>
    sealed class Part(D.MemoryStart head, int first, int end)
    {
        public readonly D.MemoryStart Head = head;
        public readonly int First = first, End = end;
        public readonly sbyte[] Codes = new sbyte[end - first];
        public int Got;
    }

    List<Part>? memory;                         // while the record memory is read
    (uint First, uint Length) asked;
    Action<string>? calibrating;

    static void RegisterCommands()
    {
        On.VDS3102_MemoryStart.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (o.memory == null)
                return; // another viewer reads
            var whole = (long)p.samples;
            var first = Math.Min(o.asked.First, whole);
            var end = first + Math.Min(o.asked.Length, whole - first);
            if (p.pairs) // whole (lowest, highest) pairs, as the instrument serves them
                (first, end) = (first & ~1L, Math.Min(end + 1 & ~1L, whole));
            o.memory.Add(new Part(p, (int)first, (int)end));
        });
        On.VDS3102_MemoryData.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (o.memory is not [.., var part] || p._codes is not { } codes || p.offset != part.First + part.Got || part.Got + codes.Count > part.Codes.Length)
                return;
            foreach (var code in codes)
                part.Codes[part.Got++] = (sbyte)code;
        });
        On.VDS3102_SelfCalibrationProgress.handlers += (p, c, _) =>
        {
            int step = p.step, steps = p.steps;
            c.Owner?.Heard(p.__id, o =>
            {
                o.calibrated = steps > 0 ? (double)step / steps : 0;
                o.calibrating?.Invoke($"self calibration {step} / {steps}");
            });
        };
        RegisterService();
    }

    // ------------------------------------------------------------------------------------------- what it does

    /// <summary>Captures go on.</summary>
    public void Run()
    {
        Refresh();
        Acquiring(true);
    }

    /// <summary>The present capture is held.</summary>
    public void Stop()
    {
        Refresh();
        Acquiring(false);
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow() => Keep(Force());

    /// <summary>The auto set of the instrument itself: it looks for a signal and sets inputs, time base and trigger.
    /// Returns when the instrument has finished; throws when it found no signal ( the defaults are set then ), got no
    /// records or did not start.</summary>
    public void AutoSet()
    {
        Refresh();
        try
        {
            // the instrument gives itself 5 s to start and 20 s to finish before it answers with a Problem
            Do(Packs.AutoSet.__id_, c => L.Actor0.Start.send_AutoSet(c), 40_000);
        }
        finally
        {
            Want(null);
            Forget();
        }
        Sync();
    }

    /// <summary>The instrument puts the trigger level in the middle of the signal.</summary>
    public void LevelToMiddle()
    {
        Refresh();
        Centrable(External);
        // the middle is measured on each record the instrument takes: a fresh one of the present settings. Not of an
        // armed single shot, which this would use up
        if (running && (alternate || mode != Packs.BasicTriggerMode.Single))
            Force();
        Want(null);
        Commit(c => L.Actor0.Start.send_VDS3102_LevelToMiddle(c));
    }

    /// <summary>The settings are stored in the flash of the instrument: it starts with them.</summary>
    double calibrated; // the share of the self calibration that is done

    public void SaveSettings() => Do(Packs.SaveSettings.__id_, c => L.Actor0.Start.send_SaveSettings(c), 15_000);

    /// <summary>The instrument calibrates itself, minutes; the probes off the inputs. progress: its steps.</summary>
    public void SelfCalibrate(Action<string>? progress = null)
    {
        calibrating = progress;
        try
        {
            using var calibrating_ = Busy.Step("self calibration, the instrument runs it");
            using var whole = Busy.Keep("the instrument calibrates itself and can not be stopped");
            calibrated = 0;
            Do(D.SelfCalibrate.__id_, c => L.Actor0.Start.send_VDS3102_SelfCalibrate(c), 660_000, () =>
            {
                Busy.Done(calibrated);
                return false;
            });
        }
        finally
        {
            calibrating = null;
        }
    }

    /// <summary>The calibration of the factory takes the place of the present one.</summary>
    public void RestoreFactoryCalibration() =>
        Do(D.RestoreFactoryCalibration.__id_, c => L.Actor0.Start.send_VDS3102_RestoreFactoryCalibration(c), 60_000);

    /// <summary>The instrument restarts: the link is gone for that time.</summary>
    public void Restart()
    {
        Connect();
        Send(c => L.Actor0.Start.send_Restart(c));
        Restarting();
    }

    /// <summary>The instrument is about to restart: the link to it is left, not lost.</summary>
    void Restarting()
    {
        Thread.Sleep(300);
        Leave();
        connection = null;
    }

    /// <summary>The network settings as the instrument keeps them.</summary>
    public D.Network Network
    {
        get
        {
            Refresh();
            return network ?? throw new ScopeException("the instrument has not told its network settings", Again);
        }
    }

    /// <summary>Stores network settings, only the fields set; taken after a restart.</summary>
    public void SetNetwork(D.Network p) => Commit(c => L.Actor0.Start.send(p, c));

    /// <summary>Whether the LAN is encrypted, and the fingerprints of the keys.</summary>
    public D.Security Security
    {
        get
        {
            Refresh();
            return security ?? throw new ScopeException("the instrument has not told about its keys", Again);
        }
    }

    static byte[] Fingerprint(byte[] publicKey) => SHA256.HashData(publicKey)[..16];

    static byte[] PublicOf(byte[] secret)
    {
        var pub = new byte[32];
        X25519.PublicKey(pub, secret);
        return pub;
    }

    static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);

    /// <summary>Makes new keys: this computer's secret and the instrument's public key go into the key file ( as
    /// adhoc_client.py, the page and gateway key= read it ), the instrument makes its own secret. Only public keys cross
    /// the link: the USB cable, the open network or an encrypted one. From then on the LAN takes this key only.</summary>
    public void SetKeys(string file)
    {
        var path = Local(file);
        if (File.Exists(path))
            throw new ScopeException($"{path} is there already: a key file is not written over", "give another: ks file=name");
        byte[] client = new byte[32], clientPublic = new byte[32];
        X25519.KeyPair(client, clientPublic);
        var pair = new D.PairKeys();
        pair.viewer_public(clientPublic);
        lock (gate)
            offered = null;
        Do(D.PairKeys.__id_, c => L.Actor0.Start.send(pair, c), 10_000, () => offered != null);
        var devicePublic = offered ?? throw new ScopeException("the instrument has offered no key", Again);

        // the file before the instrument takes them: keys that are taken and not kept would lock the LAN
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using (var to = new FileStream(path, FileMode.CreateNew))
            to.Write(Encoding.ASCII.GetBytes($"{{\n \"format\": \"vds3102-noise-kk-1\",\n \"client_secret\": \"{Hex(client)}\",\n" +
                                             $" \"client_public\": \"{Hex(clientPublic)}\",\n \"device_public\": \"{Hex(devicePublic)}\"\n}}\n"));
        var commit = new D.PairCommit();
        commit.instrument_public(devicePublic);
        var told = Problems;
        try
        {
            Do(D.PairCommit.__id_, c => L.Actor0.Start.send(commit, c), 10_000);
        }
        catch (ScopeException e)
        {
            bool refused;
            lock (gate)
                refused = problems.Skip(told).Any(p => p.Request == D.PairCommit.__id_);
            if (refused)
                File.Delete(path);
            throw new ScopeException(e.Message + (refused ? "" : $"\n{path} is kept: the instrument may have taken the keys"), "see: kc file=" + file);
        }
        // told before Done; not asked for again: a line over the LAN ends now
        D.Security? s;
        lock (gate)
            s = security;
        if (s == null || s.lan != D.LanSecurity.Encrypted || s._device == null || !s._device.SequenceEqual(Fingerprint(devicePublic)))
            throw new ScopeException($"the instrument does not show the new keys; {path} is kept", "see: k");
    }

    /// <summary>Removes the keys: the LAN is in the clear again. Over the USB cable or an encrypted LAN link.</summary>
    public void ClearKeys() => Do(D.ClearKeys.__id_, c => L.Actor0.Start.send_VDS3102_ClearKeys(c), 10_000);

    // ------------------------------------------------------------------------------------------- the record memory

    /// <summary>Stops the acquisition, if it runs, and reads its record memory, of the inputs asked for: the whole
    /// record, or length samples from offset. The record is as it was taken, whatever has been set since; of two inputs
    /// asked for, one that was off then is missing in what is returned ( both off: an error ). With peak detect the
    /// samples are (lowest, highest) pairs ( Capture.Pairs ). The acquisition is left stopped. The capture is kept as
    /// "last": whole beside its data file, which itself holds up to 2 M samples around the trigger.</summary>
    public Capture ReadMemory(bool ch1, bool ch2, uint? offset = null, uint? length = null)
    {
        if (!ch1 && !ch2)
            throw new ScopeException("no input asked for", "ch1, ch2 or both");
        Refresh();
        var stopped = running; // by this call: a cancel sets it going again
        if (running)
        {
            // the record is the one of now. A stopped instrument tells itself what its record holds
            if (ch1 && !sides[0].On || ch2 && !sides[1].On)
                throw new ScopeException("an input that is off has no record", "ch ch1 on, then me anew");
            Acquiring(false);
        }
        Thread.Sleep(700); // it must have stopped, and the frame it stopped in must have left
        var pack = new D.ReadMemory { ch1 = ch1, ch2 = ch2 };
        if (offset is { } from)
            pack.offset = from;
        if (length is { } count)
            pack.length = count;
        List<Part> parts;
        lock (gate)
        {
            memory = parts = [];
            asked = (offset ?? 0, length ?? uint.MaxValue);
        }
        try
        {
            using var reading = Busy.Step("reading the record memory");
            var inputs = (ch1 ? 1 : 0) + (ch2 ? 1 : 0);
            Do(D.ReadMemory.__id_, c => L.Actor0.Start.send(pack, c), 600_000, () =>
            {
                if (parts is [{ Codes.Length: > 0 } one, ..]) // every input has as many as the first
                    Busy.Done((double)parts.Sum(p => (long)p.Got) / ((long)one.Codes.Length * inputs));
                return false;
            });
        }
        catch (CancelledException) when (stopped)
        {
            Acquiring(true); // which also ends the reading: the instrument gives up the record
            throw;
        }
        finally
        {
            lock (gate)
                memory = null;
        }
        if (parts.Count == 0 || parts.Any(p => p.Got != p.Codes.Length || p.Codes.Length == 0))
            throw new ScopeException(parts.Count == 0 ? "the instrument has sent no record" : "a part of the record was lost", "repeat: me");
        return Keep(OfMemory(parts));
    }

    /// <summary>What the frequency counter of the instrument told with the last record read, Hz; null: nothing.</summary>
    public (double? Ch1, double? Ch2) MemoryCounter { get; private set; }

    Capture OfMemory(List<Part> parts)
    {
        double? Told(int channel) => parts.FirstOrDefault(p => ((int)p.Head.channel & 1) == channel)?.Head is { frequency_hz_hasValue: true } h
            ? h.frequency_hz : null;
        MemoryCounter = (Told(0), Told(1));
        var head = parts[0].Head;
        var peak = head.pairs;
        var channels = new List<Channel>();
        foreach (var part in parts)
        {
            var i = (int)part.Head.channel & 1;
            var zero = part.Head.zero_q8 / 256.0;
            var volt = part.Head.nv_per_code * 1e-9 * Probe(i);
            var volts = new float[part.Codes.Length];
            for (var k = 0; k < volts.Length; k++)
                volts[k] = (float)((part.Codes[k] - zero) * volt);
            channels.Add(new Channel($"ch{i + 1}", volts, (-CodeLimit - zero) * volt, (CodeLimit - zero) * volt));
        }

        // as a data file keeps it: several blocks an input; of the longest records, what is around the trigger
        var most = MostBlocks / parts.Count * BlockSamples;
        var blocks = new List<Packs.Block>();
        foreach (var part in parts)
        {
            var h = part.Head;
            var total = part.Codes.Length;
            var kept = Math.Min(total, most);
            var at = (int)Math.Clamp(-h.start / (long)h.period - part.First - kept / 2, 0, total - kept);
            if (peak)
                at &= ~1;
            var per = peak ? 2 : 1;
            for (var from = at; from < at + kept; from += BlockSamples)
            {
                var some = Math.Min(BlockSamples, at + kept - from);
                var bytes = new byte[some];
                for (var k = 0; k < some; k++)
                    bytes[k] = (byte)(part.Codes[from + k] + 128);
                var block = new Packs.Block
                {
                    tick_hz = h.tick_hz, period = h.period * (uint)per, start = h.start + (long)(part.First + from) * h.period,
                    format = Packs.SampleFormat.U8, divisor = 1, _codes = [.. bytes],
                };
                var slot = new Packs.Slot
                {
                    channel = (byte)((int)h.channel & 1), kind = Packs.SlotKind.Value, nv_per_code = h.nv_per_code,
                    zero_q8 = h.zero_q8 + 128 * 256, probe_tenths = (uint)Probe((int)h.channel & 1) * 10,
                };
                if (!peak)
                    Lists.Of(block.slots_new, slot);
                else
                    Lists.Of(block.slots_new, slot, new Packs.Slot
                    {
                        channel = slot.channel, kind = Packs.SlotKind.Max, nv_per_code = slot.nv_per_code, zero_q8 = slot.zero_q8, probe_tenths = slot.probe_tenths,
                    });
                if (peak)
                    block._slots![0].kind = Packs.SlotKind.Min;
                blocks.Add(block);
            }
        }
        var pack = new Packs.Capture { record = 0, triggered = true };
        Lists.Of(pack.blocks_new, [.. blocks]);

        var made = new Capture
        {
            Rate = head.tick_hz / (double)head.period, TriggerIndex = (int)Math.Round(-head.start / (double)head.period) - parts[0].First,
            Triggered = true, Channels = channels, Pairs = peak, Raw = pack, Longer = parts.Any(p => p.Codes.Length > most),
            Mode = "record memory" + (peak ? " acq=peak (lowest,highest) pairs" : "") + AcInputs(channels),
        };
        made.Chain();
        return made;
    }

    // ------------------------------------------------------------------------------------------- the counter, watching

    /// <summary>The frequency counter of the instrument, Hz of CH1 and CH2. It counts crossings of the middle of the
    /// signal, and only of an input the trigger has fired on: 0 - no frequency ( the other input among them ); null -
    /// nothing was told in that time or before in this session.</summary>
    public (double? Ch1, double? Ch2) Counter(double seconds = 2)
    {
        Refresh();
        var since = Environment.TickCount64;
        Frames();
        Wait(() => silent != null || counter.Where((c, i) => sides[i].On).All(c => c is { } told && told.At >= since), seconds * 1000);
        Silent();
        lock (gate)
            return (counter[0]?.Hz, counter[1]?.Hz);
    }

    /// <summary>What the last reading of the counter was made of: ": 1000 periods in 1 s"; "" - not told.</summary>
    string CounterGate(int channel)
    {
        lock (gate)
            return counter[channel] is { Edges: > 0, GateUs: > 0 } c ? $": {c.Edges} periods in {Units.Si(c.GateUs * 1e-6, "s", 4)}" : "";
    }

    /// <summary>Tells what changes on the instrument ( by other viewers, its auto set, the trigger ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Refresh();
        string Now()
        {
            var text = Settings();
            lock (gate)
                return text + string.Concat(counter.Select((c, i) => c is { } f && f.Hz > 0 ? $"\ncounter ch{i + 1} {Units.Si(f.Hz, "Hz", 6)}" : ""));
        }
        Frames(); // the counter comes with the captures
        var seen = Now();
        told(seen);
        var until = Environment.TickCount64 + (long)(seconds * 1000);
        while (Environment.TickCount64 < until)
        {
            Busy.Sleep(100);
            if (broken != null)
                throw new ScopeException("link: " + broken, Again);
            Silent();
            var now = Now();
            if (now == seen)
                continue;
            var before = seen.Split('\n').ToHashSet();
            told(Units.Fixed(seconds - (until - Environment.TickCount64) / 1000.0, 1) + "s: " + string.Join("\n  ", now.Split('\n').Where(l => !before.Contains(l))));
            seen = now;
        }
    }

    // ------------------------------------------------------------------------------------------- the words

    static string Ip(uint a) => $"{a >> 24}.{a >> 16 & 255}.{a >> 8 & 255}.{a & 255}";

    static uint IpOf(string text, string key)
    {
        var parts = text.Split('.');
        var bytes = new byte[4];
        if (parts.Length != 4 || parts.Where((p, i) => !byte.TryParse(p, out bytes[i])).Any())
            throw new ScopeException($"bad value {key}={text}", $"{key}=a.b.c.d");
        return (uint)(bytes[0] << 24 | bytes[1] << 16 | bytes[2] << 8 | bytes[3]);
    }

    static byte[] MacOf(string text)
    {
        var parts = text.Split(':', '-');
        var bytes = new byte[6];
        if (parts.Length != 6 || parts.Where((p, i) => !byte.TryParse(p, System.Globalization.NumberStyles.HexNumber, null, out bytes[i])).Any() || (bytes[0] & 1) != 0)
            throw new ScopeException($"bad value mac={text}", "mac=00:11:22:33:44:55, the first byte even ( a group address is none of one device )");
        return bytes;
    }

    const int MostName = 31;    // characters of the owner's name of the instrument

    static string NetworkWords(D.Network n)
    {
        static string OnOff(bool there, bool on) => !there ? "?" : on ? "on" : "off";
        var text = new StringBuilder($"lan {OnOff(n.enabled_hasValue, n.enabled)} dhcp={OnOff(n.dhcp_hasValue, n.dhcp)} " +
                                     $"address={Ip(n.address)} mask={Ip(n.mask)} router={Ip(n.gateway)} tcpport={n.port} web={OnOff(n.web_hasValue, n.web)} " +
                                     $"mac={(n._mac is { } m ? string.Join(':', m.Select(b => b.ToString("x2"))) : "?")} name=\"{n.name}\"");
        // what the instrument tells of itself: in effect now, how it is found
        if (n.current_address_hasValue)
            text.Append($"\nnow {Ip(n.current_address)} mask={Ip(n.current_mask)} router={Ip(n.current_gateway)}" +
                        (n.origin_hasValue ? $" ( {n.origin.ToString().ToLowerInvariant()} )" : "") +
                        (n.link_hasValue ? n.link ? ", the cable is connected" : ", no link" : ""));
        if (n.hostname is { Length: > 0 } host)
            text.Append($"\nfound as {host}.local");
        if (n.web_page_bytes_hasValue)
            text.Append(n.web_page_bytes > 0 ? $"\nviewer page in the instrument: {n.web_page_bytes} bytes" : "\nno viewer page is stored in the instrument ( fw )");
        return text.ToString();
    }

    string KeyWords()
    {
        if (security is not { } s)
            return "the instrument has not told about its keys";
        var keys = s._device is { } d
            ? $"\nfingerprints: instrument {Hex(d)}" + (s._viewer is { } v ? $", viewer {Hex(v)}" : "")
            : "\nthere are no keys";
        return $"LAN: {LanWords()}{keys}";
    }

    /// <summary>Every setting of the instrument, with the command that changes it.</summary>
    string InstrumentSettings()
    {
        lock (gate)
        {
            var i = Edited;
            var n = numbers[i];
            string OnOffWord(bool on) => on ? "on" : "off";
            var of = alternate ? $" of ch{i + 1} ( src= picks the input )" : "";
            static string Row(string name, string value, string how) => $"{name,-18} {value,-34} {how}";
            string Input(int c) => Row($"ch{c + 1}", $"invert {OnOffWord(sides[c].Invert)}, 20 MHz limit {OnOffWord(sides[c].Limit)}", $"ch ch{c + 1} invert= bw=");
            return string.Join('\n',
                Row("record length", DepthWords[depth], "tb depth="),
                Row("averages", $"{Averaged[averages]}", "tb averages=   ( with acq=avg )"),
                Row("envelope", OnOffWord(envelope), "tb envelope="),
                Row("high resolution", OnOffWord(hires), "tb hires="),
                Input(0),
                Input(1),
                Row("alternate trigger", OnOffWord(alternate), "tg alternate="),
                Row("external trigger", OnOffWord(External), "tg src=ext"),
                Row("noise reject", $"{hysteresis} codes", "tg hyst=1..60 | noise=auto"),
                Row($"trigger kind{of}", KindWords[(int)n.Kind], "tg kind="),
                Row($"holdoff{of}", Duration(n.Holdoff, 1e-7), "tg holdoff="),
                Row("time tolerance", $"{tolerance}%", "tg tolerance=1..50"),
                Row("pulse", $"{(n.PulseWhen < D.TimeCondition.NegativeLonger ? "positive" : "negative")} {Conditions[(int)n.PulseWhen % 3]}, width {Duration(n.Width, 1e-8)}",
                    "pw polarity= when= width="),
                Row("slope", $"{(n.SlopeWhen < D.TimeCondition.NegativeLonger ? "rise" : "fall")} {Conditions[(int)n.SlopeWhen % 3]}, time {Duration(n.Time, 1e-8)}, codes {n.Upper}/{n.Lower}",
                    "sl polarity= when= time= upper= lower="),
                Row("video", $"{Standards[(int)n.Standard]} sync={VideoSyncs[(int)n.Sync]} line={n.Line}", "vd standard= sync= line="),
                Row("qualified trigger", Qualified ?? "none", "tg kind=runt|window|dropout"),
                Row("runt", QualifiedWords("runt")["kind=runt ".Length..], "ru polarity= upper= lower="),
                Row("window", QualifiedWords("window")["kind=window ".Length..], "bd when= upper= lower="),
                Row("dropout", QualifiedWords("dropout")["kind=dropout ".Length..], "do stuck= time= level="),
                Row("fft sampling", SpectrumWords[(int)spectrum], "ff"),
                Row("sync connector", SyncWords[(int)sync], "op sync="),
                Row("pass/fail output", OnOffWord(passFail), "op passfail="))
                + (Company() is [] ? "\nconnected to the instrument: this program only" : ""); // others are told under the state
        }
    }

    /// <summary>All that can be told of the instrument, in one text.</summary>
    string Report()
    {
        var info = Info();
        var text = new StringBuilder($"{info}\nfirmware {Identity?.firmware ?? "?"}\n\n{State()}\n\n{InstrumentSettings()}\n\n");
        text.Append(network is { } n ? NetworkWords(n) : "network: not told").Append('\n').Append(KeyWords());
        return text.ToString();
    }

    public override string Extras => """
        fo                      force: a capture now, whatever the trigger says
        r / x                   run / stop: captures go on / hold the present one, with the settings it was taken with
        sn [wait=10] [name=x]   one shot: armed, waited for, held; the trigger mode is as before after it
        as                      autoset: the instrument's own automatic setup ( a is the computer's ), waited for; it
              says when it found no signal ( the defaults are set then )
        ch ch1|ch2|both [on|off]     channel: one input, or both alike
              [range=V|vdiv=V] [coupling=dc|ac|gnd] [zero=div|V] [invert=on|off] [bw=on|off] [probe=1|10|100|1000]
              [volts=lo..hi] [rail=V]     range and zero for a signal of these volts: volts=0..15V, rail=3.3
              zero: where 0 V stands above the middle, 2div or -1.5V; on a coarse range the instrument reaches only some
              11 to 12 div and takes that; a trigger level of this input stays at its voltage; bw=on: the 20 MHz limit;
              no setting: its state
        tb [div=1ms|span=20ms] [pre=%|delay=s]        timebase
              [acq=sample|avg|peak] [averages=4|16|64|128] [depth=1k|10k|100k|1M|10M] [envelope=on|off] [hires=on|off]
              div: of the 20 divisions of the screen; pre: the trigger's place, under 0 or over 100 it is off the screen;
              delay: from the trigger to the middle of the screen; depth: the record memory; envelope: records that come
              faster than the link takes them are folded into a min/max envelope ( on after a start, not stored ); hires:
              finer values of the same record ( needs 4 readings or more a column: a deep record, not acq=peak, not ff )
        tg [mode=auto|normal|single]                  trigger
              [src=ch1|ch2|ext] [kind=edge|video|slope|pulse|runt|window|dropout] [alternate=on|off] [edge=rise|fall] [level=V|mid]
              [code=-125..125] [hyst=1..60|0.2V|noise=auto] [holdoff=s] [tolerance=1..50] [try=4s]
              try=: then counts the shots that fire in that time, the mode as before; code: the level as codes above the middle ( 25 a division; the external input has no volts ); hyst: the noise
              reject in codes; noise=auto: an eighth of the signal's swing, 4..14; alternate: the inputs in turn, src= picks
              whose kind, level, holdoff and numbers are meant; tolerance: per cent of a time taken as equal to it;
              level=mid: the instrument's own, not with src=ext or kind=video; while alternate it centres both inputs
              the numbers of the kind may go in the same line: tg kind=dropout stuck=low time=10ms
              runt, window, dropout: qualified by the instrument on ch1 or ch2 ( not alternate, not ext ), wait as in
              normal mode; level= moves their thresholds together, edge= is the polarity of runt
        pw [polarity=pos|neg] [when=longer|equal|shorter] [width=1us] [level=V]      pulse trigger numbers
              tg kind=pulse uses them; width: 10ns..10s
        sl [polarity=rise|fall] [when=longer|equal|shorter]                          slope trigger numbers
              [time=1us] [upper=V] [lower=V] [uppercode=] [lowercode=]
              tg kind=slope uses them: the time from one threshold to the other; the codes are -125..125 as of tg code=,
              the only way to give thresholds of the external input
        vd [standard=ntsc|pal|secam] [sync=line|field|odd|even|number] [line=1..625]     video trigger ( tg kind=video )
        ru [polarity=rise|fall] [upper=V] [lower=V] [uppercode=] [lowercode=]          runt trigger numbers
              tg kind=runt: a pulse that crosses one threshold and turns back before the other
        bd [when=leave|enter] [upper=V] [lower=V] [uppercode=] [lowercode=]            window trigger numbers
              tg kind=window: the signal leaves the band between the thresholds, or enters it
        do [stuck=low|high] [time=1us] [level=V] [code=]                                  dropout trigger numbers
              tg kind=dropout: the signal stays below ( low ) or above ( high ) the level longer than time, 10ns..10s
        lm                      level to the middle: the instrument puts the trigger level in the middle of the signal
        ff [off|ch1|ch2|both]                         FFT sampling of the instrument: captures for a spectrum, then f;
              the mode turns on the inputs it takes and no other; ff off brings back those that were on
        op [sync=trigin|trigout|passfail] [passfail=on|off]    outputs: the sync connector, the pass/fail output;
              an output is refused while src=ext: the connector is the trigger input then
        ge [on|off|1kHz] [duty=50%]     generator: a 3.3 V square wave on the sync connector, 0.1 Hz .. 50 kHz; the
              connector is set to pass / fail for it; no word: its state
        zm start:length [...] [name=x]  zoom: up to 4 parts of the record finer than a capture, times from the trigger
              ( zm 0:10us -5us:2us ); each is a capture, the last one is kept as last ( name=: x, x2, x3, x4 )
        hy [on|off]             history: the instrument keeps its captures; no word: whether, how many
        hy back=n [name=x]      the capture n before the newest kept, as the last capture; the acquisition is left stopped
        mk [make [ch1|ch2|both] [up=0.2] [side=0.1]|on|off|clear] [stop=on|off]    mask test: the instrument checks
              every record against limits; make: around the present capture, that many divisions above and below and
              left and right; stop=on: it stops on a failure; no word: the counts
              ge, zm, hy and mk need the firmware of 31.12.2026 or later
        co [s=2]                the frequency counter of the instrument ( only of an input the trigger has fired on;
              else measured here )
        me [ch1|ch2|both] [offset=0] [length=n] [name=x] [resume=yes]      memory: the record memory
              stops and reads it, up to 10M samples an input, as the last capture, which every command reads
              whole; offset, length: a part of it; the acquisition is left stopped ( r ). A record keeps the
              settings and inputs it was taken with, whatever is set since; acq=peak: (lowest, highest) pairs
        sg                      settings: the state, then every setting of the instrument with the command that changes it
        sg save=name / load=name   all the settings kept on the computer under a name / set again ( u takes a load back )
        ss confirm=yes          save the settings in the instrument: it starts with them
        sf confirm=yes          self calibration, minutes, the probes off the inputs; it changes the calibration for good
        rz confirm=yes          restore calibration: the factory one takes the place of the present one
        ne [address=a.b.c.d] [mask=] [router=] [tcpport=3000] [mac=xx:..] [enabled=on|off] [dhcp=on|off] [web=on|off]
              [name=text] confirm=yes      network settings of the instrument ( router: its default gateway; tcpport:
              the port it listens on; web: the viewer page it serves itself; name: the owner's, shown in network lists ),
              kept in it, the address, port and dhcp taken after a restart; no setting: what they are and what is in effect
        k                       keys: whether the LAN is encrypted, the fingerprints of the keys
        ks [file=path] confirm=yes      set new keys, over USB or the network: the key file ( gw key=FILE ) gets this
              computer's secret and the instrument's public key, the instrument makes its own secret; from then on the
              LAN takes this key only; default file captures/vds3102-lan.key
        kc [file=path]          check whether a key file fits the keys the instrument has
        kx confirm=yes          clear the keys, over USB or an encrypted link: the LAN in the clear again
        fw <file> [confirm=yes]  write a firmware ( then a restart ) or the viewer page the instrument serves ( a file of
              tools/web_page.py ); without confirm=yes it only checks the file; over the LAN only with keys made over USB
        rs confirm=yes          restart the instrument: the link is gone meanwhile
        rp [file=path]          report: all of the instrument in one text: info, settings, network, keys
        mn <s>                  monitor what changes on the instrument ( another viewer, the trigger state, the counter )
        fl [file=path] [offset=0] [length=n]      flash memory: a copy of it ( 4 MB; the key store reads as FF )
        ct [file=path]          calibration tables as the instrument keeps them
        cs [file=path]          calibration script ( the factory calibration as text ) into a file
        y                       factory adjustment: it changes the calibration or the identity of the instrument;
              read h y first; its commands are those below
        yd ch1|ch2 set=zero|step vdiv=V clock=800m|1g value=n confirm=yes   offset DAC ( in use: the 800m table )
        ys ch1|ch2 multiple=n confirm=yes                                                 trigger shift
        yf table=which|range|two|one clock=800m|1g [index=0..10] value=n confirm=yes        full scale of the converter
        yg mode=0..3 branch=0..7 vdiv=V value=-128..127 confirm=yes                        fine gain of a converter branch
        yc ch1|ch2 vdiv=V value=n [one=on] confirm=yes                                    coarse gain code
        yv ch1|ch2 edge=rise|fall value=n confirm=yes                                     trigger comparator value
        ya confirm=yes                                                                    ADC phase: the next of four
        yi [hardware=text] [serial=a,b,c] confirm=yes                                     identity: board and serial
        yt [factory=on] confirm=yes                                                       store the tables
        yr file=path confirm=yes                                                          script: write it as factory
        yo confirm=yes          bench calibration: start it
        yn [wait=10]            bench calibration: the next request of what the generator is to give
        yk confirm=yes          bench calibration: accept, the generator gives what was asked
        yj                      bench calibration: reject the request
        yx confirm=yes          bench calibration: abort
        """;

    public override string ApiExtras => """

        The VDS3102 has more: using var v = Instrument.Open<Vds3102>();
            v.Run()  v.Stop()  v.ForceNow()  v.AutoSet()  v.LevelToMiddle()  v.Monitoring(seconds, line => ...)
            v.ReadMemory(ch1: true, ch2: false, offset: null, length: null) -> Capture      // stops the acquisition;
                Capture.Pairs: peak detect, the samples are (lowest, highest) pairs
            v.ReadZoom((start, length), ...) -> captures: parts of the record in detail, seconds from the trigger
            v.History v.SetHistory(on) v.ReadPast(back) -> (Capture, AgeMs)                  // the captures it keeps
            v.MakeMask(ch1, ch2, vertical, horizontal) v.ClearMask() v.SetMaskTest(on, stopOnFail) v.MaskState
            v.SetSquareWave(on, hz, duty) v.SquareWave                                        // on the sync connector
            v.Counter(seconds) -> (Ch1, Ch2) Hz; 0: none ( only an input the trigger has fired on is counted )
            v.Change(pack): VDS3102_.Vertical Horizontal Trigger EdgeTrigger PulseTrigger SlopeTrigger VideoTrigger Spectrum Outputs
                RuntTrigger WindowTrigger DropoutTrigger HighResolution
                ( a line `using VDS3102_ = org.unirail.AdHocScope.Viewer.VDS3102_;` names them: the whole namespace has a
              Capture of its own, which clashes. Only the fields set are changed )
            v.SaveSettings()  v.SelfCalibrate(line => ...)  v.RestoreFactoryCalibration()  v.Restart()     // for good: no confirm here
            v.ReadFlash(offset, length) -> byte[]  v.ReadCalibrationTables() -> text  v.ReadCalibrationScript() -> byte[]
            v.Change(pack): VDS3102_.OffsetDac TriggerShift FullScale FineGain CoarseGain TriggerValue     // factory: no confirm here
            v.NextAdcPhase()  v.SetIdentity(hardware, serial)  v.StoreCalibration(factory)  v.WriteCalibrationScript(bytes)
            v.Bench(step)  v.BenchNext(seconds) -> (Item, Value)?                        // the factory bench
            v.Snapshot() -> the settings as command lines ( undo and redo of the command line go by them )
            v.Network  v.SetNetwork(pack)  v.Security  v.SetKeys(file)  v.ClearKeys()                       // keys
            v.UpdateInstrument(bytes, line => ...)                              // a firmware or the viewer page: no confirm here
            inputs "ch1" "ch2"; no logic lines, no stream
        """;

    static string FromTrigger(Capture c, int sample) => Units.Si(c.Time(sample), "s", 6);

    /// <summary>Says so when a full scale asked for is taken as another: the ranges go in steps.</summary>
    void RangeTaken(string asked, double full, D.Range taken, int i)
    {
        var given = Constants.DIVISIONS_Y * (Constants.UV_PER_DIV[(int)taken] / 1e6) * Probe(i);
        if (Math.Abs(given - full) > 0.01 * full)
            Console.WriteLine($"{asked} is all 10 divisions and the ranges go in steps: ch{i + 1} has {Units.Volts(given)}" +
                              (given < full ? ", the widest there is" : ", the next that holds it"));
    }

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var typed = Codes.Line(string.Join(' ', words.Take(2).Prepend(name))).Split(' ')[0]; // the code, to say back
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        double? Number(string key, char kind) => Key(key) is { } text ? Units.Parse(text, kind, key) : null;
        bool OnOff(string value, string key) => value.ToLowerInvariant() switch
        {
            "on" or "1" or "true" => true,
            "off" or "0" or "false" => false,
            _ => throw new ScopeException($"{typed}: bad value {key}={value}", "on or off"),
        };
        bool? Switch(string key) => Key(key) is { } text ? OnOff(text, key) : null;
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", $"see h {typed}");
        int Within(string key, double v, int low, int high) =>
            v >= low && v <= high ? (int)Math.Round(v) : throw new ScopeException($"{typed}: bad value {key}={Units.Fixed(v, 3)}", $"{key} is {low}..{high}");
        void Done()
        {
            if (values.Count > 0)
                throw new ScopeException($"{typed}: unknown {string.Join(' ', values.Keys.Select(k => k + "="))}", $"see h {typed}");
        }
        void Words(int most)
        {
            if (words.Count > most)
                throw new ScopeException($"{typed}: not understood: {string.Join(' ', words.Skip(most))}", $"see h {typed}");
        }
        bool Confirmed(string would)
        {
            var yes = Key("confirm") is "yes";
            Done();
            if (!yes)
                Console.WriteLine($"nothing is done. {typed} would {would}\n  -> to do it, repeat with confirm=yes");
            else
                _ = Busy.Keep(FirmwareImage.Unbroken);
            return yes;
        }
        long Units10(string key, double seconds, double unit)
        {
            var units = Math.Round(seconds / unit);
            return units >= (unit > 5e-8 ? 0 : 1) && units <= MostUnits ? (long)units :
                throw new ScopeException($"{typed}: bad value {key}={Units.Si(seconds, "s")}", $"{key} is {Units.Si(unit, "s")} .. {Units.Si(MostUnits * unit, "s")}");
        }
        /// of an input: its range and zero make codes of the volts at the probe tip
        sbyte Code(string key, double volts, int channel)
        {
            var code = Math.Round(volts / (Unit(channel) * Probe(channel))) + sides[channel].Zero;
            return code is >= -LevelLimit and <= LevelLimit ? (sbyte)code :
                throw new ScopeException($"{typed}: {key}={Units.Volts(volts)} is off the screen of ch{channel + 1}",
                    $"{Units.Volts(VoltsOfCode(channel, -LevelLimit))}..{Units.Volts(VoltsOfCode(channel, LevelLimit))}");
        }
        // a whole number that must be given
        long Whole(string key, double? v, long low, long high) =>
            v is not { } x ? throw new ScopeException($"{typed}: give {key}=", $"{key} is {low}..{high}") :
            x >= low && x <= high && x == Math.Floor(x) ? (long)x :
            throw new ScopeException($"{typed}: bad value {key}={Units.Fixed(x, 3)}", $"{key} is a whole number {low}..{high}");
        // where a file that is read from the instrument goes: one that is there is not written over
        string New(string? named, string other)
        {
            var path = named != null ? Local(named) : Path.Combine(Folder, other);
            if (File.Exists(path))
                throw new ScopeException($"{typed}: {path} is there already: it is not written over", "give another: file=name");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            return path;
        }
        // src= while alternate: whose numbers
        void Picked()
        {
            if (Key("src") is not { } word)
                return;
            edited = SourceOf(word) switch
            {
                D.TriggerSource.External => throw new ScopeException($"{typed}: the external input has no numbers of its own", "src=ch1|ch2"),
                var s => (int)s,
            };
        }

        // the words other instruments have for the same
        if (name == "vertical")
            name = "channel";
        if (name == "horizontal")
            name = "timebase";

        switch (name)
        {
            case "force":
                Words(0);
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "run" or "stop":
                Words(0);
                Done();
                var went = running;
                if (name == "run") Run(); else Stop();
                Console.WriteLine(name == "stop" ? $"stopped{(went ? "" : " ( it was already )")}: the capture is held, with the settings it was taken with ( r goes on )" :
                    $"running{(went && running ? " ( it was already )" : "")}{(!alternate && mode == Packs.BasicTriggerMode.Single ? ", trig=single: one shot is armed ( se trig=auto for captures that go on )" : $", trig={TriggerModes[(int)mode]}")}");
                return true;
            case "single":
            {
                // the trigger mode is as before after the shot, so that r and c go on as they did; the shot is held
                Words(0);
                var within = Number("wait", 's') ?? 10;
                var keep = Key("name");
                Done();
                Refresh();
                if (alternate)
                    throw new ScopeException("no single shot while the trigger is alternate", "tg alternate=off src=ch1|ch2");
                var (before, went2) = (mode, running);
                var shot = false;
                try
                {
                    var one = Capture(new Setup { Trigger = "single" }, within);
                    shot = true;
                    if (keep != null)
                        Save(keep, one);
                    Console.WriteLine(one);
                }
                finally
                {
                    if (before != Packs.BasicTriggerMode.Single)
                        Change(new D.Trigger { channel = (Packs.TwoChannels)Edited, mode = before });
                    Refresh();
                    if (running != (went2 && !shot))
                        Acquiring(went2 && !shot);
                }
                Console.WriteLine($"the shot is held ( also name=shot ): c, m and the analyses read it; r goes on ( trig={TriggerModes[(int)mode]} as before )");
                return true;
            }
            case "autoset":
                Words(0);
                Done();
                AutoSet();
                Console.WriteLine(Settings());
                return true;
            case "levelmid":
                Words(0);
                Done();
                Refresh();
                LevelToMiddle();
                Console.WriteLine(TriggerWords());
                return true;
            case "channel":
            {
                // ch ch1 ch2 ... | ch both ...: the same for each
                var named = words.TakeWhile(w => w.ToLowerInvariant() is "ch1" or "ch2" or "both").SelectMany(w => w.ToLowerInvariant() == "both" ? ["ch1", "ch2"] : new[] { w.ToLowerInvariant() }).Distinct().ToArray();
                if (words.Count == 0 && values.Count == 0)
                    named = ["ch1", "ch2"]; // ch alone tells both
                if (named.Length > 1)
                {
                    var rest = words.SkipWhile(w => w.ToLowerInvariant() is "ch1" or "ch2" or "both").ToArray();
                    foreach (var one in named)
                        Command(name, [one, .. rest], new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase));
                    return true;
                }
                Words(2);
                var i = Word(0, "ch1 or ch2").ToLowerInvariant() switch
                {
                    "ch1" => 0, "ch2" => 1, var w => throw new ScopeException($"{typed}: no input {w}", "ch1 or ch2"),
                };
                var v = new D.Vertical { channel = (Packs.TwoChannels)i };
                var changed = false;
                if (words.Count > 1)
                    (v.on, changed) = (OnOff(words[1], "channel"), true);
                var probe = Number("probe", 'n');
                if (probe is { } factor && !Profile.Probes.Contains((int)factor))
                    throw new ScopeException($"{typed}: bad value probe={Units.Fixed(factor, 0)}", "probe=" + string.Join('|', Profile.Probes));
                if (Key("coupling") is { } coupling)
                    (v.coupling, changed) = ((Packs.Coupling)OneOf(coupling, Couplings, "coupling"), true);
                if (Switch("invert") is { } invert)
                    (v.invert, changed) = (invert, true);
                if (Switch("bw") is { } limit)
                    (v.bandwidth_limit, changed) = (limit, true);
                var (vdiv, range, zero) = (Number("vdiv", 'v'), Number("range", 'v'), Key("zero"));
                // volts=lo..hi ( rail=V: 0..1.2 V ): range and zero are the program's to work out
                (double Low, double High)? window = null;
                if (Key("volts") is { } told)
                    window = told.Split("..") is [var low, var high] && Units.Parse(low, 'v', "volts") is var bottom && Units.Parse(high, 'v', "volts") is var top && top > bottom
                        ? (bottom, top) : throw new ScopeException($"{typed}: bad value volts={told}", "volts=lowest..highest, as volts=0..15V");
                if (Number("rail", 'v') is { } rail)
                    window = rail >= 0 ? (0, 1.25 * rail) : (1.25 * rail, 0);
                if (window != null && (vdiv ?? range) != null || window != null && zero != null)
                    throw new ScopeException($"{typed}: volts= ( rail= ) sets range and zero itself", "give either volts=, or range=/vdiv= and zero=");
                Done();
                if (probe is { } x)
                    Set(i == 0 ? new Setup { Probe1 = (int)x } : new Setup { Probe2 = (int)x });
                else
                    Refresh();
                if (range is { } full)
                {
                    (v.volts_div, changed) = (ForRange(full, Probe(i)), true);
                    RangeTaken($"range={Units.Volts(full)}", full, v.volts_div, i);
                }
                if (vdiv is { } volts)
                {
                    var of = Probe(i);
                    var at = Array.FindIndex(Constants.UV_PER_DIV, uv => Math.Abs(uv / 1e6 * of - volts) < volts * 0.001);
                    (v.volts_div, changed) = (at >= 0 ? (D.Range)at : throw new ScopeException($"no {Units.Si(volts, "V")}/div",
                        $"with probe x{of}: " + string.Join(' ', Constants.UV_PER_DIV.Select(uv => Units.Si(uv / 1e6 * of, "V")))), true);
                }
                if (zero != null)
                {
                    var per = Constants.UV_PER_DIV[v.volts_div_hasValue ? (int)v.volts_div : sides[i].Range] / 1e6 * Probe(i);
                    var codes = zero.EndsWith("div", StringComparison.OrdinalIgnoreCase) ? Units.Parse(zero[..^3], 'n', "zero") * Steps
                        : zero.EndsWith('v') || zero.EndsWith('V') ? Units.Parse(zero, 'v', "zero") / per * Steps
                        : Units.Parse(zero, 'n', "zero") * Steps;
                    (v.zero, changed) = ((short)Within("zero ( codes )", Math.Round(codes), -ZeroLimit, ZeroLimit), true);
                }
                if (changed)
                {
                    var was = Points(i);
                    var placed = sides[i].Zero;
                    Change(v);
                    // the instrument takes what its offset DAC reaches: the position it tells is the one that holds
                    static string Divisions(int codes) => Units.Fixed(codes / (double)Steps, 2) + "div";
                    if (v.zero_hasValue && sides[i].Zero != v.zero)
                        Console.WriteLine($"zero={Divisions(v.zero)} is beyond the reach on this range: the instrument has taken {Divisions(sides[i].Zero)}");
                    else if (!v.zero_hasValue && sides[i].Zero != placed)
                        Console.WriteLine($"this range reaches less: the instrument has moved zero from {Divisions(placed)} to {Divisions(sides[i].Zero)}");
                    KeepPoints(was, i);
                }
                if (window is { } shown)
                {
                    var was = Points(i);
                    Cover($"ch{i + 1}", shown.Low, shown.High);
                    KeepPoints(was, i);
                }
                Console.WriteLine(VerticalWords(i));
                return true;
            }
            case "timebase":
            {
                Words(0);
                var h = new D.Horizontal();
                var changed = false;
                if (Switch("envelope") is { } folded)
                    (h.envelope, changed) = (folded, true);
                var fine = Switch("hires");
                var (div, pre, delay) = (Number("div", 's') ?? Number("tdiv", 's'), Number("pre", '%'), Number("delay", 's'));
                var screenAsked = Number("span", 's');
                if (screenAsked is { } screen)
                    div = div == null && screen > 0 ? Constants.PS_PER_DIV[ForSpan(screen)] * 1e-12 : throw new ScopeException($"{typed}: give span= or div=, over 0", "div: one of 20 across the screen");
                if (div is { } seconds)
                {
                    var at = Array.FindIndex(Constants.PS_PER_DIV, ps => Math.Abs(ps * 1e-12 - seconds) < seconds * 0.001);
                    (h.time_base, changed) = (at >= 0 ? (byte)at : throw new ScopeException($"no {Units.Si(seconds, "s")}/div",
                        string.Join(' ', Constants.PS_PER_DIV.Select(ps => Units.Si(ps * 1e-12, "s")))), true);
                }
                if (Key("acq") is { } acq)
                    (h.acquire, changed) = ((Packs.BasicAcquire)OneOf(acq, Acquires, "acq"), true);
                if (Number("averages", 'n') is { } means)
                    (h.averages, changed) = (Array.IndexOf(Averaged, (int)means) is var k and >= 0 ? (D.Averages)k :
                        throw new ScopeException($"{typed}: bad value averages={Units.Fixed(means, 0)}", "averages=4|16|64|128"), true);
                if (Number("depth", 'n') is { } samples)
                    (h.depth, changed) = (Array.IndexOf(Constants.RECORD_LENGTHS, (uint)samples) is var k and >= 0 ? (D.Depth)k :
                        throw new ScopeException($"{typed}: bad value depth={Units.Fixed(samples, 0)}", "depth=" + string.Join('|', DepthWords)), true);
                Done();
                Refresh();
                if (pre is { } p)
                    (h.position, changed) = (PositionOf(p), true);
                if (delay is { } late)
                {
                    var step = (h.time_base_hasValue ? Constants.PS_PER_DIV[h.time_base] : Constants.PS_PER_DIV[timeBase]) * 1e-12 / 50;
                    (h.position, changed) = (Within("delay ( columns, 50 a division )", Math.Round(late / step), PositionMin, PositionMax), true);
                }
                if (changed)
                    Change(h);
                if (fine is { } high)
                    Change(new D.HighResolution { on = high });
                if (screenAsked is { } span && Math.Abs(Divisions * TimeDivSeconds - span) > 0.01 * span)
                    Console.WriteLine($"span={Units.Si(span, "s")} is taken as {Units.Si(Divisions * TimeDivSeconds, "s")}: the time bases go in steps");
                if (fine == true && !hires)
                    Console.WriteLine("hires=on was not taken: it needs 4 readings or more a column of the screen - a deeper record ( depth= ) or a slower time base, not acq=peak, not ff");
                Console.WriteLine($"{Units.Si(TimeDivSeconds, "s")}/div, pre={Units.Fixed(Pretrigger, 1)}% ( delay {Units.Si(position * TimeDivSeconds / 50, "s", 4)} ), " +
                                  $"acq={Acquires[(int)acquire]}{(acquire == Packs.BasicAcquire.Average ? $" of {Averaged[averages]}" : "")}, depth={DepthWords[depth]}, envelope={(envelope ? "on" : "off")}, " +
                                  $"hires={(hires ? "on" : "off")}");
                return true;
            }
            case "trigger":
            {
                Words(0);
                var alt = Switch("alternate");
                var (src, mode_, kind, edge) = (Key("src"), Key("mode"), Key("kind"), Key("edge"));
                // stuck= belongs to the dropout trigger alone: it names the kind
                var apart = kind != null && QualifiedKinds.Contains(kind.ToLowerInvariant()) ? kind.ToLowerInvariant() :
                    kind == null && values.ContainsKey("stuck") ? "dropout" : null;
                if (apart != null)
                    kind = null;
                var (level, code, noise) = (Key("level"), Number("code", 'n'), Key("noise"));
                var (hystText, holdoff, tol) = (Key("hyst"), Number("holdoff", 's'), Number("tolerance", '%'));
                // the numbers of the kind named in the same line go to its own command after
                var numbered = (apart ?? kind?.ToLowerInvariant()) switch
                {
                    "dropout" => ("dropout", new[] { "stuck", "time" }), "runt" => ("runt", ["polarity", "upper", "lower"]),
                    "window" => ("band", ["when", "upper", "lower"]), "pulse" => ("pulse", ["polarity", "when", "width"]),
                    "slope" => ("slope", ["polarity", "when", "time", "upper", "lower"]), _ => ("", []),
                };
                var onward = numbered.Item2.Where(values.ContainsKey).ToDictionary(k => k, k => Key(k)!, StringComparer.OrdinalIgnoreCase);
                if (noise != null && !noise.Equals("auto", StringComparison.OrdinalIgnoreCase))
                    throw new ScopeException($"{typed}: bad value noise={noise}", "noise=auto, or hyst=codes");
                var trying = Number("try", 's');
                Done();
                Refresh();
                var mid = level?.Equals("mid", StringComparison.OrdinalIgnoreCase) == true;
                if (mid && !(alt ?? alternate) && (src != null ? SourceOf(src) == D.TriggerSource.External : source == D.TriggerSource.External))
                    Centrable(true); // before anything of this command is sent
                if (alt is { } on && on != alternate)
                    Change(new D.Trigger { channel = (Packs.TwoChannels)Edited, alternate = on });
                if (src != null)
                    Set(new Setup { Source = src });
                var t = new D.Trigger { channel = (Packs.TwoChannels)Edited };
                var changed = false;
                if (kind != null)
                    (t.kind, changed) = ((D.TriggerKind)OneOf(kind, KindWords, "kind"), true);
                if (holdoff is { } off)
                    (t.holdoff, changed) = (Units10("holdoff", off, 1e-7), true);
                if (tol is { } percent)
                    (t.tolerance, changed) = ((byte)Within("tolerance", percent, 1, 50), true);
                if (hystText != null)
                {
                    // hyst=14 codes, or hyst=0.2V
                    var volts = hystText.EndsWith("v", StringComparison.OrdinalIgnoreCase);
                    var codes = volts ? Math.Max(1, Math.Round(Units.Parse(hystText, 'v', "hyst") / (Unit(Edited) * Probe(Edited)))) : Units.Parse(hystText, 'n', "hyst");
                    (t.hysteresis, changed) = ((byte)Within(volts ? "hyst ( codes of this range )" : "hyst", codes, 1, 60), true);
                }
                if (changed)
                    Change(t);
                // a kind of the FPGA, and auto, leave a trigger of the software: checked, never only assumed
                if (Qualified is { } left && apart == null && (kind != null || mode_?.ToLowerInvariant() == "auto"))
                {
                    Unqualify();
                    if (kind == null)
                        Console.WriteLine($"the {left} trigger is off: it has no auto mode");
                }
                if (mode_ != null)
                    Set(new Setup { Trigger = mode_ });
                if (apart != null)
                    Choose(apart);
                if (edge != null)
                    Set(new Setup { Edge = edge });
                if (level != null)
                    Set(new Setup { Level = mid ? double.NaN : Units.Parse(level, 'v', "level") });
                if (code is { } raw)
                {
                    Want(null);
                    SendLevelCode(Within("code", raw, -LevelLimit, LevelLimit));
                }
                if (noise != null)
                {
                    if (External)
                        throw new ScopeException($"{typed}: the external input is not measured", "give hyst=codes");
                    var i = Edited;
                    var m = Look().Measure($"ch{i + 1}");
                    Change(new D.Trigger { channel = (Packs.TwoChannels)i, hysteresis = (byte)NoiseReject(m.Pp / (Unit(i) * Probe(i))) });
                }
                if (onward.Count > 0)
                    Command(numbered.Item1, [], onward);
                Console.WriteLine(TriggerWords());
                if (!External && SignalSeen(Edited) is var (lowest, highest) && CannotFire(lowest, highest) is { } why)
                    Console.WriteLine("WARNING: " + why);
                if (trying is { } seconds)
                    Console.WriteLine(Fires(Math.Clamp(seconds, 0.5, 600)));
                return true;
            }
            case "pulse" or "slope":
            {
                Words(0);
                var slopes = name == "slope";
                var (polarity, when, level) = (Key("polarity"), Key("when"), slopes ? null : Number("level", 'v'));
                var width = Number(slopes ? "time" : "width", 's');
                var (upper, lower) = slopes ? (Number("upper", 'v'), Number("lower", 'v')) : (null, null);
                var (upperCode, lowerCode) = slopes ? (Number("uppercode", 'n'), Number("lowercode", 'n')) : (null, null);
                Refresh();
                Picked();
                Done();
                if (External && (level ?? upper ?? lower) != null)
                    throw new ScopeException($"{typed}: the external trigger input has no scale in volts",
                        slopes ? "give codes: sl uppercode= lowercode=" : "give the code: tg code=");
                var i = Edited;
                var n = numbers[i];
                var condition = slopes ? n.SlopeWhen : n.PulseWhen;
                var (negative, how) = ((int)condition / 3, (int)condition % 3);
                if (polarity != null)
                    negative = polarity.ToLowerInvariant() switch
                    {
                        "pos" or "positive" or "rise" => 0, "neg" or "negative" or "fall" => 1,
                        _ => throw new ScopeException($"{typed}: bad value polarity={polarity}", slopes ? "rise or fall" : "pos or neg"),
                    };
                if (when != null)
                    how = OneOf(when, Conditions, "when");
                var next = (D.TimeCondition)(negative * 3 + how);
                if (slopes)
                {
                    var p = new D.SlopeTrigger { channel = (Packs.TwoChannels)i };
                    var changed = false;
                    if (polarity != null || when != null)
                        (p.condition, changed) = (next, true);
                    if (width is { } time)
                        (p.time, changed) = (Units10("time", time, 1e-8), true);
                    if (upper is { } high)
                        (p.upper, changed) = (Code("upper", high, i), true);
                    if (lower is { } low)
                        (p.lower, changed) = (Code("lower", low, i), true);
                    if (upperCode is { } above)
                        (p.upper, changed) = ((sbyte)Within("uppercode", above, -LevelLimit, LevelLimit), true);
                    if (lowerCode is { } below)
                        (p.lower, changed) = ((sbyte)Within("lowercode", below, -LevelLimit, LevelLimit), true);
                    if (changed)
                        Change(p);
                }
                else
                {
                    var p = new D.PulseTrigger { channel = (Packs.TwoChannels)i };
                    var changed = false;
                    if (polarity != null || when != null)
                        (p.condition, changed) = (next, true);
                    if (width is { } time)
                        (p.width, changed) = (Units10("width", time, 1e-8), true);
                    if (level is { } volts)
                        (p.level, changed) = (Code("level", volts, i), true);
                    if (changed)
                        Change(p);
                }
                var kind = slopes ? D.TriggerKind.Slope : D.TriggerKind.Pulse;
                var shown = numbers[i];
                Console.WriteLine($"ch{i + 1}: {name} {When(slopes ? shown.SlopeWhen : shown.PulseWhen, slopes ? "rise" : "positive", slopes ? "fall" : "negative")} " +
                                  $"{Duration(slopes ? shown.Time : shown.Width, 1e-8)}" +
                                  (slopes ? $", upper {Units.Volts(VoltsOfCode(i, shown.Upper))}, lower {Units.Volts(VoltsOfCode(i, shown.Lower))}" : "") +
                                  (shown.Kind == kind ? "" : $"\nthe trigger is {KindWords[(int)shown.Kind]}: tg kind={name} uses these numbers"));
                return true;
            }
            case "runt" or "band":
            {
                Words(0);
                var isRunt = name == "runt";
                var how = Key(isRunt ? "polarity" : "when");
                var (upper, lower) = (Number("upper", 'v'), Number("lower", 'v'));
                var (upperCode, lowerCode) = (Number("uppercode", 'n'), Number("lowercode", 'n'));
                Refresh();
                Done();
                if (External && (upper ?? lower) != null)
                    throw new ScopeException($"{typed}: the external trigger input has no scale in volts", "give codes: uppercode= lowercode=");
                sbyte? Threshold(string key, double? volts, double? code) =>
                    volts is { } v ? Code(key, v, Edited) : code is { } x ? (sbyte)Within(key + "code", x, -LevelLimit, LevelLimit) : null;
                var (up, low) = (Threshold("upper", upper, upperCode), Threshold("lower", lower, lowerCode));
                if (isRunt)
                {
                    var p = new D.RuntTrigger();
                    if (how != null) p.polarity = (Packs.Edge)OneOf(how, Edges, "polarity");
                    if (up is { } above) p.upper = above;
                    if (low is { } below) p.lower = below;
                    if ((how, up, low) is not (null, null, null))
                        Change(p);
                }
                else
                {
                    var p = new D.WindowTrigger();
                    if (how != null) p.enter = OneOf(how, BandWords, "when") == 1;
                    if (up is { } above) p.upper = above;
                    if (low is { } below) p.lower = below;
                    if ((how, up, low) is not (null, null, null))
                        Change(p);
                }
                var kind = isRunt ? "runt" : "window";
                Console.WriteLine($"ch{Edited + 1}: {QualifiedWords(kind)}" + (Qualified == kind ? "" : $"\nit is off: tg kind={kind} triggers on these"));
                return true;
            }
            case "dropout":
            {
                Words(0);
                var (stuck, time) = (Key("stuck"), Number("time", 's'));
                var (level, code) = (Number("level", 'v'), Number("code", 'n'));
                Refresh();
                Done();
                if (External && level != null)
                    throw new ScopeException($"{typed}: the external trigger input has no scale in volts", "give code=");
                var p = new D.DropoutTrigger();
                var changed = false;
                if (stuck != null)
                    (p.stuck_high, changed) = (OneOf(stuck, StuckWords, "stuck") == 1, true);
                if (time is { } wait)
                    (p.time, changed) = (Units10("time", wait, 1e-8), true);
                if (level is { } volts)
                    (p.level, changed) = (Code("level", volts, Edited), true);
                if (code is { } raw)
                    (p.level, changed) = ((sbyte)Within("code", raw, -LevelLimit, LevelLimit), true);
                if (changed)
                    Change(p);
                Console.WriteLine($"ch{Edited + 1}: {QualifiedWords("dropout")}" + (Qualified == "dropout" ? "" : "\nit is off: tg kind=dropout triggers on these"));
                return true;
            }
            case "video":
            {
                Words(0);
                var (standard, sync_, line) = (Key("standard"), Key("sync"), Number("line", 'n'));
                Refresh();
                Picked();
                Done();
                var i = Edited;
                var p = new D.VideoTrigger { channel = (Packs.TwoChannels)i };
                var changed = false;
                if (standard != null)
                    (p.standard, changed) = ((D.VideoStandard)OneOf(standard, Standards, "standard"), true);
                if (sync_ != null)
                    (p.sync, changed) = ((D.VideoSync)OneOf(sync_, VideoSyncs, "sync"), true);
                if (line is { } number)
                    (p.line, changed) = ((ushort)Within("line", number, 1, 625), true);
                if (changed)
                    Change(p);
                var n = numbers[i];
                Console.WriteLine($"ch{i + 1}: video {Standards[(int)n.Standard]} sync={VideoSyncs[(int)n.Sync]} line={n.Line}" +
                                  (n.Kind == D.TriggerKind.Video ? "" : $"\nthe trigger is {KindWords[(int)n.Kind]}: tg kind=video uses these"));
                return true;
            }
            case "fft":
            {
                Words(1);
                Done();
                Refresh();
                if (words.Count > 0)
                    Change(new D.Spectrum { source = (D.SpectrumSource)OneOf(words[0], SpectrumWords, "fft") });
                Console.WriteLine($"fft sampling {SpectrumWords[(int)spectrum]}" + (spectrum != D.SpectrumSource.Off ? "; new=1 f ch1 takes a spectrum; ff off ends it" : ""));
                return true;
            }
            case "outputs":
            {
                Words(0);
                var p = new D.Outputs();
                var changed = false;
                if (Key("sync") is { } connector)
                    (p.sync, changed) = ((D.SyncOutput)OneOf(connector, SyncWords, "sync"), true);
                if (Switch("passfail") is { } pass)
                    (p.pass_fail, changed) = (pass, true);
                Done();
                Refresh();
                if (changed)
                    Change(p);
                Console.WriteLine($"sync connector {SyncWords[(int)sync]}, pass/fail output {(passFail ? "on" : "off")}");
                return true;
            }
            case "gen":
            {
                Words(2);
                var (duty, frequency) = (Key("duty"), Number("freq", 'f'));
                Done();
                bool? on = null;
                double? hz = null;
                // ge on 1000: on at that frequency
                if (words is [var go, var at])
                    (on, hz) = (OnOff(go, "ge"), Units.Parse(at, 'f', "frequency"));
                if (words is [var what])
                {
                    if (what.ToLowerInvariant() is "on" or "off")
                        on = OnOff(what, "ge");
                    else
                        (on, hz) = (true, Units.Parse(what, 'f', "frequency"));
                }
                var share = duty == null ? (double?)null : Units.Parse(duty.TrimEnd('%'), 'n', "duty") / 100;
                if (hz is < 0.1 or > 50_000)
                    throw new ScopeException($"{typed}: bad value {words[^1]}", "0.1Hz .. 50kHz");
                if (share is <= 0 or >= 1)
                    throw new ScopeException($"{typed}: bad value duty={duty}", "duty is between 0 and 100 %");
                Refresh();
                var connector = sync;
                if (on != null || share != null || frequency != null)
                    SetSquareWave(on, hz ?? frequency, share);
                Refresh();
                // the connector goes back to what it was: remembered here, should the instrument not do it
                if (on == true && connector != D.SyncOutput.PassFail && sync == D.SyncOutput.PassFail)
                    File.WriteAllText(ConnectorFile, ((int)connector).ToString());
                else if (on == false && File.Exists(ConnectorFile))
                {
                    if (sync == D.SyncOutput.PassFail && int.TryParse(File.ReadAllText(ConnectorFile), out var before) && before is >= 0 and <= 2)
                        Change(new D.Outputs { sync = (D.SyncOutput)before });
                    File.Delete(ConnectorFile);
                }
                Console.WriteLine(SquareWords + (sync != connector ? $"; sync connector: {SyncWords[(int)connector]} -> {SyncWords[(int)sync]}" : ""));
                return true;
            }
            case "zoom":
            {
                if (words is [var off] && off.ToLowerInvariant() == "off")
                    words = []; // no part stays set in the instrument: each zm reads and ends
                if (words.Count > MostParts)
                    throw new ScopeException($"{typed}: {words.Count} parts given, {MostParts} at most", "zm 0:10us -5us:2us");
                var keep = Key("name");
                Done();
                var parts = words.Select(w => w.Split(':') is [var start, var length] && Units.Parse(length, 's', "length") is var last and > 0
                    ? (Units.Parse(start, 's', "start"), last)
                    : throw new ScopeException($"{typed}: not understood: {w}", "start:length, as zm 0:10us")).ToArray();
                if (parts.Length == 0)
                {
                    Console.WriteLine("no parts set ( zm start:length ..., times from the trigger: zm 0:10us -5us:2us )");
                    return true;
                }
                var got = ReadZoom(parts);
                for (var i = 0; i < got.Count; i++)
                {
                    var part = got[i];
                    var kept = keep == null ? null : i == 0 ? keep : keep + (i + 1);
                    if (kept != null)
                        Save(kept, part);
                    part.Name = kept ?? $"part {i + 1}";
                    Console.WriteLine(part);
                    // every part was `last` in its turn: only the final one stays so
                    var last = i == got.Count - 1;
                    Console.WriteLine($"  t={FromTrigger(part, 0)} .. {FromTrigger(part, part.Count)} from the trigger; " +
                        (kept != null ? $"kept as {kept}{(last ? " and as last" : "")}" : last ? "kept as last" : "not kept: name=x keeps every part, as x x2 x3 x4"));
                }
                if (got.Count < parts.Length)
                    Console.WriteLine("nothing of " + string.Join(", ", words.Where((_, k) => !got.Any(g => g.Time(0) < parts[k].Item1 + parts[k].Item2 && g.Time(g.Count) > parts[k].Item1))) +
                                      ": outside the record");
                return true;
            }
            case "past":
            {
                Words(1);
                var (back, keep) = (Number("back", 'n'), Key("name"));
                Done();
                if (words is [var word])
                    SetHistory(OnOff(word, "hy"));
                if (back is { } n)
                {
                    var (capture, age) = ReadPast((uint)Whole("back", n, 0, uint.MaxValue));
                    if (keep != null)
                        Save(keep, capture);
                    Console.WriteLine(capture);
                    Console.WriteLine($"{n} before the newest kept, {Units.Si(age / 1000.0, "s", 3)} older; the acquisition is left stopped: r");
                    return true;
                }
                _ = History;
                Console.WriteLine(HistoryWords);
                return true;
            }
            case "mask":
            {
                Words(2);
                var (up, side, stop) = (Key("up"), Key("side"), Switch("stop"));
                Done();
                double Margin(string? text, double otherwise, string key) => text == null ? otherwise :
                    Units.Parse(text.EndsWith("div") ? text[..^3] : text, 'n', key) is var v and >= 0 and <= 10 ? v :
                    throw new ScopeException($"{typed}: bad value {key}={text}", $"{key} is 0..10 divisions");
                switch (words.Count > 0 ? words[0].ToLowerInvariant() : null)
                {
                    case "make":
                    {
                        var (ch1, ch2) = words.Count < 2 ? (true, true) : words[1].ToLowerInvariant() switch
                        {
                            "ch1" => (true, false), "ch2" => (false, true), "both" => (true, true),
                            var w => throw new ScopeException($"{typed}: not understood: {w}", "mk make ch1|ch2|both"),
                        };
                        var (vertical, sideways) = (Margin(up, 0.2, "up"), Margin(side, 0.1, "side"));
                        MakeMask(ch1, ch2, vertical, sideways);
                        if (stop != null)
                            SetMaskTest(stopOnFail: stop);
                        Console.WriteLine($"limits made around the present capture{(ch1 && ch2 ? "" : ch1 ? " of ch1" : " of ch2")}, {Units.Fixed(vertical, 2)} div above and below, " +
                                          $"{Units.Fixed(sideways, 2)} div left and right; mk on tests against them");
                        break;
                    }
                    case "on" or "off":
                        SetMaskTest(words[0].ToLowerInvariant() == "on", stop);
                        break;
                    case "clear":
                        ClearMask();
                        Console.WriteLine("limits removed");
                        break;
                    case null:
                        if (stop != null)
                            SetMaskTest(stopOnFail: stop);
                        break;
                    default:
                        throw new ScopeException($"{typed}: not understood: {words[0]}", "mk, mk make, mk on, mk off, mk clear");
                }
                _ = MaskState;
                Console.WriteLine(MaskWords);
                return true;
            }
            case "counter":
            {
                Words(1);
                var seconds = words.Count > 0 ? Units.Parse(words[0], 's', "seconds") : Number("s", 's') ?? 2;
                Done();
                var (one, two) = Counter(seconds);
                var on = new[] { sides[0].On, sides[1].On };
                Capture? seen = null;
                for (var i = 0; i < 2; i++)
                {
                    if (!on[i])
                        continue;
                    if ((i == 0 ? one : two) is { } hz && hz > 0)
                        Console.WriteLine((seen ??= Look()).Counted($"ch{i + 1}", hz, CounterGate(i), !External && (alternate || Edited == i)));
                    else
                    {
                        var measured = (seen ??= Look()).Measure($"ch{i + 1}").Freq;
                        Console.WriteLine($"ch{i + 1}: {(measured is { } f ? Units.Si(f, "Hz") + " on a capture" : "no frequency")}; nothing from the counter ( " +
                                          (Halted ? "stopped: r first" : !External && (alternate || Edited == i) ? "no periods in its gate: tg level=mid, or co 5" :
                                              "it reads the trigger's input only") + " )");
                    }
                }
                return true;
            }
            case "memory":
            {
                Words(1);
                var (offset, length, keep) = (Number("offset", 'n'), Number("length", 'n'), Key("name"));
                var resume = Key("resume")?.ToLowerInvariant() is { } go && go is not ("no" or "off" or "0") &&
                             (go is "yes" or "on" or "1" ? true : throw new ScopeException($"{typed}: bad value resume={go}", "resume=yes"));
                Done();
                if (offset is < 0 || length is < 1)
                    throw new ScopeException($"{typed}: bad value offset or length", "offset from 0, length from 1");
                Refresh();
                if (running && !alternate && mode == Packs.BasicTriggerMode.Single)
                    throw new ScopeException("the single shot is armed and has not fired: me would give up the wait and read an older record",
                        "sn wait=60 waits for the shot; to read the older record: x, then me");
                // no word: what the record holds - the inputs that are on while it runs, else whatever it was taken with
                var (ch1, ch2) = words.Count == 0 ? (!running || sides[0].On, !running || sides[1].On) : words[0].ToLowerInvariant() switch
                {
                    "ch1" => (true, false), "ch2" => (false, true), "both" => (true, true),
                    var w => throw new ScopeException($"{typed}: not understood: {w}", "me [ch1|ch2|both]"),
                };
                var c = ReadMemory(ch1, ch2, (uint?)offset, (uint?)length);
                if (keep != null)
                    Save(keep, c);
                Console.WriteLine(c);
                if (AgainstShot(c) is { } about)
                    Console.WriteLine(about);
                // a record shorter than the depth set is told: a time span counted on would be wrong
                var set = Units.Parse(DepthWords[depth], 'n', "depth");
                if (offset == null && length == null && c.Count < 0.95 * set)
                    Console.WriteLine($"record: {c.Count} samples an input = {Units.Si(c.Seconds, "s", 3)}, not the {DepthWords[depth]} of depth=: the instrument gave no more " +
                                      "( the record was taken before depth was set, or it holds no more at this time base )");
                var trigger = c.TriggerIndex >= 0 && c.TriggerIndex < c.Count ? $"at sample {c.TriggerIndex}" : "outside these samples";
                Console.WriteLine($"t={FromTrigger(c, 0)} .. {FromTrigger(c, c.Count)} from the trigger ( {trigger} ); offset=0 is at t={Units.Si(c.Time(0) - (offset ?? 0) / c.Rate, "s", 6)}");
                if (words.Count > 0)
                    foreach (var (input, was) in new[] { ("ch1", ch1), ("ch2", ch2) })
                        if (was && c.Channels.All(x => x.Name != input))
                            Console.WriteLine($"{input} was off when the record was taken: it is not in it");
                if (c.Pairs)
                    Console.WriteLine($"peak detect: the samples are (lowest, highest) pairs, {c.Count / 2} pairs an input; n and fs count both of a pair");
                var (first, second) = MemoryCounter;
                foreach (var (input, hz) in new[] { (1, first), (2, second) })
                    if (hz is > 0)
                        Console.WriteLine($"ch{input}: {Units.Si(hz.Value, "Hz", 7)} ( the counter of the instrument, told with the record )");
                var kept = MostBlocks / c.Channels.Count * BlockSamples;
                if (c.Count > kept) // `last` has all of it ( beside its data file ), the data file alone has not
                    Console.WriteLine($"the analyses read all of it from `last`; the viewer file last.adh holds {Units.Si(kept / c.Rate, "s", 3)} around the trigger");
                if (resume)
                    Run();
                Console.WriteLine(resume ? "captures go on" : "stopped: r goes on ( or me resume=yes )");
                return true;
            }
            case "settings":
            {
                Words(1);
                var (save, load) = (Key("save"), Key("load"));
                if (save != null || load != null)
                {
                    Words(0);
                    Done();
                    if (save != null && load != null)
                        throw new ScopeException($"{typed}: save= or load=", "one of the two");
                    if (save != null)
                        SaveSetup(save);
                    else
                        LoadSetup(load!);
                    return true;
                }
                if (words is [var word])
                {
                    if (!word.Equals("save", StringComparison.OrdinalIgnoreCase))
                        throw new ScopeException($"{typed}: not understood: {word}", "sg, or ss");
                    if (!Confirmed("store the present settings in the instrument: it starts with them from then on"))
                        return true;
                    SaveSettings();
                    Console.WriteLine("the settings are stored in the instrument");
                    return true;
                }
                Done();
                Console.WriteLine(State());
                Console.WriteLine(InstrumentSettings());
                return true;
            }
            case "selfcal":
                Words(0);
                if (!Confirmed("calibrate the instrument anew ( minutes; take the probes off the inputs ): the calibration is changed for good"))
                    return true;
                SelfCalibrate(Console.WriteLine);
                Console.WriteLine("self calibration done");
                return true;
            case "restorecal":
                Words(0);
                if (!Confirmed("put the factory calibration in the place of the present one, for good"))
                    return true;
                RestoreFactoryCalibration();
                Console.WriteLine("the factory calibration is restored");
                return true;
            case "net":
            {
                Words(0);
                var p = new D.Network();
                var changes = new List<string>();
                if (Key("address") is { } address)
                {
                    p.address = IpOf(address, "address");
                    changes.Add("address=" + address);
                }
                if (Key("mask") is { } mask)
                {
                    p.mask = IpOf(mask, "mask");
                    changes.Add("mask=" + mask);
                }
                if (Key("router") is { } router) // gateway= of a command line names the AdHocScope gateway, port= its port
                {
                    p.gateway = IpOf(router, "router");
                    changes.Add("router=" + router);
                }
                if (Number("tcpport", 'n') is { } port)
                {
                    p.port = (ushort)Within("tcpport", port, 1, 65535);
                    changes.Add($"tcpport={p.port}");
                }
                if (Key("mac") is { } mac)
                {
                    p.mac(MacOf(mac));
                    changes.Add("mac=" + mac);
                }
                if (Switch("enabled") is { } enabled)
                {
                    p.enabled = enabled;
                    changes.Add("enabled=" + (enabled ? "on" : "off"));
                }
                if (Switch("dhcp") is { } dhcp)
                {
                    p.dhcp = dhcp;
                    changes.Add("dhcp=" + (dhcp ? "on" : "off"));
                }
                if (Switch("web") is { } web)
                {
                    p.web = web;
                    changes.Add("web=" + (web ? "on" : "off"));
                }
                if (Key("name") is { } called)
                {
                    if (called.Length > MostName)
                        throw new ScopeException($"{typed}: the name is too long", $"up to {MostName} characters");
                    p.name = called;
                    changes.Add($"name=\"{called}\"");
                }
                if (changes.Count == 0)
                {
                    Key("confirm");
                    Done();
                    Console.WriteLine(NetworkWords(Network));
                    return true;
                }
                var told = NetworkWords(Network);
                if (!Confirmed($"store {string.Join(' ', changes)} in the instrument; address, mask, router, port and dhcp are taken after its next restart, " +
                               $"web and name at once; a wrong address leaves it out of reach over the LAN\nnow: {told}"))
                    return true;
                SetNetwork(p);
                Console.WriteLine($"{NetworkWords(Network)}\nkept in the instrument; an address, port or dhcp is taken after a restart: rs confirm=yes");
                return true;
            }
            case "keys":
            {
                Words(1);
                var named = Key("file");
                var file = named ?? Path.Combine(Folder, "vds3102-lan.key");
                switch (words.Count > 0 ? words[0].ToLowerInvariant() : null)
                {
                    case null:
                        Done();
                        Refresh();
                        Console.WriteLine(KeyWords());
                        return true;
                    case "set":
                        if (!Confirmed($"make new keys and write {file}: the LAN then takes this key only, whoever has not the " +
                                       "file is locked out until the keys are removed over USB"))
                            return true;
                        SetKeys(file);
                        Console.WriteLine($"the keys are set; the key file is {Path.GetFullPath(file)} - keep it, it is a secret\n" +
                                          "over the LAN: adhocscope gw host:3000 key=<that file>");
                        Console.WriteLine(Security is { over_cable: true } ? KeyWords() : "a gateway over the network is to be started anew, with that key");
                        return true;
                    case "check":
                    {
                        Done();
                        var keys = NoiseKeys.Load(Local(file));
                        var s = Security;
                        var device = s._device is { } d && d.SequenceEqual(Fingerprint(keys.Instrument));
                        var viewer = s._viewer is { } v && v.SequenceEqual(Fingerprint(PublicOf(keys.Secret)));
                        Console.WriteLine(device && viewer ? $"{file} fits the keys of the instrument" :
                            s._device == null ? "the instrument has no keys" : $"{file} does not fit: {(device ? "" : "another instrument's key ")}{(viewer ? "" : "another computer's key")}");
                        return true;
                    }
                    case "clear":
                        if (!Confirmed("remove the keys: the LAN is in the clear again, anyone on it can work the instrument"))
                            return true;
                        ClearKeys();
                        Refresh();
                        Console.WriteLine(KeyWords());
                        return true;
                    default:
                        throw new ScopeException($"{typed}: not understood: {words[0]}", "k, ks, kc, kx");
                }
            }
            case "firmware":
                return UpdateWords(words, values);
            case "restart":
                Words(0);
                if (!Confirmed("restart the instrument: the link is gone for that time, the settings not stored are lost"))
                    return true;
                Restart();
                Console.WriteLine("the instrument restarts");
                return true;
            case "report":
            {
                Words(0);
                var file = Key("file");
                Done();
                var text = Report();
                if (file != null)
                {
                    var path = Local(file);
                    File.WriteAllText(path, text + "\n");
                    Console.WriteLine($"written: {path}");
                }
                else
                    Console.WriteLine(text);
                return true;
            }
            case "monitor":
                Words(1);
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "flash":
            {
                Words(1);
                var (file, from, count) = (Key("file") ?? (words.Count > 0 ? words[0] : null), Number("offset", 'n'), Number("length", 'n'));
                Done();
                var offset = from is { } o ? (uint)Whole("offset", o, 0, FlashBytes - 1) : 0;
                var length = count is { } n ? (uint)Whole("length", n, 1, FlashBytes - offset) : FlashBytes - offset;
                var path = New(file, $"vds3102-flash-{DateTime.Now:yyyyMMdd-HHmmss}.bin");
                var bytes = ReadFlash(offset, length);
                File.WriteAllBytes(path, bytes);
                Console.WriteLine($"written: {Path.GetFullPath(path)}, {bytes.Length} bytes of the flash from {offset}, SHA-256 {Hex(SHA256.HashData(bytes))}");
                return true;
            }
            case "caltables":
            {
                Words(1);
                var file = Key("file") ?? (words.Count > 0 ? words[0] : null);
                Done();
                var text = ReadCalibrationTables();
                if (file == null)
                    Console.Write(text);
                else
                {
                    var path = New(file, file);
                    File.WriteAllText(path, text);
                    Console.WriteLine($"written: {Path.GetFullPath(path)}");
                }

                return true;
            }
            case "calscript":
            {
                Words(0);
                var file = Key("file");
                Done();
                var path = New(file, $"vds3102-calibration-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
                var text = ReadCalibrationScript();
                File.WriteAllBytes(path, text);
                Console.WriteLine($"written: {Path.GetFullPath(path)}, {text.Length} bytes of the calibration script");
                return true;
            }
            case "factory":
            {
                var what = Word(0, "a factory command: yd ys yf yg yc yv ya yi yt yr, of the bench yo yn yk yj yx").ToLowerInvariant();
                // the input of the adjustments of one, as the second word
                int Input() => Word(1, "ch1 or ch2").ToLowerInvariant() switch
                {
                    "ch1" => 0, "ch2" => 1, var w => throw new ScopeException($"{typed}: no input {w}", "ch1 or ch2"),
                };
                D.Range Range(string? volts) => volts is { } text && Array.FindIndex(Constants.UV_PER_DIV,
                    uv => Math.Abs(uv / 1e6 - Units.Parse(text, 'v', "vdiv")) < uv / 1e9) is var k and >= 0 ? (D.Range)k :
                    throw new ScopeException($"{typed}: give vdiv=, a division at the connector",
                        string.Join(' ', Constants.UV_PER_DIV.Select(uv => Units.Si(uv / 1e6, "V"))));
                D.AdcClock Clock(string? word) => word?.ToLowerInvariant() switch
                {
                    "800m" => D.AdcClock.MHz800, "1g" => D.AdcClock.GHz1,
                    _ => throw new ScopeException($"{typed}: give clock=", "clock=800m|1g"),
                };
                void Adjust(string would, Action act)
                {
                    if (!Confirmed($"{would}\nit is taken at once and is kept for good when the instrument next stores its settings ( also at a start )"))
                        return;
                    act();
                    Console.WriteLine($"taken: {would}");
                }

                switch (what)
                {
                    case "dac":
                    {
                        Words(2);
                        var i = Input();
                        var (set, vdiv, clock) = (Key("set"), Key("vdiv"), Key("clock"));
                        var value = Number("value", 'n');
                        var zero = set?.ToLowerInvariant() switch
                        {
                            "zero" => true, "step" => false, _ => throw new ScopeException($"{typed}: give set=", "set=zero|step"),
                        };
                        var p = new D.OffsetDac
                        {
                            channel = (Packs.TwoChannels)i, volts_div = Range(vdiv), clock = Clock(clock), zero_code = zero,
                            value = (uint)Whole("value", value, 0, uint.MaxValue),
                        };
                        Adjust($"write the {(zero ? "zero code" : "step")} {p.value} of the offset converter of ch{i + 1}, {vdiv}/div, clock {clock}",
                            () => Change(p));
                        return true;
                    }
                    case "trigshift":
                    {
                        Words(2);
                        var i = Input();
                        var p = new D.TriggerShift { channel = (Packs.TwoChannels)i, multiple = (uint)Whole("multiple", Number("multiple", 'n'), 0, uint.MaxValue) };
                        Adjust($"write the trigger shift {p.multiple} of ch{i + 1}", () => Change(p));
                        return true;
                    }
                    case "fullscale":
                    {
                        Words(1);
                        var (table, clock) = (Key("table"), Key("clock"));
                        var (index, value) = (Number("index", 'n') ?? 0, Number("value", 'n'));
                        var p = new D.FullScale
                        {
                            table = table?.ToLowerInvariant() switch
                            {
                                "which" => D.FullScale.Table.ByWhich, "range" => D.FullScale.Table.OneChannelByRange,
                                "two" => D.FullScale.Table.TwoChannels, "one" => D.FullScale.Table.OneChannel,
                                _ => throw new ScopeException($"{typed}: give table=", "table=which|range|two|one"),
                            },
                            clock = Clock(clock), index = (byte)Whole("index", index, 0, 10), value = (uint)Whole("value", value, 0, uint.MaxValue),
                        };
                        if (p.table == D.FullScale.Table.ByWhich && p.index > 1)
                            throw new ScopeException($"{typed}: bad value index={p.index}", "table=which: index=0 the two channel code, 1 the one channel code");
                        Adjust($"write the full scale code {p.value} of the converter, table {table}, clock {clock}, index {p.index}", () => Change(p));
                        return true;
                    }
                    case "finegain":
                    {
                        Words(1);
                        var vdiv = Key("vdiv");
                        var (mode, branch, value) = (Number("mode", 'n'), Number("branch", 'n'), Number("value", 'n'));
                        var p = new D.FineGain
                        {
                            mode = (byte)Whole("mode", mode, 0, 3), branch = (byte)Whole("branch", branch, 0, 7), volts_div = Range(vdiv),
                            value = (sbyte)Whole("value", value, -128, 127),
                        };
                        Adjust($"write the fine gain {p.value} of branch {p.branch}, channel mode {p.mode}, {vdiv}/div", () => Change(p));
                        return true;
                    }
                    case "coarsegain":
                    {
                        Words(2);
                        var i = Input();
                        var (vdiv, one, value) = (Key("vdiv"), Switch("one") ?? false, Number("value", 'n'));
                        var p = new D.CoarseGain
                        {
                            channel = (Packs.TwoChannels)i, volts_div = Range(vdiv), one_channel = one, value = (uint)Whole("value", value, 0, uint.MaxValue),
                        };
                        Adjust($"write the gain code {p.value} of ch{i + 1}, {vdiv}/div, {(one ? "one channel" : "two channel")} table", () => Change(p));
                        return true;
                    }
                    case "trigvalue":
                    {
                        Words(2);
                        var i = Input();
                        var edge = Key("edge")?.ToLowerInvariant() switch
                        {
                            "rise" => Packs.Edge.Rising, "fall" => Packs.Edge.Falling,
                            _ => throw new ScopeException($"{typed}: give edge=", "edge=rise|fall"),
                        };
                        var p = new D.TriggerValue { channel = (Packs.TwoChannels)i, edge = edge, value = (uint)Whole("value", Number("value", 'n'), 0, uint.MaxValue) };
                        Adjust($"write the comparator value {p.value} of ch{i + 1}, edge {(edge == Packs.Edge.Rising ? "rise" : "fall")}", () => Change(p));
                        return true;
                    }
                    case "adcphase":
                        Words(1);
                        Adjust("turn the converter to the next of its four phases", NextAdcPhase);
                        return true;
                    case "identity":
                    {
                        Words(1);
                        var (hardware, serial) = (Key("hardware"), Key("serial"));
                        if (hardware == null && serial == null)
                            throw new ScopeException($"{typed}: give hardware= or serial=", "serial=a,b,c");
                        if (new[] { hardware, serial }.Any(t => t is { Length: > 32 } || t?.Any(ch => ch is < ' ' or > '~') == true))
                            throw new ScopeException($"{typed}: a name is up to 32 ASCII characters", "see h y");
                        if (!Confirmed($"name the instrument {(hardware != null ? $"hardware '{hardware}' " : "")}{(serial != null ? $"serial '{serial}'" : "")}\n" +
                                       "it is kept for good when the instrument next stores its settings"))
                            return true;
                        SetIdentity(hardware, serial);
                        Console.WriteLine($"serial {Identity?.serial}, hardware {Identity?.hardware}");
                        return true;
                    }
                    case "store":
                    {
                        Words(1);
                        var factory = Switch("factory") ?? false;
                        if (!Confirmed(factory
                                ? "write the present tables as the factory calibration in the flash, in the place of the old one, and restart"
                                : "store the present tables with the settings: the adjustments are kept from then on"))
                            return true;
                        StoreCalibration(factory);
                        Console.WriteLine(factory ? "the factory calibration is written; the instrument restarts" : "stored with the settings");
                        return true;
                    }
                    case "script":
                    {
                        Words(1);
                        var file = Key("file") ?? throw new ScopeException($"{typed}: give file=", "a calibration script: see cs");
                        var path = Local(file);
                        var text = File.ReadAllBytes(path);
                        if (!Confirmed($"write {path} ( {text.Length} bytes ) as the factory calibration in the flash, in the place of the old one, and restart\n" +
                                       "keep the old one first: cs"))
                            return true;
                        WriteCalibrationScript(text);
                        Console.WriteLine("the factory calibration is written; the instrument restarts");
                        return true;
                    }
                    case "bench":
                    {
                        Words(2);
                        var step = Word(1, "a bench step: yo yn yk yj yx").ToLowerInvariant();
                        if (step == "next")
                        {
                            var seconds = Number("wait", 's') ?? 10;
                            Done();
                            if (BenchNext(seconds) is not { } request)
                                Console.WriteLine("no request: the calibration is busy, or the request it gave waits for yk ( accept ) or yj ( reject )");
                            else if (request.Item == D.BenchRequest.Item.Done)
                                Console.WriteLine("the bench calibration is over ( or none runs )");
                            else
                            {
                                var unit = request.Item switch
                                {
                                    D.BenchRequest.Item.Frequency => " Hz", D.BenchRequest.Item.Amplitude => " V peak to peak",
                                    D.BenchRequest.Item.Offset => " V", _ => "",
                                };
                                var value = request.Value is { } v ? v.ToString("G7", System.Globalization.CultureInfo.InvariantCulture) + unit : "";
                                Console.WriteLine($"the bench is asked for: {request.Item.ToString().ToLowerInvariant()} {value}\n" +
                                                  "  -> set the generator so, then: yk confirm=yes ( accept; or yj, reject )");
                            }

                            return true;
                        }

                        var (order, would) = step switch
                        {
                            "start" => (D.BenchCalibration.Step.Start, "start the calibration against the factory bench: at its end it writes a new factory calibration into the flash"),
                            "accept" => (D.BenchCalibration.Step.Confirm, "tell the calibration that the generator gives what was asked: it measures and keeps the result"),
                            "reject" => (D.BenchCalibration.Step.Reject, null),
                            "abort" => (D.BenchCalibration.Step.Abort, "restart the instrument to leave the calibration: tables not yet written are lost"),
                            _ => throw new ScopeException($"{typed}: no bench step {step}", "yo, yn, yk, yj or yx"),
                        };
                        if (would == null)
                            Done();
                        else if (!Confirmed(would))
                            return true;
                        Bench(order);
                        Console.WriteLine(step switch
                        {
                            "abort" => "the instrument restarts",
                            "reject" => "rejected: yn gives the request again",
                            _ => "sent; the next request: yn",
                        });
                        return true;
                    }
                    default:
                        throw new ScopeException($"{typed}: not understood: {what}", "see h y");
                }
            }
            default:
                return false;
        }
    }
}
