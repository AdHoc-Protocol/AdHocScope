// What only the STM32F103 has, as typed methods for scripts and as words of the command line. The mark of a fitted front
// end is written as the web page writes it; a new firmware goes over USB ( Dfu.cs ). The calibration values themselves
// are not written, as the web page does not either.

using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.STM32F103_;
using On = org.unirail.AdHocScope.STM32F103Link.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.STM32F103Link;

namespace AdHocScope;

public sealed partial class Stm32F103
{
    static void RegisterCommands()
    {
        On.Done.handlers += (c, _) => c.Owner?.Heard(Packs.Done.__id_, _ => { });
        On.STM32F103_Problem.handlers += (p, c, _) => c.Owner?.Heard(F.Problem.__id_, o => o.problem = p.code);
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>false: holds the capture; true: acquisition goes on.</summary>
    public void Run(bool running)
    {
        Connect();
        Change(new F.Trigger { running = running });
    }

    /// <summary>Tells what changes in the settings ( another program ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Connect(); // the settings are subscribed as the instrument is joined
        Changes(seconds, told);
    }

    /// <summary>Restarts the firmware.</summary>
    public void Restart()
    {
        Connect();
        Send(c => L.Actor0.Start.send_Restart(c));
        Thread.Sleep(200);
        Leave();
        left = true;
    }

    /// <summary>Microvolts at the input of one code, for each range of an input ( 0 is CH1 ).</summary>
    public double[] MicrovoltsPerCode(int channel)
    {
        Connect();
        return [.. Enumerable.Range(0, Identity!._range_mv?.Count ?? 1).Select(range => Scale(channel, range, 0).Per * 1e6)];
    }

    /// <summary>Marks the analog front end as fitted or taken out, as the box "Analog front end fitted" of the web page
    /// does: the instrument writes the mark with its calibration to its flash, and tells both anew.</summary>
    public void FrontEnd(bool fitted)
    {
        Connect();
        var calibration = Calibration ?? throw new ScopeException("the instrument has not told its calibration", "repeat in a moment");
        var was = calibration.front_end;
        calibration.front_end = fitted; // the whole calibration goes back as it was told, the mark changed
        try
        {
            for (var tries = 0; ; tries++)
            {
                int done, refused;
                lock (gate)
                {
                    problem = null;
                    (done, refused) = (heard.GetValueOrDefault(Packs.Done.__id_), heard.GetValueOrDefault(F.Problem.__id_));
                }
                Send(c => L.Actor0.Start.send(calibration, c));
                bool Written() => heard.GetValueOrDefault(Packs.Done.__id_) > done;
                if (!Wait(() => Written() || heard.GetValueOrDefault(F.Problem.__id_) > refused && problem != F.Problem.Code.StreamTooFast, 3000))
                    throw new ScopeException("the instrument does not answer", "see: cb");
                if (Written())
                    break;
                if (problem != F.Problem.Code.Busy || tries >= 10)
                    throw new ScopeException(problem switch
                    {
                        F.Problem.Code.FlashFailed => "the calibration was not written: the flash of the instrument failed",
                        F.Problem.Code.Busy => "the instrument is busy with a capture",
                        _ => $"the instrument refuses: {problem}",
                    }, "see: cb");
                Busy.Sleep(100); // a capture was on its way
            }
        }
        catch
        {
            calibration.front_end = was;
            throw;
        }
        Refresh();
        Forget();
        if (Calibration is not { } now || now.front_end != fitted)
            throw new ScopeException("the instrument did not keep the mark", "see: cb");
    }

    bool FrontEndCommand(IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        var yes = FirmwareImage.Confirmed(values);
        if (values.Count > 0 || words.Count > 1 || words is [not ("on" or "off")])
            throw new ScopeException("fe [on|off] [confirm=yes]", "on: the analog front end is fitted; off: PA1 and PA3 are the inputs themselves");
        Connect();
        Console.WriteLine(Front ? "now: front end fitted" : "now: no front end, PA1 and PA3 take 0 .. 3.3 V directly");
        if (words.Count == 0)
            return true;
        var fitted = words[0] == "on";
        if (!yes)
        {
            FirmwareImage.Tell(fitted ? "the instrument notes in its flash that the analog front end is fitted: voltages, ranges and offset are then those of the front end" :
                    "the instrument notes in its flash that there is no front end: PA1 and PA3 are read as 0 .. 3.3 V, one range",
            [
                "a mark that does not match the board makes every voltage wrong and offers ranges or takes them away",
                "without a front end more than 0 .. 3.3 V on PA1 or PA3 destroys the chip, whatever the mark says",
                "the calibration is written back as it is now, as the web page does; see: cb",
                "a running capture or stream is disturbed while the flash is written",
            ]);
            return true;
        }
        FrontEnd(fitted);
        Console.WriteLine(Front ? "kept: front end fitted" : "kept: no front end");
        return true;
    }

