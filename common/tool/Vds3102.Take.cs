// What the analyses that take their own record ( "vk ch1 take" ) need of this instrument: an input set to show a window of
// volts, and a record from the record memory rather than the 1000 columns of the screen.

using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.VDS3102;

namespace AdHocScope;

public sealed partial class Vds3102
{
    // the finest V/div that shows the window within eight divisions, its middle put in the middle of the screen
    protected internal override void Cover(string source, double low, double high)
    {
        Refresh();
        var i = source == "ch2" ? 1 : 0;
        double span = high - low, middle = (high + low) / 2;
        var fit = 0;
        for (; fit < Constants.UV_PER_DIV.Length - 1; fit++)
        {
            var per = Constants.UV_PER_DIV[fit] / 1e6 * Probe(i);
            if (span <= 8 * per && Math.Abs(middle) <= 11 * per) // the offset DAC reaches some 11 divisions
                break;
        }
        // wider than the coarsest range shows ( -5..75 V of an injector with a x1 probe ): the window cannot hold all of it,
        // so it keeps ground in view as far as that goes - a window around the middle of the request would cut off the
        // whole of a small signal, which then reads as a line that stands still
        var coarsest = Constants.UV_PER_DIV[fit] / 1e6 * Probe(i);
        if (span > 8 * coarsest)
            middle = Math.Clamp(0, low + 4 * coarsest, high - 4 * coarsest);
        var zero = (short)Math.Clamp(Math.Round(-middle / (Constants.UV_PER_DIV[fit] / 1e6 * Probe(i)) * Steps), -ZeroLimit, ZeroLimit);
        Change(new D.Vertical { channel = (Packs.TwoChannels)i, volts_div = (D.Range)fit, zero = zero });
    }

    protected internal override Capture Deep(bool ch1, bool ch2, double seconds, double wait, int samples = 0)
    {
        Set(new Setup { Span = seconds });
        var depth = samples >= 10_000_000 ? "10M" : samples is 0 or >= 1_000_000 ? "1M" : samples >= 100_000 ? "100k" : "10k";
        Command("timebase", [], new Dictionary<string, string> { ["depth"] = depth });
        // a capture taken wholly with these settings ( and triggered, where a trigger is waited for ), then the rest of it
        Capture(wait: wait);
        Busy.Sleep(1000 * Math.Min(10, 0.3 * seconds));
        var was = running;
        var record = ReadMemory(ch1, ch2);
        if (was)
            Run(); // reading the record memory stops the acquisition
        return record;
    }
}
