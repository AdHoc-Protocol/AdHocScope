// Catching words off the gap-free sample stream: waits on a quiet line, then takes everything from the first edge to the
// next long quiet. A line that does not pause comes in pieces, each continued where its reader says the last whole byte
// ended. Nothing is lost between two words, unlike between two captures. The same as the web page does it
// ( viewer/page/catch.ts ). Pure: samples in volts in, words out.

namespace AdHocScope;

/// <summary>Start: the sample of the first edge. Cut: longer than a word may be, or samples of it were lost. Joined: it
/// goes on where the piece before it ended.</summary>
internal sealed record Caught(float[] Volts, int Start, bool Cut, bool Joined);

/// <summary>Takes a word. Of a cut one it answers how many samples it has read: the rest begins the next piece.</summary>
internal delegate int TakeWord(Caught caught);

internal sealed class Catcher
{
    float idle;                 // the level of the quiet line
    int quietRun;
    enum State { Seek, Armed, Taking }
    State state = State.Seek;
    float peak;
    float holdLevel;            // the level the line holds, and for how long
    int held;
    readonly float[] ring;      // the quiet before the word
    int ringAt, ringCount;
    readonly float[] taken;
    int length, lead;
    bool joined;
    readonly float floor;
    readonly int quiet;
    readonly TakeWord word;

    /// <summary>floor: volts a signal has to leave the quiet level by; quiet: samples of quiet that end a word and must
    /// precede it; margin: samples of quiet kept before the word; max: the longest word, in samples.</summary>
    public Catcher(float floor, int quiet, int margin, int max, TakeWord word)
    {
        (this.floor, this.quiet, this.word) = (floor, Math.Max(1, quiet), word);
        ring = new float[Math.Max(1, margin)];
        taken = new float[Math.Max(max, this.quiet + ring.Length + 1)];
    }

    /// <summary>Samples were lost: what was being taken is not whole, and the line has to be quiet anew.</summary>
    public void Break()
    {
        if (state == State.Taking)
            Emit(true);
        Seek();
    }

    /// <summary>What is being taken as the listening ends.</summary>
    public void End()
    {
        if (state == State.Taking && length > lead)
            Emit(true);
        Seek();
    }

    void Seek()
    {
        state = State.Seek;
        quietRun = 0;
        ringCount = length = 0;
        joined = false;
    }

    public void Feed(ReadOnlySpan<float> samples)
    {
        foreach (var v in samples)
        {
            if (state == State.Taking)
                Taking(v);
            else if (state == State.Armed)
            {
                if (Math.Abs(v - idle) > floor)
                    Begin(v);
                else
                {
                    idle += (v - idle) / 64;
                    Remember(v);
                }
            }
            else
            {
                // a level that holds for a whole quiet time is the quiet line
                if (quietRun > 0 && Math.Abs(v - idle) <= floor)
                    idle += (v - idle) / Math.Min(++quietRun, 64);
                else
                {
                    idle = v;
                    quietRun = 1;
                    ringCount = 0;
                }
                Remember(v);
                taken[length++] = v;
                if (quietRun >= quiet)
                    state = State.Armed;
                else if (length == taken.Length) // never quiet: a line that does not pause
                {
                    lead = held = 0;
                    peak = 0;
                    idle = float.NaN; // told when the line holds a level
                    state = State.Taking;
                    Piece();
                }
            }
        }
    }

    void Remember(float v)
    {
        ring[ringAt] = v;
        ringAt = (ringAt + 1) % ring.Length;
        if (ringCount < ring.Length)
            ringCount++;
    }

    void Begin(float v)
    {
        var n = ring.Length;
        for (var i = 0; i < ringCount; i++)
            taken[i] = ring[(ringAt - ringCount + i + n) % n];
        length = lead = ringCount;
        state = State.Taking;
        quietRun = held = 0;
        peak = 0;
        Taking(v);
    }

    void Taking(float v)
    {
        taken[length++] = v;
        Remember(v); // the next word may come right after this one ends
        var away = Math.Abs(v - idle);
        if (away > peak)
            peak = away;
        // "quiet" is near the idle level as this word swings: a high bit may sit a little below a high line
        quietRun = away <= Math.Max(floor, peak * 0.4f) ? quietRun + 1 : 0;
        if (Math.Abs(v - holdLevel) <= floor && held > 0)
            held++;
        else
            (holdLevel, held) = (v, 1);
        // the line may hold a level other than its quiet one was ( its sender has just been switched on ): no byte holds
        // a level this long, so that is its quiet now
        if (quietRun >= quiet || held >= quiet)
        {
            if (quietRun < quiet)
                idle = holdLevel;
            Emit(false);
            joined = false;
            state = State.Armed;
        }
        else if (length == taken.Length)
            Piece();
    }

