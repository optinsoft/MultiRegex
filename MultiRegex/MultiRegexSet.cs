using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace MultiRegex;

/// <summary>
/// A compiled set of regular expressions. <see cref="Match"/> may be called concurrently.
/// </summary>
public sealed unsafe class MultiRegexSet : IDisposable
{
    private const uint SingleMatch = 8, AllowEmpty = 16, Utf8 = 32, BlockMode = 1;

    // Collects the ids of the scan running on this thread: no GCHandle or list per call.
    [ThreadStatic] private static List<int>? t_matches;

    private readonly DatabaseHandle _database;
    // A scratch space serves one scan at a time, so each concurrent scan rents its own.
    // Each thread has its own slot, so scans don't write to memory shared with other threads.
    // The bag is only used when two threads map to the same slot.
    private const int SlotCount = 256, Stride = 16; // the stride avoids false sharing
    private readonly ScratchHandle?[] _slots = new ScratchHandle?[(SlotCount + 1) * Stride];
    private readonly ConcurrentBag<ScratchHandle> _overflow = new();

    private static int Slot => ((Environment.CurrentManagedThreadId & (SlotCount - 1)) + 1) * Stride;
    private volatile bool _disposed;

    /// <summary>Compiles the patterns. A pattern's id is its index in the sequence.</summary>
    public MultiRegexSet(IEnumerable<string> patterns, MultiRegexOptions options = MultiRegexOptions.None)
    {
        ArgumentNullException.ThrowIfNull(patterns);
        var list = patterns.ToArray();
        if (list.Length == 0)
            throw new ArgumentException("At least one pattern is required.", nameof(patterns));
        if (list.Any(p => p is null || p.Contains('\0')))
            throw new ArgumentException("Patterns must not be null or contain '\\0'.", nameof(patterns));

        Count = list.Length;
        _database = Compile(list, (uint)options | SingleMatch | AllowEmpty | Utf8);
        try
        {
            _overflow.Add(CreateScratch()); // fail early
        }
        catch
        {
            _database.Dispose();
            throw;
        }
    }

    /// <summary>Number of patterns in the set.</summary>
    public int Count { get; }

    /// <summary>Returns the sorted indexes of the patterns that match the text.</summary>
    public IReadOnlyList<int> Match(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetByteCount(text) + 1);
        ScratchHandle? scratch = null;
        var matches = t_matches ??= new List<int>();
        matches.Clear();
        try
        {
            int length = Encoding.UTF8.GetBytes(text, buffer);
            scratch = Interlocked.Exchange(ref _slots[Slot], null);
            if (scratch is null && !_overflow.TryTake(out scratch))
                scratch = CreateScratch();

            fixed (byte* data = buffer)
            {
                int code = Native.hs_scan(scratch.Database, data, (uint)length, 0,
                    scratch.DangerousGetHandle(),
                    &OnMatch, IntPtr.Zero);
                if (code != 0)
                    throw new InvalidOperationException($"hs_scan failed with code {code}.");
            }
            GC.KeepAlive(this);
            if (matches.Count == 0)
                return Array.Empty<int>(); // no allocation
            var result = matches.ToArray();
            Array.Sort(result);
            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            if (scratch is not null)
            {
                if (Interlocked.CompareExchange(ref _slots[Slot], scratch, null) is not null)
                    _overflow.Add(scratch);
                if (_disposed) DrainScratches(); // Dispose ran while we were scanning
            }
        }
    }

    /// <summary>Releases native resources. Scans already running are allowed to finish.</summary>
    public void Dispose()
    {
        _disposed = true;
        Interlocked.MemoryBarrier();
        DrainScratches();
        _database.Dispose(); // freed once every rented scratch is released
    }

    private void DrainScratches()
    {
        for (int i = 0; i < _slots.Length; i++)
            Interlocked.Exchange(ref _slots[i], null)?.Dispose();
        while (_overflow.TryTake(out var scratch))
            scratch.Dispose();
    }

    private ScratchHandle CreateScratch()
    {
        IntPtr scratch = IntPtr.Zero;
        int code = Native.hs_alloc_scratch(_database, ref scratch);
        if (code != 0)
            throw new InvalidOperationException($"hs_alloc_scratch failed with code {code}.");
        return new ScratchHandle(scratch, _database);
    }

    private static DatabaseHandle Compile(string[] patterns, uint flags)
    {
        var expressions = new IntPtr[patterns.Length];
        try
        {
            var allFlags = new uint[patterns.Length];
            var ids = new uint[patterns.Length];
            for (int i = 0; i < patterns.Length; i++)
            {
                expressions[i] = Marshal.StringToCoTaskMemUTF8(patterns[i]);
                allFlags[i] = flags;
                ids[i] = (uint)i;
            }

            if (Native.hs_compile_multi(expressions, allFlags, ids, (uint)patterns.Length,
                    BlockMode, IntPtr.Zero, out var db, out var error) == 0)
                return new DatabaseHandle(db);

            if (error is null)
                throw new MultiRegexCompileException("Compilation failed.", -1);
            try
            {
                throw new MultiRegexCompileException(
                    $"Pattern {error->Expression}: {Marshal.PtrToStringUTF8(error->Message)}",
                    error->Expression);
            }
            finally
            {
                Native.hs_free_compile_error(error);
            }
        }
        finally
        {
            foreach (var expression in expressions)
                Marshal.FreeCoTaskMem(expression);
        }
    }

    [UnmanagedCallersOnly]
    private static int OnMatch(uint id, ulong from, ulong to, uint flags, IntPtr context)
    {
        t_matches!.Add((int)id); // hs_scan calls back on the scanning thread
        return 0;
    }
}