// Every command has a code of one or two letters or digits, and only the code is typed: a command line begins with it, a
// server matches it with no work, an assistant spends no tokens on long words ( the owner's rule ). The name says what
// the command is: it keys its help and the program's own dispatch, and a name typed by a person is answered with the code.
// A command of a command ( "ref record", "drive get" ) has a code of its own, typed alone. Codes of a family mostly
// begin alike: b calibration, f spectrum, k keys, r ref, t tape and timing, y factory, z zero.
//
// The program dispatches by names. The words are translated where a person or an assistant types them ( Typed ), and the
// code is put back where the program tells a command line it has made itself ( Line ). The methods of the C# API are not
// commands and keep their names.

// Three codes belong to the MCP server alone ( common/tool/Mcp.cs ) and must stay free here: fg and fp, the files of the
// captures folder, and wj, the answer of a command still running.

namespace AdHocScope;

public static class Codes
{
    // A name of several words is written with '_'. Names that share a code are one command under two names: the first is
    // the one the program dispatches by.
    const string Table = """
        help:h look:l identify:id functions:fn api:ap
        gateway:gw record:rc ai:ai mcp:mc exit:q quit:q use:us
        info:in state:s set:se undo:u redo:re changes:cg auto:a cap:c single:sn sweep:sw watch:w longrec:lr longrec_show:ls
        catch:cx
        wave:wv meas:m cursor:cu xy:xy picture:pc spec:f tf:tf levels:lv step:st rail:ra jitter:ji quality:qa eye:ey
        timing:tm phase:ph delay:dy pulses:pu
        check:ck find:fd odd:od like:lk verify:vf cmp:cm
        ref:rf ref_record:rr ref_compare:rm ref_diff:rd ref_show:rw ref_list:rl ref_del:rk ref_rename:rn
        uart:ua i2c:i2 spi:sp can:ca lin:ln modbus:mb dmx:dx nmea:nm onewire:ow eth:et swd:sd mdio:md i2s:is sbus:sb
        crsf:cf dshot:ds servo:sv ws2812:ws ir:ir rc5:r5 dht:dh wiegand:wg ps2:ps midi:mi jtag:jg usb:ub parallel:pl
        detect:de bits:bi crc:cc la:la
        kline:kl j1850:j8 sent:sj psi5:p5 pwm:du obd:ob smbus:pm usbpd:pd cec:hd flexray:fx
        tape:tp tape_list:tp tape_start:ts tape_stop:tx tape_view:tv tape_get:tt tape_xlsx:tw tape_excel:tq
        history:hi trend:tr packets:pa probe:pb probes:pp
        point:pt shown:sh note:nt
        save:sa load:ld files:fi what:wh instruments:im excel:ex excel_query:eq firmware:fw
        force:fo run:r stop:x autoset:as channel:ch timebase:tb trigger:tg pulse:pw slope:sl video:vd runt:ru band:bd dropout:do levelmid:lm fft:ff
        outputs:op zoom:zm past:hy mask:mk counter:co memory:me mem:me settings:sg settings_save:ss settings_reset:rt reset:rt
        selfcal:sf restorecal:rz net:ne network:ne
        keys:k keys_set:ks keys_check:kc keys_clear:kx restart:rs report:rp monitor:mn flash:fl caltables:ct calscript:cs
        factory:y factory_dac:yd factory_trigshift:ys factory_fullscale:yf factory_finegain:yg factory_coarsegain:yc
        factory_trigvalue:yv factory_adcphase:ya factory_identity:yi factory_store:yt factory_script:yr factory_bench:yb
        factory_bench_start:yo factory_bench_next:yn factory_bench_accept:yk factory_bench_reject:yj
        factory_bench_abort:yx
        health:he horizontal:hz vertical:vt log:lg log_show:lw logic:lc panel:pn threshold:th captures:cv
        calibration:cb calibration_zero:bz calibration_5v:bv calibration_gain:bg calibration_reset:br
        calibration_backup:bk calibration_restore:bt calibration_save:bs calibration_load:bl
        drive:dv drive_list:dv drive_get:dg drive_del:dd drive_save:dw drive_wave:dw drive_picture:dp
        table:tl measure:ms poweroff:po stream:sm response:ro gain:gn key:kp
        range:rg zero:zr autozero:zr zero_cal:zc zero_clear:zl zero_cancel:zx
        average:av clock:kk held:pk peek:pk screenshot:sc shot:sc segment:gm segments:gs center:ce
        frontend:fe inputs:ip join:jn boot:bo overclock:oc meter:mt meter_log:ml meter_load:mo meter_show:mo view:vw
        frames:fr tester:te crash:cr window:wn diag:di resetstats:zs spectrum:fs update:up wavefile:wf gen:ge light:lt
        beep:be
        math:mx glitches:gl power:pf crank:vk cam:vc injector:vj ignition:vi actuator:vp alternator:va battery:vb sensor:vs lambda:vo
        job:jb job_add:ja job_view:jv job_mark:jm job_ask:jq job_wait:jw job_record:jr
        sample:gr collate:gc golden:gb overlay:gp
        """;

