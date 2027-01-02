// What `h guide` tells of the VDS3102 beyond what every instrument of the program does ( ../csharp/Welcome.cs ): how it
// takes data, what costs what, what changes it. Numbers of time were measured over the LAN on 31.12.2026.

namespace AdHocScope;

public sealed partial class Vds3102
{
    internal override string TriggerKinds => "edge video slope pulse " + string.Join(' ', QualifiedKinds) + " ( tg kind= )";

    internal override (int Across, int Up) ScreenDivisions => (20, 10);

    // 8 bit, 25 codes a division, code 0 in the middle of the screen: of the codes -128 .. 127 a capture holds the ends
    // of, the 10 divisions are -125 .. 125
    internal override (double Bottom, double Step)? ScreenOf(Channel channel)
    {
        var code = (channel.High - channel.Low) / 255;
        return Nice(25 * code) ? (channel.Low + 3 * code, 25 * code) : null;
    }

    public override string Notes => """
        data
          8 bit, 25 codes a division, 10 divisions of volts ( range= is all 10 ), 20 of time; 1 GS/s one input, 500 MS/s both
          a capture is the screen: 1000 columns, lowest and highest where a column holds more samples ( "min/max pairs" )
          record memory behind it: up to 10M samples an input ( tb depth= ); me reads all, zm start:length a part
        cost
          c 0.7 s; w sees ~20 captures a second, so it may miss a rare event: use the instrument's triggers or mk
          me of 10M: 7 s ( 8 s both inputs ), leaves the acquisition stopped ( r ), later commands read all of it
        tasks
          frequency: co ( hardware counter, on the triggering input, 0.5 s ) or m; amplitude: a if off screen, then m
          trigger: tg src=ch1 edge=rise level=1.6V ( level=mid: kept in the middle of the signal )
          by width: tg kind=pulse, pw when=shorter width=1us; slow edge: tg kind=slope, sl; video: tg kind=video, vd
          runt, window, dropout: tg kind=, then ru bd do
          long look: tb depth=10M div=..., sn, then me or zm
          every record against a shape: mk make on a good capture, mk on stop=on; mk tells tested and failed
          what happened before: hy on, later hy back=n
          test signal: ge 1kHz duty=50 ( 3.3 V square on the sync connector; never join it to another output )
        state
          me, hy back, sn, x stop the acquisition: r goes on; a held record keeps its settings until r
          ff switches inputs for FFT sampling ( ff off back ); ge makes the sync connector an output
          ss keeps settings for the next start; sf calibrates for good ( probes off ); ne, ks can lock you out of the LAN
        trouble
          "no trigger": fo, or tg mode=auto, or level=mid
          flat line: ch ch1 ( on? coupling? range? zero? ), probe1=, then a
          "the instrument refused to send" on every command: rs confirm=yes
          LAN encrypted or closed: the gateway needs key=FILE ( k; USB needs none )
        """;
}
