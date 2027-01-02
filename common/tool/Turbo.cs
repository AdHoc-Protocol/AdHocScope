// The highest rates of a Blue Pill are made overclocked, one capture at a time, with its USB silent ( STM32F103
// firmware, main.c: turbo ). The one who holds the cable gives it that silence ( UsbPipe.Rest ). The gateway holds it
// and reads every pack, so it knows when a capture is asked above the rates of the normal clock, and rests the line
// then - whoever asked: a page, a program, the recorder.

using org.unirail;

namespace AdHocScope.Files;

using F = org.unirail.AdHocScope.Viewer.STM32F103_;

/// <summary>What the instrument of the session has told that decides about a rest. Read and written under the lock of
/// the gateway's instrument.</summary>
internal sealed class Turbo
{
    /// <summary>Something told may have changed what is due: a capture has come, a setting.</summary>
    public readonly AutoResetEvent Changed = new(false);

    // of Info: the highest rates of the normal clock
    uint one, both, logic, mixed;
    // of Horizontal, Trigger and Subscription: what is asked and whether captures are wanted
    F.Mode mode;
    bool withLogic, frames, running = true, auto = true;
    uint rate, stream;

    public void Forget()
    {
        (one, both, logic, mixed, rate, stream) = (0, 0, 0, 0, 0, 0);
        (mode, withLogic, frames, running, auto) = (F.Mode.One, false, false, true, true);
    }

    /// <summary>Takes note of a pack of the instrument; value: that of a pack that is a number ( a value pack ).</summary>
    public void Heard(AdHoc.Connection.Receiver.BytesDst pack, ulong value)
    {
        switch (pack)
        {
            case F.Info i:
                (one, both, logic) = (i.max_rate_one_hz, i.max_rate_both_hz, i.max_rate_logic_hz);
                mixed = i.max_rate_mixed_hz_hasValue ? i.max_rate_mixed_hz : 0;
                break;
            case F.Horizontal.Handler:
                var h = new F.Horizontal(value);
                if (h.mode_hasValue) mode = h.mode;
                if (h.with_logic_hasValue) withLogic = h.with_logic;
                if (h.rate_hz_hasValue) rate = h.rate_hz;
                break;
            case F.Trigger.Handler:
                var t = new F.Trigger(value);
                if (t.running_hasValue) running = t.running;
                if (t.mode_hasValue) auto = t.mode == org.unirail.AdHocScope.Viewer.BasicTriggerMode.Auto;
                break;
            case F.Subscription.Handler:
                var s = new F.Subscription((uint)value);
                if (s.frames_hasValue) frames = s.frames;
                if (s.stream_hz_hasValue) stream = s.stream_hz;
                break;
            case F.Frame: break;
            default: return;
        }
        Changed.Set();
    }

    /// <summary>How long the line is to rest for a capture, ms; 0: no rest is due.</summary>
    public int Rest
    {
        get
        {
            var top = withLogic && mode != F.Mode.Logic ? mixed : mode == F.Mode.Both ? both : mode == F.Mode.Logic ? logic : one;
            // the rate told is the one made, which may be a hertz above the highest of the normal clock
            if (top == 0 || rate <= top + top / 1000 || !frames || !running || stream != 0) return 0;
            return auto ? 10 : 40; // Auto shows a capture without the trigger anyway: it is waited for less
        }
    }
}