    static readonly (string Name, string Code)[] Pairs =
    [
        .. Table.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split(':'))
            .Select(pair => (pair[0].Replace('_', ' '), pair[1])),
    ];

    /// <summary>Name - code; a name of several words stands with spaces.</summary>
    public static readonly IReadOnlyDictionary<string, string> All = Pairs.ToDictionary(p => p.Name, p => p.Code);

    static readonly Dictionary<string, string> Names = Pairs.DistinctBy(p => p.Code).ToDictionary(p => p.Code, p => p.Name);

    // what check and packets are asked for: a protocol, named by the code of its command
    static readonly HashSet<string> Protocols =
    [
        "uart", "i2c", "spi", "can", "onewire", "ir", "lin", "dmx", "modbus", "nmea", "swd", "mdio", "i2s", "sbus", "crsf", "dshot", "servo",
        "dht", "wiegand", "ps2", "midi", "jtag", "usb", "rc5", "parallel", "kline", "j1850", "sent", "psi5", "pwm", "smbus", "usbpd", "cec", "flexray",
    ];

    /// <summary>The name a typed code stands for ( "se" - "set", "ts" - "tape start" ); null: the word is no code.</summary>
    public static string? Name(string code)
    {
        var word = code.ToLowerInvariant();
        return word is "-h" or "--help" ? "help" : Names.GetValueOrDefault(word);
    }

    /// <summary>The code of a command; a word that is no command as it is.</summary>
    public static string Of(string name) => All.GetValueOrDefault(name, name);

    /// <summary>The names of one command ( mem, memory ): a driver takes one of them.</summary>
    internal static IEnumerable<string> Same(string name) =>
        All.TryGetValue(name, out var code) ? Pairs.Where(p => p.Code == code).Select(p => p.Name) : [name];

    // the name the words begin with, the longest there is, and how many of them it takes; 0: they begin with none
    static (string Name, int Words) Leading(IReadOnlyList<string> words)
    {
        for (var n = Math.Min(3, words.Count); n > 0; n--)
        {
            var name = string.Join(' ', words.Take(n)).ToLowerInvariant();
            if (All.ContainsKey(name))
                return (name, n);
        }
        return ("", 0);
    }

    // "measure" is the name of the meter's command: who types it mostly wants a signal measured
    static ScopeException Refused(string typed, string name) => new($"no command {typed}: \"{name}\" is {All[name]}",
        name == "measure" ? $"a signal is measured by {All["meas"]}" : "see h");

    /// <summary>
    /// The words of a line a person or an assistant typed, as the program dispatches them: the name in place of the code
    /// the line begins with, a name of several words as several words. A name typed instead of a code is refused with the
    /// code. The words after help and functions are what is asked for and stay as they are.
    /// </summary>
    public static string[] Typed(IReadOnlyList<string> words)
    {
        if (words.Count == 0)
            return [];
        if (Name(words[0]) is not { } name)
        {
            var (known, _) = Leading(words);
            throw known.Length > 0 ? Refused(words[0], known) : new ScopeException($"no command {words[0]}", "h lists every command");
        }

        string[] typed = [.. name.Split(' '), .. words.Skip(1)];
        if (name is "help" or "functions")
            return typed;
        // the second word of a command of a command is not typed after the code of the first
        var (longer, count) = Leading(typed);
        if (count > name.Split(' ').Length)
            throw Refused($"{words[0]} {words[1]}", longer);
        if (name is "check" or "packets" && typed.Length > 1)
        {
            if (Name(typed[1]) is { } protocol && Protocols.Contains(protocol))
                typed[1] = protocol;
            else if (Protocols.Contains(typed[1].ToLowerInvariant()))
                throw Refused(typed[1], typed[1].ToLowerInvariant());
        }
        return typed;
    }

    /// <summary>A command line the program has made, as a person types it: the code in place of the name ( "set
    /// range1=1V" - "se range1=1V", "check i2c scl=d1" - "ck i2 scl=d1" ).</summary>
    public static string Line(string command)
    {
        var words = command.Split(' ');
        var (name, count) = Leading(words);
        if (count == 0)
            return command;
        if (name is "check" or "packets" && words.Length > 1 && Protocols.Contains(words[1]))
            words[1] = All[words[1]];
        return string.Join(' ', words.Skip(count).Prepend(All[name]));
    }

    /// <summary>A command line in either form, with the name: what a history keeps, what a driver tells.</summary>
    internal static string Named(string line)
    {
        var space = line.IndexOf(' ');
        var first = space < 0 ? line : line[..space];
        return Names.TryGetValue(first, out var name) ? name + line[first.Length..] : line;
    }
}