    // as much as a word may be has come and it goes on: what its reader has not read begins the next piece
    void Piece()
    {
        var read = Emit(true);
        if (read <= 0 || read > length)
        {
            Seek();
            return;
        }
        Array.Copy(taken, read, taken, 0, length - read);
        length -= read;
        lead = 0;
        joined = true;
    }

    // the quiet at the end stays: a last byte of ones is as high as the quiet line
    int Emit(bool cut) => word(new Caught(taken.AsSpan(0, length).ToArray(), lead, cut, joined));
}

/// <summary>Catches the words of a line whose speed nobody has set: the first traffic tells it, and is then cut into
/// words as any later one - nothing of it is lost for the measuring.</summary>
internal sealed class Listener
{
    const int QuietBits = 12;   // more than a byte of ones with its parity and stop: only a pause is this long
    const int LeadBits = 2;
    const int MeasureEdges = 24;

    /// <summary>0: not measured yet.</summary>
    public double Baud { get; private set; }
    Catcher? catcher;
    readonly float[] held;      // the line since a little before its first edge
    readonly int before;        // how much of the quiet is kept ahead of it
    int length, edges, first, last;
    float level;
    readonly float floor;
    readonly double rate;
    readonly Func<float[], double> measure;
    readonly TakeWord word;

    /// <summary>baud: 0 if unknown; measure: the speed the samples speak, 0 - they do not say.</summary>
    public Listener(float floor, double rate, double baud, Func<float[], double> measure, TakeWord word)
    {
        (this.floor, this.rate, this.measure, this.word) = (floor, rate, measure, word);
        before = Math.Max(1, (int)Math.Ceiling(rate * 0.05));
        held = new float[baud > 0 ? 1 : (int)Math.Ceiling(rate * 1.1) + 2 * before];
        if (baud > 0)
            Tune(baud);
    }

    /// <summary>Takes the speed: the words from here on are cut by its pause.</summary>
    public void Tune(double baud)
    {
        if (catcher != null && Math.Abs(baud / Baud - 1) < 0.1)
            return;
        Baud = baud;
        var bit = rate / baud;
        // a tenth of a second, or what two dozen bytes take on a slow line: so often a line that does not pause is told
        var piece = Math.Max((int)Math.Round(rate / 10), (int)Math.Round(240 * bit));
        catcher = new Catcher(floor, (int)Math.Round(QuietBits * bit), (int)Math.Round(LeadBits * bit), piece, word);
    }

    public void Break()
    {
        catcher?.Break();
        length = edges = 0;
    }

    public void End()
    {
        if (catcher != null)
            catcher.End();
        else if (edges > 0 && measure(held.AsSpan(0, length).ToArray()) is > 0 and var baud)
        {
            Tune(baud);
            catcher!.Feed(held.AsSpan(0, length));
            catcher.End();
        }
    }

    public void Feed(ReadOnlySpan<float> samples)
    {
        if (catcher != null)
        {
            catcher.Feed(samples);
            return;
        }
        for (var i = 0; i < samples.Length; i++)
        {
            var v = samples[i];
            if (length == 0)
                level = v;
            held[length++] = v;
            if (Math.Abs(v - level) > floor)
            {
                level = v;
                if (edges++ == 0)
                    first = length;
                last = length;
            }
            if (edges == 0)
            {
                if (length >= 2 * before)
                {
                    Array.Copy(held, length - before, held, 0, before);
                    length = before;
                }
                continue;
            }
            // enough edges, or the traffic ended, or a second of it has passed
            if (edges < MeasureEdges && length - last < before && length - first < rate)
                continue;
            var traffic = held.AsSpan(0, length).ToArray();
            var baud = measure(traffic);
            length = edges = 0;
            if (baud <= 0)
                continue; // a glitch
            Tune(baud);
            catcher!.Feed(traffic);
            catcher!.Feed(samples[(i + 1)..]);
            return;
        }
    }
}
