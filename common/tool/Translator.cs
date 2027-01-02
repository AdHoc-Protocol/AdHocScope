// What the instrument sends, one pack after another, as the packs of the common format with their places in the stream:
// for a recording on the disk and for the `record` of the AI access.

using System.Numerics;
using Packs = org.unirail.AdHocScope.Viewer;
using G4 = org.unirail.AdHocScope.Viewer.STM32G474_;

namespace AdHocScope.Files;

internal sealed class Translator
{
    G4.StreamScale? scale;
    long shift = long.MinValue, at; // what is added to a place of the instrument, and the place reached

    /// <summary>The instants of the stream from its first one here, the lost ones included.</summary>
    public long Reached { get; private set; }
    /// <summary>Instants a second of the stream; 0 - none came.</summary>
    public double Rate => scale?.rate_hz ?? 0;
    /// <summary>The stream that was taken has ended, or goes on at another rate or with other inputs.</summary>
    public bool Changed { get; private set; }

    /// <summary>The instrument counts from where it likes, and anew after a stream was stopped: in the file the places go
    /// on from 0.</summary>
    ulong Place(ulong first, long instants)
    {
        if (shift == long.MinValue)
            shift = -(long)first;
        if ((long)first + shift < at)
            shift = at - (long)first; // it counts anew
        var place = (long)first + shift;
        at = place + instants;
        Reached = at;
        return (ulong)place;
    }

    /// <summary>The packs of the file for a pack of the instrument; header: its capture number or its first instant.
    /// Nothing comes of the parts of a stream before its scale, or after it has changed.</summary>
    public IEnumerable<(object Pack, ulong First)> Take(object pack, ulong header, Meaning meaning)
    {
        switch (pack)
        {
            case G4.Frame f:
                return [(Format.Capture(f, (uint)header, meaning), 0UL)];
            case G4.StreamScale s:
                if (Changed)
                    return [];
                if (s.rate_hz <= 0 || scale != null && (s.rate_hz != scale.rate_hz || s.inputs != scale.inputs || s.logic != scale.logic || s.bits != scale.bits))
                {
                    Changed = scale != null;
                    return [];
                }
                scale = s; // told anew, the same: the gains may be others
                return [(Format.Start(s, meaning), 0UL)];
            case G4.Samples p when scale != null && !Changed:
            {
                var k = BitOperations.PopCount(scale.inputs);
                var bytes = p._data?.Count ?? 0;
                if (k == 0 || bytes == 0)
                    return [];
                var instants = (scale.bits == G4.StreamBits.B8 ? bytes : bytes * 2 / 3) / k;
                return [(Format.Data(p), Place(header, instants))];
            }
            case G4.Logic p when scale != null && !Changed && scale.inputs == 0:
            {
                var first = Place(header, p.instants);
                return [.. Format.Lines(p, scale.logic, first).Select(x => ((object)x.Pack, x.First))];
            }
            case Packs.LostSamples lost when scale != null && !Changed:
                return [(new Packs.Lost(lost.count), Place(header, lost.count))];
            default:
                return [];
        }
    }
}
