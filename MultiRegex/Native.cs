using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MultiRegex;

internal static unsafe class Native
{
    private const string Lib = "hs";

    static Native() => NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, Resolve);

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != Lib) return IntPtr.Zero;
        string[] candidates =
            OperatingSystem.IsWindows() ? ["libhs.dll", "hs.dll"] :
            OperatingSystem.IsMacOS() ? ["libhs.5.dylib", "libhs.dylib",
                "/opt/homebrew/lib/libhs.5.dylib", "/usr/local/lib/libhs.5.dylib"] :
            ["libhs.so.5", "libhs.so"];
        // Files copied by a project reference are not listed in deps.json, so probe them explicitly.
        var os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        var rid = $"{os}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}";
        var folder = Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native");
        foreach (var candidate in candidates)
        {
            var local = Path.Combine(folder, candidate);
            if (File.Exists(local))
                return NativeLibrary.Load(local); // reports why an existing file cannot be loaded
        }

        foreach (var candidate in candidates)
            if (NativeLibrary.TryLoad(candidate, assembly, path, out var handle))
                return handle;
        throw new DllNotFoundException($"Vectorscan not found. Tried: {string.Join(", ", candidates)}");
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CompileError
    {
        public IntPtr Message;
        public int Expression;
    }

    [DllImport(Lib)] internal static extern int hs_compile_multi(IntPtr[] expressions, uint[] flags,
        uint[] ids, uint count, uint mode, IntPtr platform, out IntPtr db, out CompileError* error);
    [DllImport(Lib)] internal static extern int hs_alloc_scratch(DatabaseHandle db, ref IntPtr scratch);
    [DllImport(Lib)] internal static extern int hs_scan(IntPtr db, byte* data, uint length,
        uint flags, IntPtr scratch,
        delegate* unmanaged<uint, ulong, ulong, uint, IntPtr, int> onMatch, IntPtr context);
    [DllImport(Lib)] internal static extern int hs_free_database(IntPtr db);
    [DllImport(Lib)] internal static extern int hs_free_scratch(IntPtr scratch);
    [DllImport(Lib)] internal static extern int hs_free_compile_error(CompileError* error);
}

internal sealed class DatabaseHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public DatabaseHandle(IntPtr handle) : base(true) => SetHandle(handle);
    protected override bool ReleaseHandle() => Native.hs_free_database(handle) == 0;
}

// A scratch holds one reference to the database for its whole life, so scans don't have
// to update the shared reference counter.
internal sealed class ScratchHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    private readonly DatabaseHandle _database;

    public ScratchHandle(IntPtr handle, DatabaseHandle database) : base(true)
    {
        _database = database;
        bool added = false;
        database.DangerousAddRef(ref added);
        Database = database.DangerousGetHandle();
        SetHandle(handle);
    }

    public IntPtr Database { get; }

    protected override bool ReleaseHandle()
    {
        bool ok = Native.hs_free_scratch(handle) == 0;
        _database.DangerousRelease();
        return ok;
    }
}
