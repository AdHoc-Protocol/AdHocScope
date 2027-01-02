// "vk ch1 take": a car analysis that sets the instrument up for its signal, takes a record of its own, judges it and puts
// the settings back. One line instead of inputs, coupling, range, time base, trigger, record and restore typed each time.

namespace AdHocScope;

internal static class Takes
{
    // seconds of the record; the volts the input shows, or null: looked for on the signal itself, with so many volts to
    // spare at the least on either side; the inputs when the line names none
    sealed record Recipe(double Seconds, (double Low, double High)? Window, double Spare, int Inputs);

    static Recipe? Of(string command) => command switch
    {
        "crank" => new(1, null, 0.5, 1),
        "cam" => new(1, null, 0.5, 2),
        "injector" => new(1, (-5, 75), 0, 1),
        "ignition" => new(1, (-20, 450), 0, 1),
        "actuator" => new(1, (-5, 75), 0, 1),
        "alternator" => new(0.2, null, 1, 1),
        "battery" => new(4, (6, 15), 0, 1),
        "sensor" => new(10, (0, 5.5), 0, 1),
        "lambda" => new(12, (-0.1, 1.2), 0, 1),
        "can" => new(0.04, null, 0.3, 2),
        "identify" => new(0.2, null, 0.5, 2),
        "lin" => new(0.2, null, 1, 1),
        _ => null,
    };

    internal static bool Can(string command) => Of(command) != null;

    /// <summary>`h take`.</summary>
    internal const string Help = """
        take: `vk ch1 take` sets the instrument up for that signal, records, judges and puts the settings back.
        Commands with take: vk vc vj vi vp ( car signals ), va vb ( supply ), vs vo ( sensors ), ca ln ( buses ),
        id ( what is on the inputs; it takes one by itself when a capture shows too little - take=no: never ).
          name it takes: ch1 ch2 ( both where the command needs two: ground clips are one, tell the person, grounds=ok )
          take=<length>  a longer record ( take=30s ); name=x keeps it so ( else vk-ch1, vk-ch1-2 ...: never over an earlier one )
          vk, vc wait for the crank: a flat sensor is waited on ( wait=60 by default ): then say "crank now"
          vk ... wait=60  also waits for a dropout ( the instrument's dropout trigger ): move the harness meanwhile;
                          stuck=low|high where the lost signal stays ( found by itself else )
          vb waits for the starter to pull the battery down
        A long command answers "still running ... wj N": the progress line says what the person should do now.
        "ok" covers the seconds of the record only: a fault that comes and goes less often is not excluded.
        """;

