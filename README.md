# MultiRegex

A thread-safe .NET library for matching a string against a set of regular expressions in a single pass, powered by [Vectorscan](https://github.com/VectorCamp/vectorscan) — the portable fork of Intel's [Hyperscan](https://github.com/intel/hyperscan).

```csharp
using MultiRegex;

using var set = new MultiRegexSet(["foo\\d+", "bar"]);
IReadOnlyList<int> ids = set.Match("foo42");   // [0]
```

## Features

- **Multi-pattern matching** — all patterns are compiled into one database and scanned in a single pass, which makes it a good fit for hundreds or thousands of expressions.
- **Thread-safe** — `Match` may be called concurrently from multiple threads; each call rents its own scratch space from a pool. `Dispose` is safe to call while scans are running.
- **UTF-8** — .NET strings are encoded to UTF-8 before scanning.
- **Targets** — `net8.0`, `net9.0`, `net10.0`.
- **No external NuGet dependencies** — the managed part is pure BCL.
- **Native libraries bundled** — prebuilt `libhs` binaries for Windows, Linux and macOS ship inside the NuGet package; nothing needs to be installed on the target machine.

## API

All public types live in the `MultiRegex` namespace.

```csharp
using MultiRegex;
```

| Member | Description |
|---|---|
| `MultiRegexSet(IEnumerable<string> patterns, MultiRegexOptions options = None)` | Compiles the patterns. A pattern's id is its index in the sequence. |
| `IReadOnlyList<int> Match(string text)` | Returns the sorted indexes of the patterns that match the text. Each matching pattern is reported once. |
| `int Count` | Number of patterns in the set. |
| `Dispose()` | Releases native resources. Scans already in progress are allowed to finish. |

Options (`MultiRegexOptions`, applied to every pattern in the set):

- `IgnoreCase` — case-insensitive matching
- `DotAll` — `.` also matches a new line
- `Multiline` — `^` and `$` match at line boundaries
- `Prefilter` — approximate matching for constructs Vectorscan does not support; matches may include false positives and should be confirmed with another regex engine

Compilation errors throw `MultiRegexCompileException` (derived from `ArgumentException`) with the index of the failing pattern.

### Supported syntax

Vectorscan accepts a large subset of PCRE, but **not** backreferences or lookaround assertions. Such patterns fail to compile unless the `Prefilter` option is used.

## Demo

`MultiRegex.Demo` is a console application that compares `MultiRegexSet` with a loop over .NET `Regex`:

```
dotnet run -c Release --project MultiRegex.Demo
```

It covers a growing number of patterns (1 to 5000), one instance shared by many threads, and catastrophic backtracking on `^(a+)+$`.

Sample results (16 logical processors, Release build, no debugger attached), in lines per second:

| Patterns | `Regex` | `Regex` (Compiled) | `MultiRegexSet` |
|---:|---:|---:|---:|
| 1 | 10,409,494 | 12,014,374 | 3,340,770 |
| 10 | 2,130,390 | 1,925,273 | 3,610,160 |
| 100 | 208,160 | 133,275 | 3,223,689 |
| 1000 | 17,052 | 7,399 | 2,848,844 |
| 5000 | 2,982 | — | 2,791,912 |

For a handful of patterns plain `Regex` can be as fast or much faster; the advantage grows with the number of patterns. The results depend on the hardware, the patterns and the input.

## Native libraries

The package ships prebuilt binaries under `runtimes/<rid>/native/`:

| RID | File |
|---|---|
| `win-x64` | `libhs.dll` |
| `linux-x64` | `libhs.so.5` |
| `linux-arm64` | `libhs.so.5` |
| `osx-arm64` | `libhs.5.dylib` |

The loader probes `runtimes/<rid>/native/` next to the application first (which makes project-reference usage work even without `deps.json` entries), then falls back to the default `NativeLibrary` resolution, including Homebrew locations on macOS.

Runtime requirements:

- **Windows x64** — UCRT (built into Windows 10+); MinGW runtime libraries are statically linked into the DLL.
- **Linux** — glibc and `libstdc++` (normally present on any distribution). The binaries were built on Ubuntu 22.04 and require a glibc of the same age or newer. A separate build is needed for musl (Alpine).
- **macOS** — nothing beyond the OS itself.

On x64 the library uses a fat runtime: SSE4.2 is required at minimum, and the best code path is selected at startup. On ARM64 NEON is used.

## Building the native libraries

The Vectorscan sources are included as a git submodule. Clone with:

```
git clone --recurse-submodules https://github.com/optinsoft/MultiRegex
```

Prerequisites: CMake, Ninja, Boost, Ragel, Python 3, pkg-config and a C/C++ compiler.

```
cmake -S vectorscan -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=ON
cmake --build build --target hs_shared
```

Platform-specific notes (static linking of the MinGW runtime on Windows, `CMAKE_OSX_DEPLOYMENT_TARGET` on macOS, memory limits in Docker, etc.) are collected in [BUILD.md](BUILD.md).

Copy the resulting library into the matching `native/<rid>/` folder before packing:

- Windows (MSYS2 UCRT64): `build/bin/libhs.dll` → `native/win-x64/`
- Linux x64: `build/lib/libhs.so.5` → `native/linux-x64/`
- Linux ARM64: `build/lib/libhs.so.5` → `native/linux-arm64/`
- macOS ARM64: `build/lib/libhs.5.dylib` → `native/osx-arm64/`

## Building and testing the .NET package

```
dotnet test
dotnet pack MultiRegex -c Release
```

`dotnet pack` picks up everything under `native/<rid>/` and embeds it as `runtimes/<rid>/native/` in the NuGet package.

## License

MultiRegex is distributed under the [GPL-2.0](LICENSE). The bundled Vectorscan library is BSD-licensed by its authors; see the license files in the `vectorscan/` submodule.