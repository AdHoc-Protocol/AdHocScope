// The connection of one instrument's link as a viewer sees it: the sends, and the receiving handlers that hand every
// pack to the session it came to. The packs of the STM32G431 and the STM32G474 are the same; a link is its own code, so
// each of the two has its class here.

using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;
using G4 = org.unirail.AdHocScope.Viewer.STM32G474_;
using L431 = org.unirail.AdHocScope.STM32G431Link;
using On431 = org.unirail.AdHocScope.STM32G431Link.Actor0.Start.OnReceiveD;
using L474 = org.unirail.AdHocScope.STM32G474Link;
using On474 = org.unirail.AdHocScope.STM32G474Link.Actor0.Start.OnReceiveD;

namespace org.unirail.AdHocScope.STM32G431Link
{
    public partial class Connection
    {
        internal global::AdHocScope.Files.Session? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace org.unirail.AdHocScope.STM32G474Link
{
    public partial class Connection
    {
        internal global::AdHocScope.Files.Session? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope.Files
{
    /// <summary>The sends of a link. Each takes a place in the queue of the transmitter; false - no place, or the link is
    /// not open.</summary>
    internal abstract class Wire
    {
        /// <summary>The byte the instrument opens its session with: the id of its link in ViewerPort.</summary>
        public abstract int Id { get; }
        /// <summary>A new connection of the link for `owner`, seated on `link`.</summary>
        public abstract void Seat(Link link, Session owner);

        public abstract bool Send(G4.Horizontal p);
        public abstract bool Send(G4.Vertical p);
        public abstract bool Send(G4.Trigger p);
        public abstract bool Send(G4.Square p); // the header ( what the hardware makes ) is the instrument's to tell
        public abstract bool Send(G4.Wave p);   // the same
        public abstract bool Send(G4.WaveTable p);
        public abstract bool Send(G4.Subscription p);
        public abstract bool Send(G4.Calibration p);
        public abstract bool Send(G4.Wiring p);
        public abstract bool GetState();
        public abstract bool ForceTrigger();
        public abstract bool Restart();
        public abstract bool Bootloader();
    }

    internal sealed class Wire431 : Wire
    {
        L431.Connection connection = null!;

        static Wire431()
        {
            On431.STM32G474_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Info = p);
            On431.STM32G474_Calibration.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Calibration = p);
            On431.STM32G474_Wiring.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Wiring = p);
            On431.STM32G474_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Horizontal = p);
            On431.STM32G474_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Gains[(int)p.input] = p.gain);
            On431.STM32G474_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Trigger = p);
            On431.STM32G474_Square.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz(); // a header lives only during the call
                c.Owner?.Heard(p.__id, s => (s.Square, s.SquareMhz) = (p, mhz));
            };
            On431.STM32G474_Wave.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz();
                c.Owner?.Heard(p.__id, s => (s.Wave, s.WaveMhz) = (p, mhz));
            };
            On431.STM32G474_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Subscription = p);
            On431.STM32G474_Frame.handlers += (p, header, c, _) =>
            {
                var sequence = header.capture_sequence();
                c.Owner?.Passed(p.__id, p, sequence);
            };
            On431.STM32G474_StreamScale.handlers += (p, c, _) => c.Owner?.Passed(p.__id, p, 0);
            On431.STM32G474_Samples.handlers += (p, header, c, _) =>
            {
                var first = header.first_index();
                c.Owner?.Passed(p.__id, p, first);
            };
            On431.STM32G474_Logic.handlers += (p, header, c, _) =>
            {
                var first = header.first_index();
                c.Owner?.Passed(p.__id, p, first);
            };
            On431.LostSamples.handlers += (p, header, c, _) =>
            {
                var first = header.first_index();
                c.Owner?.Passed(Packs.LostSamples.__id_, p, first);
            };
            On431.Done.handlers += (c, _) => c.Owner?.Heard(Packs.Done.__id_, _ => { });
            On431.STM32G474_Problem.handlers += (p, c, _) => c.Owner?.Heard(G4.Problem.__id_, s => s.Problem = p);
        }

        public override int Id => new L431.Connection().id;

        public override void Seat(Link link, Session owner)
        {
            connection = new L431.Connection { Owner = owner };
            connection.External(link);
        }

        public override bool Send(G4.Horizontal p) => L431.Actor0.Start.send(p, connection);
        public override bool Send(G4.Vertical p) => L431.Actor0.Start.send(p, connection);
        public override bool Send(G4.Trigger p) => L431.Actor0.Start.send(p, connection);
        public override bool Send(G4.Square p) => L431.Actor0.Start.send(p, 0, connection);
        public override bool Send(G4.Wave p) => L431.Actor0.Start.send(p, 0, connection);
        public override bool Send(G4.WaveTable p) => L431.Actor0.Start.send(p, connection);
        public override bool Send(G4.Subscription p) => L431.Actor0.Start.send(p, connection);
        public override bool Send(G4.Calibration p) => L431.Actor0.Start.send(p, connection);
        public override bool Send(G4.Wiring p) => L431.Actor0.Start.send(p, connection);
        public override bool GetState() => L431.Actor0.Start.send_GetState(connection);
        public override bool ForceTrigger() => L431.Actor0.Start.send_ForceTrigger(connection);
        public override bool Restart() => L431.Actor0.Start.send_Restart(connection);
        public override bool Bootloader() => L431.Actor0.Start.send_STM32G474_Bootloader(connection);
    }

    internal sealed class Wire474 : Wire
    {
        L474.Connection connection = null!;

        static Wire474()
        {
            On474.STM32G474_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Info = p);
            On474.STM32G474_Calibration.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Calibration = p);
            On474.STM32G474_Wiring.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Wiring = p);
            On474.STM32G474_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Horizontal = p);
            On474.STM32G474_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Gains[(int)p.input] = p.gain);
            On474.STM32G474_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Trigger = p);
            On474.STM32G474_Square.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz(); // a header lives only during the call
                c.Owner?.Heard(p.__id, s => (s.Square, s.SquareMhz) = (p, mhz));
            };
            On474.STM32G474_Wave.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz();
                c.Owner?.Heard(p.__id, s => (s.Wave, s.WaveMhz) = (p, mhz));
            };
            On474.STM32G474_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, s => s.Subscription = p);
            On474.STM32G474_Frame.handlers += (p, header, c, _) =>
            {
                var sequence = header.capture_sequence();
                c.Owner?.Passed(p.__id, p, sequence);
            };
            On474.STM32G474_StreamScale.handlers += (p, c, _) => c.Owner?.Passed(p.__id, p, 0);
            On474.STM32G474_Samples.handlers += (p, header, c, _) =>
            {
                var first = header.first_index();
                c.Owner?.Passed(p.__id, p, first);
            };
            On474.STM32G474_Logic.handlers += (p, header, c, _) =>
            {
                var first = header.first_index();
                c.Owner?.Passed(p.__id, p, first);
            };
            On474.LostSamples.handlers += (p, header, c, _) =>
            {
                var first = header.first_index();
                c.Owner?.Passed(Packs.LostSamples.__id_, p, first);
            };
            On474.Done.handlers += (c, _) => c.Owner?.Heard(Packs.Done.__id_, _ => { });
            On474.STM32G474_Problem.handlers += (p, c, _) => c.Owner?.Heard(G4.Problem.__id_, s => s.Problem = p);
        }

        public override int Id => new L474.Connection().id;

        public override void Seat(Link link, Session owner)
        {
            connection = new L474.Connection { Owner = owner };
            connection.External(link);
        }

        public override bool Send(G4.Horizontal p) => L474.Actor0.Start.send(p, connection);
        public override bool Send(G4.Vertical p) => L474.Actor0.Start.send(p, connection);
        public override bool Send(G4.Trigger p) => L474.Actor0.Start.send(p, connection);
        public override bool Send(G4.Square p) => L474.Actor0.Start.send(p, 0, connection);
        public override bool Send(G4.Wave p) => L474.Actor0.Start.send(p, 0, connection);
        public override bool Send(G4.WaveTable p) => L474.Actor0.Start.send(p, connection);
        public override bool Send(G4.Subscription p) => L474.Actor0.Start.send(p, connection);
        public override bool Send(G4.Calibration p) => L474.Actor0.Start.send(p, connection);
        public override bool Send(G4.Wiring p) => L474.Actor0.Start.send(p, connection);
        public override bool GetState() => L474.Actor0.Start.send_GetState(connection);
        public override bool ForceTrigger() => L474.Actor0.Start.send_ForceTrigger(connection);
        public override bool Restart() => L474.Actor0.Start.send_Restart(connection);
        public override bool Bootloader() => L474.Actor0.Start.send_STM32G474_Bootloader(connection);
    }
}
