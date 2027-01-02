// A settings file of the viewer ( ../protocol/AdHocScope.cs, the connection SettingsFile; ../../viewer/core/kept.ts
// writes it ), in words: which groups it holds, of which instruments. No value of a key or of an address is told.

using System.Text;
using AdHocScope;
using SettingsFile = org.unirail.AdHocScope.SettingsFile;
using Packs = org.unirail.AdHocScope.Viewer;

namespace org.unirail.AdHocScope.SettingsFile
{
    public partial class Connection
    {
        internal global::AdHocScope.Files.SettingsReport? Owner; // whom the packs of a file are read to
    }
}

namespace AdHocScope.Files
{
    internal sealed class SettingsReport
    {
        /// <summary>The name the Signature of a settings file has where a data file names its instrument.</summary>
        public const string NAME = "AdHocScope settings";
        const string PIECE = "piece"; // of the data file of a reference record: not told

        Packs.Signature? signature;
        bool sealed_;
        readonly List<byte[]> items = [];
        readonly List<(string Kind, string Of)> groups = [];

        static SettingsReport()
        {
            SettingsFile.Actor0.Start.OnReceiveD.Signature.handlers += (p, c, _) => { if (c.Owner is { } o) o.signature = p; };
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptSealed.handlers += (_, c, _) => { if (c.Owner is { } o) o.sealed_ = true; };
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptItem.handlers += (p, c, _) => { if (c.Owner is { } o && p._pack is { } bytes) o.items.Add([.. bytes]); };
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptPage.handlers += (_, c, _) => c.Owner?.groups.Add(("Page", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptGateways.handlers += (_, c, _) => c.Owner?.groups.Add(("Gateways", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptInstrument.handlers += (p, c, _) => c.Owner?.groups.Add(("Instrument", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptPanel.handlers += (p, c, _) => c.Owner?.groups.Add(("Panel", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptVoltmeter.handlers += (_, c, _) => c.Owner?.groups.Add(("Voltmeter", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptWatchdog.handlers += (_, c, _) => c.Owner?.groups.Add(("Watchdog", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptLive.handlers += (_, c, _) => c.Owner?.groups.Add(("Live", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptAnalysis.handlers += (_, c, _) => c.Owner?.groups.Add(("Analysis", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptSources.handlers += (p, c, _) => c.Owner?.groups.Add(("Sources", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptMath.handlers += (p, c, _) => c.Owner?.groups.Add(("Math", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptXY.handlers += (p, c, _) => c.Owner?.groups.Add(("XY", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptView.handlers += (p, c, _) => c.Owner?.groups.Add(("View", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptDecoder.handlers += (p, c, _) => c.Owner?.groups.Add(("Decoder", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptWave.handlers += (p, c, _) => c.Owner?.groups.Add(("Wave", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptBode.handlers += (_, c, _) => c.Owner?.groups.Add(("Bode", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptBodeReference.handlers += (_, c, _) => c.Owner?.groups.Add(("BodeReference", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptRecorders.handlers += (_, c, _) => c.Owner?.groups.Add(("Recorders", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptSequence.handlers += (_, c, _) => c.Owner?.groups.Add(("Sequence", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptLanKey.handlers += (_, c, _) => c.Owner?.groups.Add(("LanKey ( secret )", ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptReference.handlers += (p, c, _) => c.Owner?.groups.Add(("Reference", p.name ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptZoom.handlers += (p, c, _) => c.Owner?.groups.Add(("Zoom", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptMask.handlers += (p, c, _) => c.Owner?.groups.Add(("Mask", p.instrument ?? ""));
            SettingsFile.Actor0.Start.OnReceiveD.Viewer_KeptRecord.handlers += (_, c, _) => c.Owner?.groups.Add((PIECE, ""));
        }

        void Read(byte[] bytes)
        {
            CommonFile.Quiet(); // the bytes may be no settings file, and `wh` answers that in its own words
            var link = new SettingsFile.Connection { Owner = this };
            link.External(new Offline());
            try
            {
                link.receiver.Write(bytes, 0, bytes.Length);
            }
            catch (Exception) { } // whatever the receiver threw: what was read before it stands
        }

        /// <summary>The settings file in words; null - the file is none.</summary>
        internal static string? Of(string path)
        {
            var bytes = File.ReadAllBytes(path);
            var report = new SettingsReport();
            report.Read(bytes);
            if (report.signature is not { } s || s.magic != Packs.@const.MAGIC || s.instrument != NAME)
                return null;
            var text = new StringBuilder($"a settings file of the AdHocScope viewer ( format {s.format} )");
            if (report.sealed_)
                return text.Append("\nencrypted with a password; the viewer imports it: System, Settings of this browser").ToString();
            foreach (var item in report.items.ToArray())
                report.Read(item);
            foreach (var kind in report.groups.Where(g => g.Kind != PIECE).GroupBy(g => g.Kind))
            {
                var of = kind.Select(g => g.Of).Where(o => o.Length > 0).Distinct().ToArray();
                text.Append($"\n  {kind.Key}").Append(of.Length > 0 ? $": {string.Join(", ", of)}" : "");
            }
            if (report.items.Count > report.groups.Count)
                text.Append($"\n  {report.items.Count - report.groups.Count} more, of a newer viewer");
            return text.ToString();
        }
    }
}
