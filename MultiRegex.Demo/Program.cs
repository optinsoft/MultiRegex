using System.Diagnostics;
using System.Text.RegularExpressions;
using MultiRegex;

const int LineCount = 2000;

Console.WriteLine($"CPU threads: {Environment.ProcessorCount}");
Console.WriteLine("\n1. Which of N patterns match a line? (lines/second, more is better)\n");
Console.WriteLine($"{"N",6} {"Regex",12} {"Compiled",12} {"MultiRegex",12} {"speed-up*",10} {"build: compiled / multi, ms",28}");

foreach (int n in new[] { 1, 10, 100, 1000, 5000 })
{
    string[] patterns = Enumerable.Range(0, n).Select(Pattern).ToArray();
    string[] lines = Lines(n);

    var interpreted = Build(patterns, RegexOptions.CultureInvariant);
    Regex[]? compiled = null;
    double compiledMs = 0;
    if (n <= 1000) // compiling thousands of Regex to IL takes too long
        compiledMs = Time(() =>
        {
            compiled = Build(patterns, RegexOptions.CultureInvariant | RegexOptions.Compiled);
            foreach (var r in compiled) r.IsMatch(""); // include JIT time
        });

    MultiRegexSet? set = null;
    double multiMs = Time(() => set = new MultiRegexSet(patterns));
    using var multi = set!;

    // A benchmark is meaningless if the answers differ.
    foreach (var line in lines.Take(200))
        if (!Loop(interpreted, line).SequenceEqual(multi.Match(line)))
            throw new Exception($"Results differ for: {line}");

    double slow = Throughput(lines, l => Loop(interpreted, l));
    double fast = compiled is null ? 0 : Throughput(lines, l => Loop(compiled, l));
    double multiRate = Throughput(lines, l => multi.Match(l));
    string build = $"{(compiled is null ? "-" : compiledMs.ToString("F0"))} / {multiMs:F0}";

    Console.WriteLine($"{n,6} {slow,12:N0} {(compiled is null ? "-" : fast.ToString("N0")),12} " +
                      $"{multiRate,12:N0} {multiRate / Math.Max(slow, fast),9:F1}x {build,28}");
}
Console.WriteLine("* MultiRegex compared with the best Regex variant");

Console.WriteLine("\n2. One shared instance, many threads (N = 1000, lines/second)\n");
{
    using var multi = new MultiRegexSet(Enumerable.Range(0, 1000).Select(Pattern));
    string[] lines = Lines(1000);
    double one = Throughput(lines, l => multi.Match(l));
    var watch = Stopwatch.StartNew();
    long done = 0;
    Parallel.For(0, Environment.ProcessorCount, _ =>
    {
        while (watch.ElapsedMilliseconds < 1000)
        {
            foreach (var line in lines) multi.Match(line);
            Interlocked.Add(ref done, lines.Length);
        }
    });
    double many = done / watch.Elapsed.TotalSeconds;
    Console.WriteLine($"1 thread: {one:N0}   all threads: {many:N0}   ({many / one:F1}x)");

    var sets = Enumerable.Range(0, Environment.ProcessorCount)
    .Select(_ => new MultiRegexSet(Enumerable.Range(0, 1000).Select(Pattern)))
    .ToArray();

    long total = 0;
    var timer = Stopwatch.StartNew();
    Parallel.For(0, sets.Length, t =>
    {
        while (timer.ElapsedMilliseconds < 1000)
        {
            foreach (var line in lines) sets[t].Match(line);
            Interlocked.Add(ref total, lines.Length);
        }
    });
    double separate = total / timer.Elapsed.TotalSeconds;
    Console.WriteLine($"separate instances: {separate:N0}   ({separate / one:F1}x)");

    foreach (var s in sets) s.Dispose();
}

Console.WriteLine("\n3. Catastrophic backtracking: ^(a+)+$\n");
{
    using var multi = new MultiRegexSet(["^(a+)+$"]);
    var regex = new Regex("^(a+)+$", RegexOptions.None, TimeSpan.FromSeconds(2));
    foreach (int length in new[] { 20, 24, 28, 100_000 })
    {
        string text = new string('a', length) + "!";
        string result;
        try { result = $"{Time(() => regex.IsMatch(text)):F1} ms"; }
        catch (RegexMatchTimeoutException) { result = "timeout (> 2 s)"; }
        Console.WriteLine($"length {length,7}: Regex {result,-18} MultiRegex {Time(() => multi.Match(text)):F3} ms");
    }
}

static string Pattern(int i) => (i % 4) switch
{
    0 => $@"user{i}\s+failed",
    1 => $@"error {i}: \w+ timeout",
    2 => $@"GET /api/v{i}/\d+",
    _ => $@"order-{i}-[A-Z]{{3}}",
};

// Log-like lines; about one in ten matches a pattern.
static string[] Lines(int n)
{
    var random = new Random(42);
    return Enumerable.Range(0, LineCount).Select(_ =>
    {
        int i = random.Next(n);
        string hit = random.Next(10) != 0 ? "nothing special here" : (i % 4) switch
        {
            0 => $"user{i}  failed",
            1 => $"error {i}: db timeout",
            2 => $"GET /api/v{i}/123",
            _ => $"order-{i}-ABC",
        };
        return $"2026-12-25 12:00:00 INFO host{random.Next(100)} request processed: {hit}; " +
               $"duration={random.Next(1000)}ms status=200";
    }).ToArray();
}

static Regex[] Build(string[] patterns, RegexOptions options) =>
    patterns.Select(p => new Regex(p, options)).ToArray();

static List<int> Loop(Regex[] regexes, string line)
{
    var result = new List<int>();
    for (int i = 0; i < regexes.Length; i++)
        if (regexes[i].IsMatch(line)) result.Add(i);
    return result;
}

static double Time(Action action)
{
    var watch = Stopwatch.StartNew();
    action();
    return watch.Elapsed.TotalMilliseconds;
}

static double Throughput(string[] lines, Action<string> action)
{
    foreach (var line in lines.Take(100)) action(line); // warm-up
    var watch = Stopwatch.StartNew();
    long count = 0;
    while (watch.ElapsedMilliseconds < 1000)
    {
        action(lines[count % lines.Length]);
        count++;
    }
    return count / watch.Elapsed.TotalSeconds;
}
