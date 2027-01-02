// A viewer's place at the gateway's /i: the link, what the instrument told last, sending with its answers. All
// viewers share one instrument: every one of them receives every pack, so what one changes the others learn here too.
// Used by the AI access ( Instrument ) and by the recorder.

using System.Numerics;
using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;
using G4 = org.unirail.AdHocScope.Viewer.STM32G474_;

namespace AdHocScope.Files;

internal sealed class Session : IDisposable
{
    public readonly Chip Chip;
    readonly Wire wire;
    readonly string gateway;
    readonly object gate = new(); // what was received, and who waits for it
    readonly Dictionary<int, int> heard = [];
    Link? link;
    volatile string? broken;

    // what the instrument told last
    public G4.Info? Info;
    public G4.Calibration? Calibration;
    public G4.Wiring? Wiring;
    public G4.Horizontal Horizontal = new();
    public G4.Trigger Trigger = new();
    public G4.Square Square = new();
    public G4.Wave Wave = new();
    public G4.Subscription Subscription = new();
    public readonly G4.Gain[] Gains = new G4.Gain[19];
    /// <summary>The frequencies the generators really make, millihertz.</summary>
    public ulong SquareMhz, WaveMhz;
    public G4.Problem? Problem;

    /// <summary>A frame, a part of the stream or a gap, with its header: the number of the capture or of the instant.
    /// Called on the receiving thread; it is not to wait for the instrument.</summary>
    public event Action<object, ulong>? Data;

    public Session(string gateway, Chip chip, Wire wire) => (this.gateway, Chip, this.wire) = (gateway, chip, wire);

    /// <summary>Runs a setting that is sent ( Scope.Setting of the driver that has this session ).</summary>
    public Action<Action> Around = send => send();

    public bool IsOpen => link is { IsOpen: true };

    /// <summary>A state pack came.</summary>
    internal void Heard(int id, Action<Session> keep)
    {
        lock (gate)
        {
            keep(this);
            heard[id] = heard.GetValueOrDefault(id) + 1;
            Monitor.PulseAll(gate);
        }
    }

    /// <summary>A pack of data came.</summary>
    internal void Passed(int id, object pack, ulong header)
    {
        Heard(id, _ => { });
        Data?.Invoke(pack, header);
        Pulse();
    }

    /// <summary>Wakes who waits: what it waits for may be there.</summary>
    public void Pulse()
    {
        lock (gate)
            Monitor.PulseAll(gate);
    }

    public int Count(int id)
    {
        lock (gate)
            return heard.GetValueOrDefault(id);
    }

    /// <summary>Waits until done() is true; false: not within the time.</summary>
    public bool Wait(Func<bool> done, double milliseconds)
    {
        var until = Environment.TickCount64 + (long)milliseconds;
        lock (gate)
            while (!done())
            {
                Busy.Halt();
                if (broken != null)
                    throw new ScopeException("link: " + broken, Again);
                var left = until - Environment.TickCount64;
                if (left <= 0)
                    return false;
                Monitor.Wait(gate, (int)Math.Min(left, 100));
            }
        return true;
    }

    const string Again = "look whether the gateway runs and has the instrument, then repeat";

    void Broken(string why)
    {
        broken = why;
        Pulse();
    }

    /// <summary>Joins the gateway and asks the instrument for its state, unless that is done already.</summary>
    public void Connect()
    {
        if (IsOpen && broken == null)
            return;
        Disconnect();
        broken = null;
        var pipe = new GatewayPipe(gateway, "/i");
        try
        {
            var id = pipe.Greeting();
            if (id != wire.Id)
                throw new ScopeException($"the instrument of the gateway is not the {Chip.Board} ( link {id} )", "start the command again");
        }
        catch
        {
            pipe.Dispose();
            throw;
        }

        var cable = new Link(pipe, Broken);
        wire.Seat(cable, this);
        cable.Start();
        link = cable;

        if (!AskState(3000))
        {
            Disconnect();
            throw new ScopeException("no answer from the instrument", Again);
        }
    }

