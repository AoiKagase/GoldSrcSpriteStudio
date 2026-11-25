namespace SpriteStudio.Core;

public sealed class AnimationClock
{
    private readonly double[] durations;
    private readonly Func<double> time;
    private readonly double totalDuration;
    private double offset;
    private int frameIndex;
    private double anchor;
    private double speed = 1;
    private bool playing;
    private bool ended;

    public AnimationClock(IReadOnlyList<double> durations, Func<double>? timeSource = null)
    {
        ArgumentNullException.ThrowIfNull(durations);
        if (durations.Count == 0 || durations.Any(d => !double.IsFinite(d) || d <= 0))
            throw new ArgumentException("At least one finite positive frame duration is required.", nameof(durations));
        this.durations = durations.ToArray();
        double total = 0;
        for (var i = 0; i < durations.Count; i++)
        {
            total += durations[i];
            if (!double.IsFinite(total)) throw new ArgumentException("Animation duration overflow.", nameof(durations));
        }
        totalDuration = total;
        time = timeSource ?? (() => (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency);
    }
    public bool IsPlaying { get { Sample(); return playing; } }
    public bool Loop { get; set; } = true;
    public double Speed
    {
        get => speed;
        set
        {
            if (!double.IsFinite(value) || value is < .05 or > 32) throw new ArgumentOutOfRangeException(nameof(value));
            Sample(); speed = value;
        }
    }
    public int FrameIndex
    {
        get
        {
            Sample(); return frameIndex;
        }
    }
    public void Play()
    {
        if (playing) return;
        if (ended) { frameIndex = 0; offset = 0; ended = false; }
        anchor = time(); playing = true;
    }
    public void Pause() { Sample(); playing = false; }
    public void Seek(int index)
    {
        if ((uint)index >= (uint)durations.Length) throw new ArgumentOutOfRangeException(nameof(index));
        frameIndex = index; offset = 0; ended = false; anchor = time();
    }
    private void Sample()
    {
        if (!playing) return;
        var now = time();
        var elapsed = offset + Math.Max(0, now - anchor) * speed;
        anchor = now;
        if (Loop && elapsed >= totalDuration) elapsed %= totalDuration;
        while (elapsed >= durations[frameIndex])
        {
            elapsed -= durations[frameIndex];
            if (frameIndex < durations.Length - 1) frameIndex++;
            else if (Loop) frameIndex = 0;
            else { offset = durations[frameIndex]; ended = true; playing = false; return; }
        }
        offset = elapsed;
    }
}
