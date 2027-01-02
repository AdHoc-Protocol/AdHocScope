// Who else is connected to the instrument. The scope has no knobs: a setting that changes by itself was changed by
// another program, or by a person at a page of this gateway or of the instrument. The instrument tells who it holds a
// line to ( Clients: with every GetState and whenever one comes or goes ); a firmware before 31.12.2026 does not, and
// then nothing is claimed either way. The one marked "you" is this program's gateway: it is never listed.

using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using On = org.unirail.AdHocScope.VDS3102Link.Actor0.Start.OnReceiveD;

namespace AdHocScope;

public sealed partial class Vds3102
{
    D.Clients? present; // as last told; null: not told
    long presentAt;     // when: the times in it are of then

    static void RegisterClients() => On.VDS3102_Clients.handlers += (p, c, _) =>
        c.Owner?.Heard(p.__id, o => (o.present, o.presentAt) = (p, Environment.TickCount64));

    /// <summary>The clients of the instrument besides this gateway, one in words each; null: not told.</summary>
    string[]? Company()
    {
        lock (gate)
        {
            if (present is not { } told)
                return null;
            var since = (Environment.TickCount64 - presentAt) / 1000;
            var words = new List<string>();
            for (var i = 0; i < told.list_len(); i++)
            {
                var one = told._list![i];
                if (one.you)
                    continue;
                var a = one.address;
                var who = one.kind switch
                {
                    D.LinkKind.USB => "a program over USB",
                    D.LinkKind.Web => $"a web page at {a >> 24}.{a >> 16 & 255}.{a >> 8 & 255}.{a & 255}",
                    _ => $"a program at {a >> 24}.{a >> 16 & 255}.{a >> 8 & 255}.{a & 255}",
                };
                var held = one.seconds + since;
                words.Add($"{who}{(one.encrypted ? ", encrypted," : "")} for {(held < 90 ? $"{held} s" : held < 5400 ? $"{held / 60} min" : $"{held / 3600} h")}");
            }
            return [.. words];
        }
    }

    /// <summary>Said under the settings only when there is someone: most often there is nobody.</summary>
    string CompanyLine() => Company() is { Length: > 0 } some ? $"\nalso connected to the instrument: {string.Join("; ", some)}" : "";

    /// <summary>To whom a change that this program did not make is laid ( Others ).</summary>
    internal override string Whose => Company() switch
    {
        null => base.Whose,
        [] => "by the person at a page of the gateway or another program of it ( nothing else is connected to the instrument now )",
        var some => $"by the person or another program ( connected to the instrument besides this one: {string.Join("; ", some)} )",
    };
}
