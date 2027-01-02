// The service functions of the VDS3102: a copy of its flash memory, its calibration tables and calibration script, the
// factory adjustment ( F50..F58, the script write of F60 ) and the calibration against the factory bench ( F61 ). The
// adjustments answer with nothing when they are taken and with a Problem when they are refused; they change the tables
// in the memory of the instrument, which become permanent whenever it saves its settings. The command line asks for
// confirm=yes; these methods do not.

using System.Text;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using On = org.unirail.AdHocScope.VDS3102Link.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.VDS3102Link;

namespace AdHocScope;

public sealed partial class Vds3102
{
    public const uint FlashBytes = 0x40_0000;

    sealed class Dump(uint at, uint bytes)
    {
        public readonly uint At = at;
        public readonly byte[] Bytes = new byte[bytes];
        public int Got;
    }

    Dump? dump;                                  // while the flash is read
    string? tables;                              // the calibration tables as they came
    byte[]? script;                              // the calibration script as it came
    (D.BenchRequest.Item Item, float? Value)? bench; // the last request of the factory bench

    static void RegisterService()
    {
        // the lists of a received pack are copied here: the pack is used again for the next one
        On.VDS3102_FlashData.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (o.dump is not { } to || p._data is not { } data || p.offset != to.At + to.Got || to.Got + data.Count > to.Bytes.Length)
                return;
            data.CopyTo(to.Bytes, to.Got);
            to.Got += data.Count;
        });
        On.VDS3102_CalibrationTables.handlers += (p, c, _) =>
        {
            var text = new StringBuilder();
            static string Ranges(List<uint> list, int from) => string.Join(' ', list.Skip(from).Take(11).Select(v => $"{v,6}"));
            void Table(string name, List<uint>? list, Func<int, string> row)
            {
                for (var i = 0; list != null && i * 11 < list.Count; i++)
                    text.Append($"{name,-24} {row(i),-20} {Ranges(list, i * 11)}\n");
            }

            static string Clock(int clock) => clock == 0 ? "clock=800m" : "clock=1g";
            Table("step_dual", p._step_dual, i => $"{Clock(i / 6)} set={i % 6}");
            Table("zero_dual", p._zero_dual, i => $"{Clock(i / 6)} set={i % 6}");
            Table("gain_dual", p._gain_dual, i => $"{Clock(i / 6)} set={i % 6}");
            Table("gain_single", p._gain_single, i => $"{Clock(i / 4)} ch{i % 4 + 1}");
            string[] lists = ["two", "one(ch1)", "one(ch2)", "four"];
            for (var i = 0; p._full_scales is { } scales && i < scales.Count; i++)
                text.Append($"{"full_scales",-24} {lists[i / 2 & 3] + " " + Clock(i % 2),-20} {scales[i],6}\n");
            Table("full_scales_one_channel", p._full_scales_one_channel, Clock);
            var made = text.ToString();
            c.Owner?.Heard(p.__id, o => o.tables = made);
        };
        On.VDS3102_CalibrationScript.handlers += (p, c, _) =>
        {
            byte[] copy = p._text is { } bytes ? [.. bytes] : [];
            c.Owner?.Heard(p.__id, o => o.script = copy);
        };
        On.VDS3102_BenchRequest.handlers += (p, c, _) =>
        {
            var item = p.item;
            float? value = p.value_hasValue ? p.value : null;
            c.Owner?.Heard(p.__id, o => o.bench = (item, value));
        };
    }

    // ------------------------------------------------------------------------------------------- reading

    /// <summary>A copy of the flash memory: loader, firmware, FPGA, factory files, settings. The key store reads as FF.
    /// </summary>
    public byte[] ReadFlash(uint offset = 0, uint? length = null)
    {
        if (offset >= FlashBytes || length is 0 || (ulong)offset + (length ?? 0) > FlashBytes)
            throw new ScopeException("bad value offset or length", $"the flash is {FlashBytes} bytes");
        var bytes = length ?? FlashBytes - offset;
        var into = new Dump(offset, bytes);
        lock (gate)
            dump = into;
        try
        {
            using var reading = Busy.Step($"reading {bytes} bytes of the flash");
            Do(D.ReadFlash.__id_, c => L.Actor0.Start.send(new D.ReadFlash { offset = offset, length = bytes }, c), 600_000, () =>
            {
                Busy.Done((double)into.Got / bytes);
                return false;
            });
        }
        finally
        {
            lock (gate)
                dump = null;
        }

        return into.Got == bytes ? into.Bytes : throw new ScopeException($"{into.Got} of {bytes} bytes of the flash came", "repeat: fl");
    }

    /// <summary>The calibration tables as the instrument keeps them, one row of the eleven ranges a line.</summary>
    public string ReadCalibrationTables()
    {
        lock (gate)
            tables = null;
        Do(D.ReadCalibration.__id_, c => L.Actor0.Start.send_VDS3102_ReadCalibration(c), 10_000, () => tables != null);
        lock (gate)
            return "# rows of the ranges 2mV 5mV 10mV 20mV 50mV 100mV 200mV 500mV 1V 2V 5V a division at the connector\n" +
                   "# set 0: ch1, set 1: ch2 of the two channel tables\n" + tables;
    }

    /// <summary>The calibration script: the factory calibration as text.</summary>
    public byte[] ReadCalibrationScript()
    {
        lock (gate)
            script = null;
        Do(D.ReadCalibrationScript.__id_, c => L.Actor0.Start.send_VDS3102_ReadCalibrationScript(c), 15_000, () => script != null);
        lock (gate)
            return script!;
    }

    // ------------------------------------------------------------------------------------------- factory adjustment

    public void Change(D.OffsetDac p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.TriggerShift p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.FullScale p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.FineGain p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.CoarseGain p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.TriggerValue p) => Commit(c => L.Actor0.Start.send(p, c));

    /// <summary>The next of the four phases of the converter.</summary>
    public void NextAdcPhase() => Commit(c => L.Actor0.Start.send_VDS3102_NextAdcPhase(c));

    /// <summary>The board and serial names the instrument tells; serial: up to three parts with commas.</summary>
    public void SetIdentity(string? hardware, string? serial)
    {
        var pack = new D.BoardIdentity();
        if (hardware != null)
            pack.hardware = hardware;
        if (serial != null)
            pack.serial = serial;
        Commit(c => L.Actor0.Start.send(pack, c));
    }

    /// <summary>Keeps the adjustments: with the settings, or as the factory calibration script, after which the
    /// instrument restarts.</summary>
    public void StoreCalibration(bool factory)
    {
        Do(D.StoreCalibration.__id_, c => L.Actor0.Start.send(new D.StoreCalibration { factory = factory }, c), 60_000);
        if (factory)
            Restarting();
    }

    /// <summary>Writes the factory calibration file of the flash; the instrument restarts.</summary>
    public void WriteCalibrationScript(byte[] text)
    {
        if (text.Length > D.CalibrationScript.text__.ARRAY_LEN_MAX || text.AsSpan().IndexOf("END"u8) < 0)
            throw new ScopeException("not a calibration script", $"it ends with END and has up to {D.CalibrationScript.text__.ARRAY_LEN_MAX} bytes: see cs");
        var pack = new D.CalibrationScript();
        pack.text([.. text]);
        Do(D.CalibrationScript.__id_, c => L.Actor0.Start.send(pack, c), 60_000);
        Restarting();
    }

    /// <summary>A step of the calibration against the factory bench ( Next: see BenchNext ).</summary>
    public void Bench(D.BenchCalibration.Step step)
    {
        if (step == D.BenchCalibration.Step.Abort) // it restarts the instrument
        {
            Connect();
            Send(c => L.Actor0.Start.send(new D.BenchCalibration { step = step }, c));
            Restarting();
            return;
        }

        Commit(c => L.Actor0.Start.send(new D.BenchCalibration { step = step }, c));
    }

    /// <summary>What the calibration asks the bench for; null: nothing within the time ( it is busy, or the request it
    /// gave waits for Confirm or Reject ). Item Done: it is over, or none runs.</summary>
    public (D.BenchRequest.Item Item, float? Value)? BenchNext(double seconds = 10)
    {
        Connect();
        int told;
        lock (gate)
            (bench, told) = (null, problems.Count);
        var until = Environment.TickCount64 + (long)(seconds * 1000);
        do
        {
            // the instrument answers only when it has something: it is asked again and again
            Send(c => L.Actor0.Start.send(new D.BenchCalibration { step = D.BenchCalibration.Step.Next }, c));
            var came = Wait(() => bench != null || problems.Count > told, 300);
            Refused(told);
            if (came)
                lock (gate)
                    return bench;
        } while (Environment.TickCount64 < until);

        return null;
    }
}