    // ------------------------------------------------------------------------------------------- the words

    public override string Extras => """
        fo                                    force: a capture now, whatever the trigger says
        x / r                                 stop: hold the capture / run: go on
        sm <rate>|off                         stream: starts it for every viewer and the recorder / ends it
        rc <s> [rate=] [bits=8|12]            record: 12 bits to 400k values/s without loss, 8 bits to 700k; logic alone to 6M instants/s
        cb                                    calibration: microvolts per code of every range
        fe [on|off] [confirm=yes]             front end: whether the analog one is fitted; on|off changes the mark the instrument
                                              keeps in its flash, only with confirm=yes, else it says what would happen
        mn <s>                                monitor: what another program changes on the instrument
        rs                                    restart: the firmware anew
        fw <file> [serial=SN] [confirm=yes]     firmware: a new one ( bluepill.bin ) over USB at this computer; without
                                              confirm=yes: the image checked and what would happen; board=f103 where the
                                              board waits in its boot loader and no instrument is there
        """ + (Front ? """

        ce ch1|ch2 <volts>                    center, with the front end: the volts at the input that stand in the middle of its range
        """ : "");

    public override string ApiExtras => """

        The STM32F103 has more: using var g = Instrument.Open<Stm32F103>();
            g.ForceNow()  g.Run(false)  g.StartStream(100_000)  g.StopStream()  g.Restart()  g.MicrovoltsPerCode(0)  g.Monitoring(seconds, line => ...)
            g.FrontEnd(true)  ( writes to the flash whether the analog front end is fitted )
        """ + (Front ? """

            g.Center(0, volts)  ( front end: the middle of the range of an input )
        """ : "") + """

            g.Change(pack)  g.Subscribe(pack)   g.Horizontal  g.Vertical(0)  g.Trigger  g.Generator  g.Identity  g.Calibration
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            channels are "ch1", "ch2", lines "d0" .. "d7" ( with logic=on or mode=logic ); c.Lost after Record
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        void Done()
        {
            if (kv.Count > 0)
                throw new ScopeException($"{Codes.All.GetValueOrDefault(name, name)}: unknown {string.Join(' ', kv.Keys.Select(k => k + "="))}", "see h");
        }
        switch (name)
        {
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "stop" or "run":
                Done();
                Run(name == "run");
                Console.WriteLine(State());
                return true;
            case "stream":
                Done();
                if (words is not [var word])
                    throw new ScopeException("sm <rate>|off", "e.g. sm 100k");
                Connect();
                if (word == "off")
                    StopStream();
                else
                    StartStream(Units.Parse(word, 'f', "rate"));
                Console.WriteLine(State());
                return true;
            case "center":
                Done();
                if (words is not [("ch1" or "ch2") and var input, var volts])
                    throw new ScopeException("ce ch1|ch2 <volts>", "e.g. ce ch1 1.5V");
                Center(input == "ch2" ? 1 : 0, Units.Parse(volts, 'v', "center"));
                Console.WriteLine(State());
                return true;
            case "calibration":
                Done();
                Connect();
                Console.WriteLine(Front ? "front end fitted" : "no front end");
                for (var channel = 0; channel < 2; channel++)
                    Console.WriteLine($"ch{channel + 1} uV/code: " + string.Join(' ', MicrovoltsPerCode(channel).Select(x => Units.Fixed(x, 1))));
                return true;
            case "frontend":
                return FrontEndCommand(words, kv);
            case "firmware":
                return FirmwareCommand(words, kv);
            case "monitor":
                Done();
                if (words.Count == 0)
                    throw new ScopeException("mn: give the seconds", "see h");
                Monitoring(Units.Parse(words[0], 's', "seconds"), Console.WriteLine);
                return true;
            case "restart":
                if (!FirmwareImage.ForGood(new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase), Codes.Of(name), "the firmware restarts; the link is gone for some seconds", "settings not stored are lost, a recording or stream that runs ends"))
                    return true;
                Restart();
                Console.WriteLine("restarting");
                return true;
            default:
                return false;
        }
    }
}