    /// <summary>The record of the command as its recipe sets it, kept under a name of its own; the settings are as before
    /// after it. A crank or cam record waits for the signal to move; vk with wait= waits for a dropout. grounds: the
    /// person was told about the joined ground clips; stuck: the level a dropout sticks at. Told: what was done, the line
    /// before the verdict. seen: a capture that showed the signal, its swing stays inside the fitted window ( a burst may
    /// be silent while the window is fitted ).</summary>
    internal static (Capture Capture, string Told) Record(Scope scope, string command, IReadOnlyList<string> words,
        IReadOnlyDictionary<string, string> kv, string length, double? wait, string? name, string? grounds = null, string? stuck = null, Capture? seen = null)
    {
        var recipe = Of(command)!;
        if (scope.Absent is { } none)
            throw none;
        var seconds = length.Length > 0 ? Units.Parse(length, 's', "take") : recipe.Seconds;
        if (!(seconds is >= 1e-4 and <= 200))
            throw new ScopeException($"take={length}: a record of 100us to 200s", $"{Codes.Of(command)} ch1 take");

        // the inputs the line names, in any of its words
        var named = string.Join(' ', words.Concat(kv.Where(p => p.Key is "src" or "crank" or "cam" or "sync").Select(p => p.Value))).ToLowerInvariant();
        bool one = named.Contains("ch1"), two = named.Contains("ch2");
        if (!one && !two)
            (one, two) = (true, recipe.Inputs > 1);
        else if (command == "cam")
            (one, two) = (true, true);
        var inputs = new List<string>();
        if (one) inputs.Add("ch1");
        if (two) inputs.Add("ch2");
        if (stuck is not (null or "high" or "low"))
            throw new ScopeException($"{Codes.Of(command)}: stuck={stuck}", "stuck=high or stuck=low: where the signal stays while it is lost");
        // a record that is compared against must not be the one this take writes
        var against = new[] { "with", "ref" }.SelectMany(k => kv.TryGetValue(k, out var v) ? v.Split(',', StringSplitOptions.RemoveEmptyEntries) : []).ToList();
        if (name != null && against.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new ScopeException($"{Codes.Of(command)}: name={name} is the record this take is to be compared with", "another name=, or none: a new one is made");
        foreach (var other in against)
            _ = scope.Load(other); // a wrong name is told before anything is recorded
        if (inputs.Count > 1 && command is not ("can" or "lin" or "identify"))
            Golden.GroundsAgreed(grounds);
        // the input named first is the one a dropout is waited on
        var watched = words.Select(w => w.ToLowerInvariant()).FirstOrDefault(inputs.Contains) ?? inputs[0];

        var before = Undo.Before(scope);
        scope.Mine ??= new Own(); // what the recipe sets is what goes back after it, nothing another sets meanwhile
        var console = Console.Out;
        Capture taken;
        var how = "";
        List<string> left = [];
        Console.SetOut(new Undo.Muted(console, Environment.CurrentManagedThreadId));
        try
        {
            scope.Set(new Setup
            {
                Mode = one && two ? "both" : two ? "ch2" : "one", Trigger = "auto",
                Coupling1 = one ? "dc" : null, Coupling2 = two ? "dc" : null,
            });
            if (recipe.Window is { } fixed_)
                foreach (var input in inputs)
                    scope.Cover(input, fixed_.Low, fixed_.High);
            else
                Fit(scope, inputs, Math.Min(seconds, 0.5), recipe.Spare, seen);

            var waiting = wait ?? (command == "battery" ? 60 : 3 + 2 * seconds);
            if (command == "battery")
                how = ArmForCrank(scope, inputs[0], seconds, waiting);
            if (command is "crank" or "cam")
                how = WaitForSignal(scope, watched, inputs, seconds, wait ?? 60);
            Capture? caught = null;
            if (command == "crank" && wait is > 0)
            {
                var (got, told_) = Dropout(scope, watched, one, two, seconds, wait.Value, stuck);
                (caught, how) = (got, how + told_);
            }
            try
            {
                taken = caught ?? scope.Deep(one, two, seconds, waiting);
            }
            catch (ScopeException) when (command == "battery")
            {
                throw new ScopeException($"vb: no crank in {Units.Fixed(waiting, 0)}s: the voltage did not fall by 1 V", "crank the engine after the command is sent ( wait=120 waits longer ), or send it again while the starter turns: it records at once");
            }
        }
        finally
        {
            // whatever happened: the instrument is left as it was found
            try
            {
                if (before != null)
                    left = Undo.Restore(scope, before, scope.Mine);
            }
            catch (ScopeException e)
            {
                (before, how) = (null, $"{how}; setting back failed: {e.Message}");
            }
            Console.SetOut(console);
        }

        // never over an earlier record: it may be the good one, or the one before a repair
        name ??= Free($"{Codes.Of(command)}-{string.Join("-", inputs)}");
        taken.Name = name;
        scope.Save(name, taken);
        var told = $"recorded {Units.Si(taken.Seconds, "s", 3)}{how} ( kept as {name}; " +
                   (before == null ? "the settings are those of the record" : left.Count == 0 ? "settings restored" : "not set back: " + string.Join("; ", left.Select(Codes.Line))) + " )";
        // a 12 V signal that never passes 1.6 V is nearly always a probe switched to x10 that the program takes for x1
        if (command is not ("sensor" or "lambda" or "can" or "lin" or "identify"))
            foreach (var input in inputs)
            {
                var range = Measure.Range(Dsp.Read(taken, input).V);
                if (Math.Max(Math.Abs(range.Item1), Math.Abs(range.Item2)) < 1.6 && scope.Probe(input == "ch2" ? 1 : 0) == 1)
                    told += $"\n{input} never passes 1.6 V: if the switch on that probe is at x10, set ch {input} probe=10 and take it again";
            }
        // samples at the end of the window are the window's, not the signal's: said before the verdict is read
        // ( id says it itself, under its answer )
        foreach (var input in command == "identify" ? [] : inputs)
            if (taken.Channels.FirstOrDefault(c => c.Name.Equals(input, StringComparison.OrdinalIgnoreCase)) is { } channel
                && Cut(channel, Measure.Range(channel.Volts)))
                told += $"\n{input} reaches the end of its window {Units.Volts(channel.Low)}..{Units.Volts(channel.High)}: cut off there " +
                        $"( a probe at x10 shows 10 times more: set ch {input} probe=10 )";
        return (taken, told);
    }

    /// <summary>Whether a signal of this range stands at an end of what its input showed.</summary>
    internal static bool Cut(Channel channel, (double Low, double High) range)
    {
        var one = (channel.High - channel.Low) / 250; // a code of the converter
        return range.High >= channel.High - one || range.Low <= channel.Low + one;
    }

    // widest first, then around what was seen, twice: the first look on a wide range is rough
    static void Fit(Scope scope, List<string> inputs, double seconds, double spare, Capture? seen = null)
    {
        foreach (var input in inputs)
            scope.Cover(input, -40, 40);
        scope.Set(new Setup { Span = seconds });
        for (var pass = 0; pass < 2; pass++)
        {
            var c = scope.Look();
            foreach (var input in inputs)
            {
                if (c.Channels.All(x => !x.Name.Equals(input, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var (low, high) = Measure.Range(c[input]);
                if (seen?.Channels.Find(x => x.Name.Equals(input, StringComparison.OrdinalIgnoreCase)) is { } held)
                {
                    var (least, most) = Measure.Range(held.Volts);
                    (low, high) = (Math.Min(low, least), Math.Max(high, most));
                }
                var margin = Math.Max(spare, 0.2 * (high - low));
                scope.Cover(input, low - margin, high + margin);
            }
        }
    }

    static string Free(string stem)
    {
        var taken = Scope.Files().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = stem;
        for (var i = 2; taken.Contains(name); i++)
            name = $"{stem}-{i}";
        return name;
    }

    // a sensor of a standing engine is flat: the record is made once it moves, so the person may crank after the command
    // the most a silent line shows on a wide range: its noise is a few steps of the range, not a signal
    static double Still(Channel channel) => Math.Max(0.5, channel.Ranged ? 10 * (channel.High - channel.Low) / 256 : 0.5);

    static string WaitForSignal(Scope scope, string input, List<string> inputs, double seconds, double wait)
    {
        bool Moves(Capture c)
        {
            if (c.Channels.Find(x => x.Name.Equals(input, StringComparison.OrdinalIgnoreCase)) is not { } held)
                return true; // nothing to tell by: record as it is
            var (low, high) = Measure.Range(held.Volts);
            return high - low > Still(held);
        }
        scope.Cover(input, -20, 20);
        scope.Set(new Setup { Span = 0.2 });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        if (Moves(scope.Look()))
        {
            Fit(scope, inputs, Math.Min(seconds, 0.5), 0.5);
            return "";
        }
        var moved = false;
        using (Busy.Step($"crank the engine now: {input} is flat, the record starts when it moves", wait))
            while (!moved && watch.Elapsed.TotalSeconds < wait)
            {
                Busy.Halt();
                moved = Moves(scope.Look());
            }
        Fit(scope, inputs, Math.Min(seconds, 0.5), 0.5);
        return moved
            ? $" once {input} moved ( {Units.Fixed(watch.Elapsed.TotalSeconds, 0)}s after the command )"
            : $" ( {input} did not move in {Units.Fixed(wait, 0)}s: if the engine was cranked in that time, the sensor gives nothing )";
    }

    // vk wait=: the instrument's dropout trigger catches the moment the signal stays away longer than it ever does
    static (Capture? Caught, string Told) Dropout(Scope scope, string input, bool one, bool two, double seconds, double wait, string? stuck)
    {
        var c = scope.Look();
        var w = Dsp.Read(c, input);
        var (min, _) = Measure.Range(w.Low);
        var (_, max) = Measure.Range(w.High);
        if (c.Channels.Find(x => x.Name.Equals(input, StringComparison.OrdinalIgnoreCase)) is { } seen && max - min < Still(seen))
            return (null, ""); // nothing to lose
        // by the ends of every column, not its middle: a column with an edge in it holds both levels, its middle neither
        var (bottom, top, share) = Dsp.TwoLevels([.. w.Low, .. w.High]);
        var two_ = share >= 0.85 && top - bottom > 0.8;
        // two levels: a lost wire stays at its pull-up; a sine of an inductive sensor: it stays at its middle
        var high = stuck == null ? two_ : stuck == "high";
        var level = two_ ? (top + bottom) / 2 : Dsp.Quantiles(w.V, 0.5)[0] + 0.3 * (max - Dsp.Quantiles(w.V, 0.5)[0]);
        var runs = new List<int>();
        for (int i = 0, run = 0; i < w.N; i++)
        {
            if (high ? w.V[i] > level : w.V[i] < level)
                run++;
            else if (run > 0)
            {
                runs.Add(run);
                run = 0;
            }
        }
        if (runs.Count < 4)
            return (null, " ( no teeth clear enough to set a dropout trigger by )");
        runs.Sort();
        // the gap of the wheel is some times the usual stretch; a dropout already in this look is far longer
        var usual = runs[runs.Count / 2];
        var time = 1.5 * runs.Last(r => r <= 7 * usual) / w.Rate;
        scope.Set(new Setup { Span = seconds, Source = input, Trigger = "single", Pretrigger = 50 });
        if (!scope.Command("trigger", [], new Dictionary<string, string> { ["kind"] = "dropout" }) ||
            !scope.Command("dropout", [], new Dictionary<string, string>
            {
                ["stuck"] = high ? "high" : "low", ["time"] = Units.Si(time, "s", 3),
                ["level"] = level.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "V",
            }))
            return (null, " ( this instrument has no dropout trigger: recorded as it runs )");
        var side = high ? "high" : "low";
        try
        {
            scope.Waiting = $"armed: {input} stuck {side} for {Units.Si(time, "s", 2)}: move the harness and the connector now";
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var caught = scope.Deep(one, two, seconds, wait);
            return (caught, $" around a dropout caught {Units.Fixed(watch.Elapsed.TotalSeconds, 0)}s after arming ( {input} stuck {side} longer than {Units.Si(time, "s", 2)} )");
        }
        catch (ScopeException e) when (e.Message.StartsWith("no trigger", StringComparison.Ordinal))
        {
            scope.Command("trigger", [], new Dictionary<string, string> { ["kind"] = "edge", ["mode"] = "auto" });
            return (null, $" ( waited {Units.Fixed(wait, 0)}s: {input} never stuck {side} longer than {Units.Si(time, "s", 2)}; " +
                          $"a fault that pulls it {(high ? "low" : "high")} needs stuck={(high ? "low" : "high")} )");
        }
        finally
        {
            scope.Waiting = null;
        }
    }

    // a battery at rest is waited on until the starter pulls it down; one already low is being cranked: recorded at once
    static string ArmForCrank(Scope scope, string input, double seconds, double wait)
    {
        scope.Set(new Setup { Span = 0.2 });
        var rest = Dsp.Quantiles(scope.Look()[input], 0.5)[0];
        if (rest < 11.8)
            return $" at once ( the voltage was {Units.Fixed(rest, 2)} V: cranking, or the battery is flat )";
        Facts.Keep("battery at rest", $"{Units.Fixed(rest, 2)} V", $"{input} before {Codes.Of("battery")} take");
        scope.Set(new Setup { Source = input, Edge = "fall", Level = rest - 1, Hysteresis = 0.2, Pretrigger = 20, Trigger = "single" });
        return $" from the crank ( at rest {Units.Fixed(rest, 2)} V before it )";
    }
}