    /// <summary>Asks for the whole state anew and waits for it.</summary>
    public void Refresh()
    {
        Connect();
        if (!AskState(2000))
            throw new ScopeException("no answer from the instrument", Again);
    }

    bool AskState(int milliseconds)
    {
        // Info, Calibration, every settings group, the Subscription and one Vertical for each input with an amplifier
        int[] groups = [G4.Info.__id_, G4.Calibration.__id_, G4.Horizontal.__id_, G4.Trigger.__id_, G4.Square.__id_, G4.Wave.__id_, G4.Subscription.__id_];
        var before = groups.Select(Count).ToArray();
        var verticals = Count(G4.Vertical.__id_) + BitOperations.PopCount(Chip.GainInputs);
        Send(w => w.GetState());
        return Wait(() => Count(G4.Vertical.__id_) >= verticals && groups.Select((g, i) => Count(g) > before[i]).All(x => x), milliseconds);
    }

    public void Disconnect()
    {
        var was = link;
        link = null;
        was?.Dispose(); // what waits in the queue goes first
    }

    public void Dispose() => Disconnect();

    public void Send(Func<Wire, bool> send)
    {
        var until = Environment.TickCount64 + 1000;
        while (!send(wire)) // the send queue is full
        {
            if (!IsOpen || Environment.TickCount64 > until)
                throw new ScopeException("link: " + (broken ?? "nothing is sent"), Again);
            Thread.Sleep(2);
        }
    }

    /// <summary>Sends and waits for the answer, a pack of that id.</summary>
    public void Ask(int id, Func<Wire, bool> send, int milliseconds = 2000) => Around(() =>
    {
        Connect();
        var before = Count(id);
        Send(send);
        if (!Wait(() => Count(id) > before, milliseconds))
            throw new ScopeException("the instrument does not answer the settings", Again);
    });

    public void Subscribe(G4.Subscription s) => Ask(G4.Subscription.__id_, w => w.Send(s));

    /// <summary>A command the instrument answers with Done, or with Problem when it was not done.</summary>
    public void Do(Func<Wire, bool> send, string what) => Around(() =>
    {
        Connect();
        var done = Count(Packs.Done.__id_);
        var bad = Count(G4.Problem.__id_);
        Send(send);
        if (!Wait(() => Count(Packs.Done.__id_) > done || Count(G4.Problem.__id_) > bad, 5000))
            throw new ScopeException($"the instrument does not answer: {what}", Again);
        if (Count(G4.Problem.__id_) > bad)
            throw new ScopeException($"{what} not done: {Problem!.Value.code}", Problem.Value.code == G4.Problem.Code.Busy ? "the instrument was busy: repeat" : "");
    });

    // ------------------------------------------------------------------------------------------- the stream

    /// <summary>The stream of what is taken now at about the wished rate; none wished - the fastest that comes whole, not
    /// above the rate of the captures. bits: 8, 12, or null - 8 when 12 would not fit the link.</summary>
    public (uint Hz, G4.StreamBits Bits) StreamAt(double? rate, int? bits)
    {
        var k = BitOperations.PopCount(Horizontal.inputs);
        var lines = BitOperations.PopCount((uint)Horizontal.logic);
        // the fastest streams that come whole; a faster one is taken as asked, and what is lost is counted
        var whole = k > 0 ? (double)Chip.Stream12 / k : Chip.StreamLogic(lines);
        var wanted = rate ?? Math.Min(Horizontal.rate_hz, k > 0 && bits == 8 ? (double)Chip.Stream8 / k : whole);
        var narrow = k > 0 && (bits ?? (wanted > whole ? 8 : 12)) == 8;
        return ((uint)Math.Round(Math.Clamp(wanted, 1, 30_000_000)), narrow ? G4.StreamBits.B8 : G4.StreamBits.B12);
    }
}
