using MultiRegex;
using Xunit;
using Set = MultiRegex.MultiRegexSet;

namespace MultiRegexTests;

public class MultiRegexSetTests
{
    [Fact]
    public void ReturnsAllMatchingPatternsSorted()
    {
        using var set = new Set(["world\\d+", "nothing", "error: \\w+ timeout"]);
        Assert.Equal(new[] { 0, 2 }, set.Match("error: db timeout, world42"));
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void ReportsEachPatternOnce()
    {
        using var set = new Set(["ab"]);
        Assert.Equal(new[] { 0 }, set.Match("ababab"));
    }

    [Theory]
    [InlineData("^$", 1)]
    [InlineData("x", 0)]
    public void HandlesEmptyText(string pattern, int expectedMatches)
    {
        using var set = new Set([pattern]);
        Assert.Equal(expectedMatches, set.Match("").Count);
    }

    [Fact]
    public void SupportsUnicode()
    {
        using var set = new Set(["привет", "^.$"]);
        Assert.Equal(new[] { 0 }, set.Match("ну привет"));
        Assert.Equal(new[] { 1 }, set.Match("ж"));
    }

    [Fact]
    public void AppliesOptions()
    {
        using var strict = new Set(["abc"]);
        using var relaxed = new Set(["abc"], MultiRegexOptions.IgnoreCase);
        Assert.Empty(strict.Match("ABC"));
        Assert.Single(relaxed.Match("ABC"));
    }

    [Fact]
    public void ReportsInvalidPattern()
    {
        var error = Assert.Throws<MultiRegexCompileException>(() => new Set(["ok", "("]));
        Assert.Equal(1, error.PatternIndex);
    }

    [Fact]
    public void RejectsBadArguments()
    {
        Assert.Throws<ArgumentException>(() => new Set([]));
        Assert.Throws<ArgumentException>(() => new Set(["a\0b"]));
        using var set = new Set(["a"]);
        Assert.Throws<ArgumentNullException>(() => set.Match(null!));
    }

    [Fact]
    public void ThrowsAfterDispose()
    {
        var set = new Set(["a"]);
        set.Dispose();
        set.Dispose();
        Assert.Throws<ObjectDisposedException>(() => set.Match("a"));
    }

    [Fact]
    public void IsThreadSafe()
    {
        using var set = new Set(Enumerable.Range(0, 100).Select(i => $"id={i};"));
        Parallel.For(0, 20_000, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
            Assert.Equal(new[] { i % 100 }, set.Match($"id={i % 100};")));
    }

    [Fact]
    public async Task DisposeDuringMatchingIsSafe()
    {
        for (int round = 0; round < 50; round++)
        {
            var set = new Set(["a+b"]);
            var workers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            {
                try
                {
                    while (true) Assert.Single(set.Match("aaab"));
                }
                catch (ObjectDisposedException) { }
            })).ToArray();

            await Task.Delay(1);
            set.Dispose();
            await Task.WhenAll(workers);
        }
    }
}
