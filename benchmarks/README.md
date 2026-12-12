# Tint benchmarks

BenchmarkDotNet harness. `[MemoryDiagnoser]` is the allocation authority: the per-line tokenizer
path must report zero allocated bytes once warm (beyond the `StateStack` nodes of `begin` rules;
the line text goes through a reused buffer since GregsEx 0.6.0, for compiled patterns too since
GregsEx 0.7.0, design section 5.6).

```bash
dotnet run -c Release --project benchmarks/Tint.Benchmarks                      # pick from a list
dotnet run -c Release --project benchmarks/Tint.Benchmarks -- --filter '*BigFile*'
```

Results land in `BenchmarkDotNet.Artifacts/` (ignored by git); pass `--artifacts <dir>` to put them
elsewhere. Paste the summary table into the pull request of any change that touches a hot path. CI
does not run benchmarks.

| Class | Filter | What it measures |
|---|---|---|
| `TokenizeLineBenchmarks` | `'*TokenizeLine*'` | `sample.cs` and `medium.cs` line by line, C# + Dark+, `Token` and `EncodedToken` paths. The hot-path regression check. |
| `BigFileBenchmarks` | `'BigFileBenchmarks*'` | TextMateSharp's `bigfile.cs` (133,439 lines, 5.8 MB), once warm, `tokenizeLine2` paths: Tint with the bundled grammar, the kernel-compiled grammar and the loader, TextMateSharp 2.0.4, TextMateLib 0.2.1. The file is downloaded into `samples/.cache/` (git-ignored) on first run. |
| `DocsHeavyBenchmarks` | `'*DocsHeavy*'` | 40 fenced blocks per language (`samples/docs/*.md`: csharp, typescript, javascript, html, json, yaml, bash, markdown), each from the initial state: Tint (bundled grammars, loader; kernel-compiled grammar for csharp only) vs TextMateSharp. |
| `RenderBenchmarks` | `'*Render*'` | `Highlighter.ToHtml` (one theme, light + dark, to a `TextWriter`) and `ToAnsi` on `medium.cs`, against tokenization alone. |
| `FirstUseBenchmarks`, `FirstUseColdBenchmarks` | `'*FirstUse*'` | Registry creation, C# grammar and Dark+ loading, first line tokenized: Tint (loader, bundled, kernel-compiled), TextMateSharp, TextMateLib, in a warm process; and the Tint rows in a fresh process per measurement (`RunStrategy.ColdStart`, 10 launches), which includes the JIT of the kernels the line reaches. |
| `EditorFilesBenchmarks` | `'*EditorFiles*'` | The ten files of Passenger's highlighting benchmark (`samples/passenger`, each repeated to about 10,000 lines as Passenger does), line by line with the grammar files Passenger ships (VS Code's, through `GrammarLoader`) and from the bundle, once warm, against TextMateSharp 2.0.4 reading the same grammar files. |
| `EditorFilesColdBenchmarks` | `'*EditorFilesCold*'` | The same files, ten passes in a fresh process (one pass per iteration, three launches): the time an editor sees while the runtime is still compiling Tint and GregsEx, which is what Passenger's harness measures. Runs out of process through `ColdStartConfig`, so without `--inProcess`. |

MB/s is 10^6 bytes of UTF-8 source per second. TextMateLib benchmarks are skipped with a message
when its native library does not load (it ships win-x64, linux-x64, osx-x64 and osx-arm64 only).

What each row tokenizes:

- **Tint, bundled**: `TintGrammars.CSharp` from `Tint.Grammars` (generated from the synced VS Code
  grammar, patterns parsed on first use and interpreted). This is what `Tint.Grammars` users get.
- **Tint, kernel-compiled**: `CSharpKernelsGrammar`, the same VS Code grammar generated in this
  project with `<TintGrammar ... Kernels="true" />`: 327 of the 338 pattern-table entries run
  ahead-of-time GregsEx kernels (293 with GregsEx 0.5.1, before kernels covered subexpression
  calls), the rest stay interpreted. It is what a project that imports a grammar with
  `Kernels="true"` gets.
- **Tint, loader**: `GrammarLoader` on `grammars/csharp/syntaxes/csharp.tmLanguage.json`.
- **TextMateLib 0.2.1** (native Oniguruma) reads the same synced VS Code grammar file.
- **TextMateSharp 2.0.4** (Onigwrap) uses the C# grammar bundled in TextMateSharp.Grammars, which is
  older, so token counts differ slightly.

Every library uses Dark+ (TextMateLib gets it with its `include` chain flattened, since it does not
resolve includes) and its encoded binary-token path, `tokenizeLine2` or the equivalent:
`Tokenizer.TokenizeLineEncoded` for Tint, `TokenizeLine2` for TextMateSharp and TextMateLib.

Kernels cost build time: with `Kernels="true"` the benchmark project's `Csc` step takes 3.8 s instead
of 0.9 s (warm compiler server, M4 Pro), and the generated C# grammar grows from 0.45 MB to 5.8 MB of
source (docs/generator.md).

## GregsEx 0.6.0 and the line buffer

GregsEx 0.6.0 walks a scanner's starts once for all its patterns instead of searching each pattern in turn, so no
interpreted pattern runs past the winning start ([gregsex#42](https://github.com/sebastienros/gregsex/pull/42), design
section 5.4); alternations also jump to the first branch that can start at a position
([gregsex#38](https://github.com/sebastienros/gregsex/pull/38)) and the failure memo covers more patterns
([gregsex#39](https://github.com/sebastienros/gregsex/pull/39)). Searching a span then costs what searching a
string-backed line with the scanner's per-string cache does, so the tokenizer copies each line into a reused `char[]`
instead of allocating `line + "\n"` (design section 5.6). GregsEx 0.6.0 searched compiled patterns whole, so the
fourth build below kept a string of the line for scanners holding one; GregsEx 0.7.0 made that unnecessary
([next section](#gregsex-070-compiled-patterns-in-the-walk)) and Tint no longer does it. Four builds, once warm:

- **0.5.8 (`main`)**: before the change.
- **0.6.0, string lines**: `main` with GregsEx 0.6.0 and nothing else: the GregsEx change alone.
- **0.6.0, span lines only**: every scanner searching a span over the line buffer.
- **0.6.0, string for compiled**: interpreted scanners search the span, scanners holding a compiled pattern a string
  of the line (not what ships: see the next section).

Intel Xeon 2.1 GHz cloud VM (4 cores), Ubuntu 24.04.5, .NET 10.0.14 (SDK 10.0.403), X64 RyuJIT x86-64-v4,
BenchmarkDotNet 0.15.8, 1 launch, 5 warmups, 15 iterations, 2026-11-10, one build at a time with nothing else
running, in the order string, span, `main`, span, string, this PR, this PR; the 0.6.0 columns are the mean of their
two runs, which differ by up to 10% (the VM's run-to-run noise). `bigfile.cs` and `TokenizeLineBenchmarks` use the C#
grammar (bundled, loader, kernel-compiled, tier 2 with N = 256), the editor files the loader
(`EditorFilesBenchmarks.Tint`), the docs mix the bundled grammars (`DocsHeavyBenchmarks.Tint`). Allocations are exact.

| Workload | 0.5.8 (`main`) | 0.6.0, string lines | 0.6.0, span lines only | **0.6.0, string for compiled** | Speedup | Allocated, `main` | Allocated, 0.6.0 |
|---|---:|---:|---:|---:|---:|---:|---:|
| `bigfile.cs`, bundled | 1.57 s | 560.8 ms | 561.8 ms | **546.7 ms** | 2.87× | 32.6 MB | 18.3 MB (-44%) |
| `bigfile.cs`, loader | 1.55 s | 539.6 ms | 551.8 ms | **550.4 ms** | 2.82× | 32.6 MB | 18.3 MB (-44%) |
| `bigfile.cs`, kernel-compiled | 2.20 s | 1.44 s | 2.02 s | **1.44 s** | 1.52× | 32.6 MB | 32.6 MB (+0%) |
| `bigfile.cs`, tier 2 | 2.17 s | 1.45 s | 2.07 s | **1.47 s** | 1.48× | 32.6 MB | 32.6 MB (+0%) |
| `medium.cs`, `Token` | 14.8 ms | 4.69 ms | 4.84 ms | **4.78 ms** | 3.09× | 280.2 KB | 186.7 KB (-33%) |
| `medium.cs`, encoded | 14.1 ms | 4.66 ms | 4.81 ms | **4.63 ms** | 3.04× | 280.2 KB | 186.7 KB (-33%) |
| `sample.cs`, `Token` | 84 µs | 32 µs | 31 µs | **31 µs** | 2.69× | 2.4 KB | 1.3 KB (-45%) |
| `sample.cs`, encoded | 85 µs | 32 µs | 30 µs | **31 µs** | 2.73× | 2.4 KB | 1.3 KB (-45%) |
| Editor `xml.props` | 19.6 ms | 15.6 ms | 14.1 ms | **14.8 ms** | 1.33× | 2.9 MB | 1.3 MB (-57%) |
| Editor `json.json` | 14.1 ms | 10.2 ms | 9.21 ms | **9.92 ms** | 1.42× | 2.4 MB | 1.3 MB (-45%) |
| Editor `yaml.yml` | 50.5 ms | 38.9 ms | 37.5 ms | **37.3 ms** | 1.35× | 2.8 MB | 1.5 MB (-47%) |
| Editor `markdown.md` | 82.0 ms | 32.1 ms | 36.1 ms | **32.9 ms** | 2.49× | 2.7 MB | 1.3 MB (-54%) |
| Editor `html.html` | 74.6 ms | 64.3 ms | 61.3 ms | **63.5 ms** | 1.18× | 3.4 MB | 2.0 MB (-42%) |
| Editor `css.css` | 226.2 ms | 49.3 ms | 48.5 ms | **48.9 ms** | 4.62× | 3.6 MB | 2.5 MB (-29%) |
| Editor `javascript.js` | 273.8 ms | 101.2 ms | 97.5 ms | **100.9 ms** | 2.71× | 3.3 MB | 2.3 MB (-31%) |
| Editor `shell.sh` | 111.8 ms | 44.3 ms | 43.6 ms | **39.4 ms** | 2.84× | 4.2 MB | 3.0 MB (-28%) |
| Editor `scss.scss` | 58.3 ms | 23.5 ms | 24.7 ms | **25.1 ms** | 2.33× | 1.5 MB | 992.3 KB (-37%) |
| Editor `less.less` | 46.5 ms | 21.1 ms | 20.7 ms | **22.0 ms** | 2.12× | 1.9 MB | 1.3 MB (-29%) |
| Docs, bash | 1.47 ms | 582 µs | 590 µs | **592 µs** | 2.49× | 73.7 KB | 63.6 KB (-14%) |
| Docs, csharp | 4.44 ms | 1.22 ms | 1.25 ms | **1.19 ms** | 3.72× | 89.5 KB | 68.6 KB (-23%) |
| Docs, html | 1.76 ms | 1.04 ms | 1.07 ms | **1.10 ms** | 1.60× | 78.4 KB | 61.6 KB (-21%) |
| Docs, javascript | 5.10 ms | 1.81 ms | 1.88 ms | **1.84 ms** | 2.77× | 84.8 KB | 67.2 KB (-21%) |
| Docs, json | 423 µs | 275 µs | 269 µs | **286 µs** | 1.48× | 63.3 KB | 48.7 KB (-23%) |
| Docs, markdown | 1.24 ms | 516 µs | 539 µs | **567 µs** | 2.19× | 45.2 KB | 32.3 KB (-28%) |
| Docs, typescript | 6.44 ms | 2.27 ms | 2.17 ms | **2.25 ms** | 2.86× | 95.5 KB | 75.7 KB (-21%) |
| Docs, yaml | 1.37 ms | 961 µs | 943 µs | **970 µs** | 1.41× | 105.3 KB | 88.9 KB (-16%) |

- **GregsEx 0.6.0 is the speedup**: with interpreted patterns, C# 2.7× to 3.7× faster (`bigfile.cs` 1.57 s → 0.55 s,
  3.7 → 10.6–10.9 MB/s), the other editor files and fences 1.2× (HTML) to 4.6× (CSS).
- **The line buffer is the allocation drop** and costs no measurable time: `bigfile.cs` allocates 18.3 MB instead of
  32.6 MB (the 14.3 MB were the line strings), the editor files 28% to 57% less. What is left is `StateStack` nodes
  and the first growth of the tokenizer's buffers.
- **Compiled patterns lose to the interpreter.** GregsEx 0.6.0 searches a kernel or a tier-2 pattern whole, to its
  own match or the end of the line, so the kernel-compiled grammar and tier 2 take 2.6× the interpreted time on
  `bigfile.cs`. With span lines they also lose the per-string cache that spares them most of those searches (2.0 s
  instead of 1.45 s), which is why their scanners keep a string of the line. On this machine kernels were already
  slower than the interpreter with GregsEx 0.5.8 (2.20 s against 1.57 s; the M4 Pro rows below say otherwise).
- With GregsEx 0.5.8 the span path was 1.2× to 1.5× slower than the string one (a `ShortRun` pass): the per-string
  cache was what made later searches of a line cheap, which is why the string was there.
- Keeping the per-string cache for spans does not pay either: a prototype GregsEx overload taking a caller-supplied
  line version (owner and counter, so the scanner keeps what it learned of a line across the searches of that line
  over the reused buffer) measured within 10% of the plain span path in both directions over two runs on the
  gregsex#42 head. Tint does not ask for it.

### `bigfile.cs` against the other libraries (GregsEx 0.6.0)

The whole `BigFileBenchmarks` class on the fourth build, same machine and job, right after the runs above:

| Library | Time | MB/s | Allocated |
|---|---:|---:|---:|
| **Tint, bundled grammar** (interpreted) | **533.9 ms** ± 53.2 | 10.88 | 18.3 MB |
| Tint, loader | 570.4 ms ± 40.4 | 10.18 | 18.3 MB |
| Tint, tier 2 (N = 256) | 1,462.9 ms ± 99.0 | 3.97 | 32.6 MB |
| Tint, kernel-compiled grammar | 1,484.4 ms ± 84.8 | 3.91 | 32.6 MB |
| TextMateLib 0.2.1 (native Oniguruma) | 5,033.0 ms ± 93.2 | 1.15 | 31.0 MB |
| TextMateSharp 2.0.4 | 14,469.8 ms ± 463.0 | 0.40 | 507.3 MB |

The interpreted bundle is 9.4× faster than TextMateLib and 27× faster than TextMateSharp on this machine.

## GregsEx 0.7.0: compiled patterns in the walk

GregsEx 0.6.0 attempted interpreted patterns inside its walk but searched a pattern that has compiled code (an
ahead-of-time kernel or a tier-2 pattern) whole, when the walk first reached one of its starts: to the pattern's own
match or the end of the line, on every call that kept no results. GregsEx 0.7.0
([gregsex#43](https://github.com/sebastienros/gregsex/pull/43)) attempts such a pattern in the walk with the
interpreter and runs its compiled code only where the scanner searches a pattern whole (a one-pattern scanner, a
pattern whose failed attempts on a line passed 65,536 work). Tint then needs no string of the line for compiled
scanners, so every scanner searches the line buffer.

Apple M4 Pro (14 cores), macOS 15 (Darwin 24.6.0), .NET 10.0.11 (SDK 10.0.400), Arm64 RyuJIT, BenchmarkDotNet 0.15.8
in-process (`--inProcess --warmupCount 2 --iterationCount 5`), 2026-11-10, one build at a time while other work ran
on the machine (1-minute load average 3 to 9). 0.5.8 is `main` before this change; the 0.6.0 columns are this
change's Tint with GregsEx 0.6.0, string lines for compiled scanners; 0.7.0 is what ships.

| Workload | 0.5.8 (`main`) | 0.6.0 | **0.7.0** | Allocated, 0.6.0 | Allocated, 0.7.0 |
|---|---:|---:|---:|---:|---:|
| `bigfile.cs`, bundled | 858.1 ms | 292.4 ms | **280.8 ms** | 18.3 MB | 18.3 MB |
| `bigfile.cs`, loader | 944.9 ms | 308.2 ms | **278.8 ms** | 18.3 MB | 18.3 MB |
| `bigfile.cs`, kernel-compiled | 1,341.7 ms | 1,013.4 ms | **278.8 ms** | 32.6 MB | 18.3 MB |
| `bigfile.cs`, tier 2 (N = 256) | 1,297.7 ms | 980.4 ms | **277.9 ms** | 32.6 MB | 18.3 MB |
| Docs, csharp, bundled | | 630.5 µs | **619.1 µs** | 68.6 KB | 68.6 KB |
| Docs, csharp, kernel-compiled | | 1,767.8 µs | **608.4 µs** | 89.5 KB | 68.6 KB |
| Docs, csharp, tier 2 | | 1,746.7 µs | **630.5 µs** | 89.5 KB | 68.6 KB |
| Docs, typescript, tier 2 | | 1,621.9 µs | **1,104.3 µs** | 95.5 KB | 75.7 KB |
| Docs, javascript, tier 2 | | 1,318.3 µs | **905.7 µs** | 84.8 KB | 67.2 KB |
| Docs, bash, tier 2 | | 420.2 µs | **304.8 µs** | 73.7 KB | 63.6 KB |
| Docs, html, tier 2 | | 611.2 µs | **579.1 µs** | 78.4 KB | 61.6 KB |
| Docs, json, tier 2 | | 162.4 µs | **154.4 µs** | 63.3 KB | 48.7 KB |
| Docs, yaml, tier 2 | | 505.8 µs | **475.0 µs** | 105.3 KB | 88.9 KB |
| Docs, markdown, tier 2 | | 242.6 µs | 284.2 µs | 45.2 KB | 32.4 KB |
| `medium.cs`, encoded | | 2,386.7 µs | 2,385.9 µs | 186.7 KB | 186.7 KB |
| `sample.cs`, encoded | | 18.46 µs | 18.33 µs | 1.3 KB | 1.3 KB |

- **Compiled patterns cost what interpreted ones do**: the kernel-compiled grammar and tier 2 go from 3.5× the
  interpreted time on `bigfile.cs` to the same time, and from 2.8× to the same on the C# fences. Their scanners no
  longer allocate the line string.
- **Interpreted patterns are unchanged**: the bundled, loader, editor-file and `TokenizeLineBenchmarks` rows are
  within 2% of 0.6.0 either way (the ten editor files: 0.98× to 1.02×).
- **One row loses**: the Markdown fences with tier 2 were 17% faster than interpreted on 0.6.0 (the whole searches
  suited its patterns) and now take the interpreted time (284 µs against 287 µs).
- Bisecting 0.6.0 on the same workloads: gregsex#38 and gregsex#39 are neutral or faster on every row (`css.css`
  36.8 ms → 26.5 ms, `scss.scss` 17.1 ms → 14.2 ms, `less.less` 14.5 ms → 12.8 ms against the gregsex#42 head).
- Compiled code is not faster than the interpreter in a scanner yet: that needs a kernel entry that attempts one
  start (design section 15, item 4).

### `bigfile.cs` against the other libraries (GregsEx 0.7.0)

The whole `BigFileBenchmarks` class, same machine and job:

| Library | Time | MB/s | Allocated |
|---|---:|---:|---:|
| **Tint, bundled grammar** (interpreted) | **280.8 ms** ± 2.0 | 20.68 | 18.3 MB |
| Tint, loader | 278.8 ms ± 3.8 | 20.84 | 18.3 MB |
| Tint, kernel-compiled grammar | 278.8 ms ± 3.3 | 20.84 | 18.3 MB |
| Tint, tier 2 (N = 256) | 277.9 ms ± 4.3 | 20.90 | 18.3 MB |
| TextMateLib 0.2.1 (native Oniguruma) | 2,672.4 ms ± 67.3 | 2.17 | 31.0 MB |
| TextMateSharp 2.0.4 | 7,310.9 ms ± 56.2 | 0.79 | 507.3 MB |

The interpreted bundle is 9.5× faster than TextMateLib and 26× faster than TextMateSharp on this machine.

## GregsEx 0.7.2: versioned spans and interpreted kernels

GregsEx 0.7.1 added `OnigurumaScanner.FindNextMatch(ReadOnlySpan<char>, long inputVersion, ...)`
([gregsex#47](https://github.com/sebastienros/gregsex/pull/47)), look-behind preceding-unit filtering
([gregsex#44](https://github.com/sebastienros/gregsex/pull/44)), leading-run skips with subexpression calls
([gregsex#45](https://github.com/sebastienros/gregsex/pull/45)) and deferred timeout clock reads
([gregsex#41](https://github.com/sebastienros/gregsex/pull/41)). GregsEx 0.7.2 replaced runtime compilation
(`OnigurumaPattern.Compile()`, `GregsEx.RuntimeCompilation.Auto`) with `Auto`'s lazily planned interpreted kernels
([gregsex#48](https://github.com/sebastienros/gregsex/pull/48)). `Tokenizer` increments a per-line version counter and
passes it to `RuleScanner.FindNextMatch` over its reused line buffer, and `TokenizerOptions.CompileHotPatterns` /
`HotPatternThreshold` are removed.

Intel Xeon 2.30 GHz VM (2 cores), Ubuntu 24.04.5 LTS, .NET 10.0.15 (SDK 10.0.115), X64 RyuJIT x86-64-v3,
BenchmarkDotNet 0.15.8 in-process (`--inProcess --warmupCount 3 --iterationCount 8`), 2026-12-12. Before is `main`
(`GregsEx 0.7.0`, unversioned spans); after is this change (`GregsEx 0.7.2`, versioned spans).

| Workload | 0.7.0 (`main`) | **0.7.2** | Ratio (`0.7.2 / 0.7.0`) | Allocated, 0.7.0 | Allocated, 0.7.2 |
|---|---:|---:|---:|---:|---:|
| `bigfile.cs`, bundled | 1.199 s | **1.154 s** | 0.96× | 18.3 MB | 18.3 MB |
| `bigfile.cs`, loader | 1.196 s | **1.135 s** | 0.95× | 18.3 MB | 18.3 MB |
| `bigfile.cs`, kernel-compiled | 1.219 s | 1.243 s | 1.02× | 18.3 MB | 18.3 MB |
| `medium.cs`, `Token` | 10.06 ms | **9.55 ms** | 0.95× | 186.68 KB | 186.76 KB |
| `medium.cs`, encoded | 10.05 ms | **9.42 ms** | 0.94× | 186.75 KB | 186.76 KB |
| `sample.cs`, `Token` | 70.25 µs | 71.53 µs | 1.02× | 1.34 KB | 1.34 KB |
| `sample.cs`, encoded | 69.33 µs | 69.86 µs | 1.01× | 1.34 KB | 1.34 KB |
| Editor `scss.scss` | 57.25 ms | **38.21 ms** | 0.67× | 993.12 KB | 992.69 KB |
| Editor `markdown.md` | 76.33 ms | **69.40 ms** | 0.91× | 1,283.52 KB | 1,283.24 KB |
| Editor `less.less` | 48.52 ms | **45.97 ms** | 0.95× | 1,365.07 KB | 1,364.89 KB |
| Editor `shell.sh` | 86.86 ms | **83.66 ms** | 0.96× | 3,114.56 KB | 3,114.11 KB |
| Editor `javascript.js` | 213.56 ms | 212.55 ms | 1.00× | 2,363.70 KB | 2,363.04 KB |
| Editor `yaml.yml` | 79.98 ms | 79.79 ms | 1.00× | 1,513.31 KB | 1,513.02 KB |
| Editor `css.css` | 107.71 ms | 108.85 ms | 1.01× | 2,574.94 KB | 2,573.51 KB |
| Editor `html.html` | 141.68 ms | 143.59 ms | 1.01× | 2,019.83 KB | 2,019.34 KB |
| Editor `json.json` | 21.24 ms | 22.69 ms | 1.07× | 1,346.92 KB | 1,346.86 KB |
| Editor `xml.props` | 32.46 ms | 35.20 ms | 1.08× | 1,289.56 KB | 1,289.46 KB |
| Docs, typescript | 5,107.4 µs | **4,765.9 µs** | 0.93× | 75.71 KB | 75.70 KB |
| Docs, html | 2,446.6 µs | **2,289.3 µs** | 0.94× | 61.62 KB | 61.61 KB |
| Docs, markdown | 1,339.7 µs | **1,262.4 µs** | 0.94× | 32.36 KB | 32.35 KB |
| Docs, javascript | 4,148.6 µs | **3,944.0 µs** | 0.95× | 67.27 KB | 67.26 KB |
| Docs, bash | 1,339.2 µs | **1,309.5 µs** | 0.98× | 63.58 KB | 63.56 KB |
| Docs, json | 609.5 µs | 601.7 µs | 0.99× | 48.66 KB | 48.66 KB |
| Docs, yaml | 2,019.4 µs | 2,009.0 µs | 1.00× | 88.90 KB | 88.90 KB |
| Docs, csharp | 2,749.0 µs | 2,788.9 µs | 1.01× | 68.65 KB | 68.65 KB |
| Docs, csharp, kernel-compiled | 2,791.3 µs | **2,755.9 µs** | 0.99× | 68.65 KB | 68.65 KB |
| First use, loader | 8,953.3 µs | 8,874.8 µs | 0.99× | 6,175.11 KB | 6,176.54 KB |
| First use, bundled | 990.0 µs | 991.2 µs | 1.00× | 579.98 KB | 584.09 KB |
| First use, kernel-compiled | 974.6 µs | 979.0 µs | 1.00× | 576.87 KB | 580.98 KB |

Out-of-process `ShortRun` on 0.7.2 measured `bigfile.cs` at 1.128 s (bundled), 1.119 s (kernel-compiled) and 1.135 s
(loader), and `xml.props` / `json.json` at 31.27 ms / 21.86 ms.

### Assembly IL sizes on disk (0.7.0 vs 0.7.2, Release)

| Artifact | 0.7.0 (MB) | 0.7.2 (MB) | Delta (B) | Delta % |
|---|---:|---:|---:|---:|
| `Tint.Grammars.dll` (`net10.0`, 84 source-generated grammars) | 5.224 | 5.224 | 0 | 0.00% |
| `Tint.Grammars.dll` (`net8.0`, 84 source-generated grammars) | 5.224 | 5.224 | 0 | 0.00% |
| `Tint.Grammars` `.nupkg` | 1.913 | 1.913 | +8 | 0.00% |
| `Tint.Generator.Sample.dll` (`CSharpGrammar` with `Kernels = true` + `JsonGrammar`) | 1.858 | 1.858 | 0 | 0.00% |
| `Tint.Benchmarks.dll` (includes `CSharpKernelsGrammar`) | 1.869 | 1.866 | -3,072 | -0.16% |
| `Tint.dll` (`net10.0`) | 0.142 | 0.140 | -2,560 | -1.80% |
| `Tint.dll` (`net8.0`) | 0.142 | 0.140 | -2,048 | -1.44% |
| `GregsEx.dll` (`net10.0`) | 2.920 | 2.691 | -229,376 | -7.86% |
| `GregsEx.dll` (`net8.0`) | 3.401 | 3.172 | -228,352 | -6.71% |
| `GregsEx.dll` (`netstandard2.0`) | 2.931 | 2.967 | +35,840 | +1.22% |
| `GregsEx.Generator.dll` | 2.426 | 2.450 | +24,064 | +0.99% |
| Trimmed `Tint.Grammars.dll` (`Tint.TrimSmoke`, `linux-x64`) | 0.147 | 0.147 | 0 | 0.00% |
| Trimmed `Tint.Themes.dll` (`Tint.TrimSmoke`, `linux-x64`) | 0.024 | 0.024 | 0 | 0.00% |
| Trimmed `Tint.dll` (`Tint.TrimSmoke`, `linux-x64`) | 0.090 | 0.088 | -1,536 | -1.71% |
| Trimmed `GregsEx.dll` (`Tint.TrimSmoke`, `linux-x64`) | 0.386 | 0.432 | +46,080 | +11.95% |

MB is 10^6 bytes. Source-generated grammar assemblies (both interpreted and `Kernels = true`) are unchanged in size
(`KernelEmitter` output did not change between 0.7.0 and 0.7.2). `GregsEx.dll` shrinks by 229 KB on `net10.0` (-7.86%)
after removing FastExpressionCompiler and runtime kernel lowering, while the trimmed `GregsEx.dll` grows by 46 KB
because `Auto`'s trim-safe interpreted kernel engine is now retained.

## Results

Apple M4 Pro (14 cores), macOS 15.8.1 (24H32), .NET 10.0.10 (SDK 10.0.302), Arm64 RyuJIT,
BenchmarkDotNet 0.15.8 `ShortRun` (1 launch, 3 warmup, 3 iterations), GregsEx 0.5.1, 2026-10-25.
Each class ran twice back to back with no other benchmark, test or fuzz process running (load
average 2–3 from background services). The first full pass ran while another session was fuzzing
and was discarded; the `bigfile.cs` rows of the two full passes that followed still had single
iterations up to 2× slower, so `BigFileBenchmarks` ran twice more on its own and those two passes
are below. Tables show both passes; the headline table in the repository README takes, for each
row, the pass with the smaller error.

### `bigfile.cs` (133,439 lines, 5.8 MB)

| Library | Pass 1 | Pass 2 | MB/s (1 / 2) | Allocated |
|---|---:|---:|---:|---:|
| **Tint, bundled grammar** (interpreted) | 1.795 s ± 0.06 | **1.765 s** ± 0.01 | 3.24 / 3.29 | 32.6 MB |
| Tint, kernel-compiled grammar | 1.738 s ± 0.48 | **1.687 s** ± 0.003 | 3.34 / 3.44 | 32.6 MB |
| Tint, tier 2 (N = 256) | 1.740 s ± 0.09 | 1.948 s ± 5.3 | 3.34 / 2.98 | 32.6 MB |
| Tint, loader | 1.721 s ± 0.02 | 2.193 s ± 2.2 | 3.38 / 2.65 | 32.6 MB |
| TextMateLib 0.2.1 | **2.807 s** ± 0.49 | 3.621 s ± 4.5 | 2.07 / 1.60 | 31.0 MB |
| TextMateSharp 2.0.4 | 9.554 s ± 15.4 | **7.867 s** ± 0.71 | 0.61 / 0.74 | 507.3 MB |

± is BenchmarkDotNet's error (half the 99.9% confidence interval). With GregsEx 0.5.1, kernels did
not change the picture at the tokenizer level: the kernel-compiled grammar was 3–4% faster than the
bundled one (1.69–1.74 s against 1.77–1.80 s), about the spread between the bundled and loader
rows, which run the same interpreted patterns, because the type-name patterns built on subexpression
calls (about 83% of matching time) were declined and ran interpreted either way. Allocations are
identical: kernels change how a pattern searches, not what the tokenizer allocates.

#### GregsEx 0.5.2 (kernels for subexpression calls)

.NET 10.0.11, GregsEx 0.5.2, 2026-10-26, two runs back to back on an idle machine, in-process
(`--inProcess --warmupCount 2 --iterationCount 3`: in-process because the `.claude/worktrees`
copies of this project stop BenchmarkDotNet from picking it, and in-process drops the class's
`ShortRun` job). `TINT011`: 327 of 338 patterns compiled ahead of time.

| Library | Run 1 | Run 2 | MB/s (1 / 2) | Allocated |
|---|---:|---:|---:|---:|
| **Tint, bundled grammar** (interpreted) | 1.824 s ± 0.08 | 1.793 s ± 0.03 | 3.18 / 3.24 | 32.6 MB |
| Tint, kernel-compiled grammar | **1.371 s** ± 0.01 | **1.337 s** ± 0.19 | 4.24 / 4.34 | 32.6 MB |
| Tint, tier 2 (N = 256) | 1.412 s ± 0.44 | 1.380 s ± 0.36 | 4.11 / 4.21 | 32.6 MB |
| Tint, loader | 1.812 s ± 0.21 | 1.827 s ± 0.29 | 3.21 / 3.18 | 32.6 MB |
| TextMateLib 0.2.1 | 2.910 s ± 0.12 | 2.918 s ± 0.26 | 2.00 / 1.99 | 31.0 MB |
| TextMateSharp 2.0.4 | 8.117 s ± 0.85 | 7.991 s ± 0.27 | 0.72 / 0.73 | 507.3 MB |

**The kernel-compiled grammar now tokenizes the file in 0.75 of the interpreted time**, and tier 2
(runtime `Compile()` of hot patterns, the same kernels) gains the same. A `dotnet-trace` CPU profile
of one tokenization per grammar: with the interpreted grammar `OnigMatcher` is 79% of the samples;
with the kernel grammar it no longer appears among the top 400 functions, the kernels are 56% and
vectorized span helpers 12% of a smaller total. The property and field declaration patterns are the
two hottest kernels.

### Docs-heavy (40 fences per language)

Pass 2 (pass 1 agrees within 5% except the bash and html rows, whose first benchmark had a slow
iteration).

| Language | Tint, bundled | MB/s | Allocated | Tint, loader | Tier 2 (N = 256) | TextMateSharp | Allocated | Speedup |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| bash | 0.64 ms | 5.21 | 73.7 KB | 0.64 ms | 0.79 ms | 1.85 ms | 333.2 KB | 2.9× |
| csharp | 3.37 ms | 2.20 | 89.5 KB | 3.38 ms | 3.51 ms | 14.50 ms | 1,586.8 KB | 4.3× |
| html | 1.38 ms | 4.45 | 78.4 KB | 1.38 ms | 1.92 ms | 11.39 ms | 2,888.9 KB | 8.2× |
| javascript | 3.37 ms | 1.86 | 84.8 KB | 3.47 ms | 4.45 ms | 25.20 ms | 4,386.6 KB | 7.5× |
| json | 0.19 ms | 26.81 | 63.3 KB | 0.19 ms | 0.17 ms | 1.26 ms | 947.6 KB | 6.7× |
| markdown | 0.91 ms | 4.39 | 45.2 KB | 0.89 ms | 0.72 ms | 3.44 ms | 519.3 KB | 3.8× |
| typescript | 4.78 ms | 1.51 | 95.5 KB | 4.60 ms | 5.96 ms | 25.45 ms | 3,955.0 KB | 5.3× |
| yaml | 0.67 ms | 7.10 | 105.3 KB | 0.67 ms | 0.63 ms | 4.97 ms | 1,069.4 KB | 7.5× |

C# with the kernel-compiled grammar: 3.37 ms / 3.31 ms (passes 1 / 2, 2.24 MB/s, 89.5 KB), against
3.53 ms / 3.37 ms bundled: 2–5% faster, the same allocations.

### Editor files (Passenger's fixtures)

The workload of [Zaneris/passenger#572](https://github.com/Zaneris/passenger/pull/572), which replaced TextMateSharp
with Tint and measured XML at 0.85 and Markdown at 0.95 of TextMateSharp's tokenizer time while every other language
gained 2–14×. The cause was not matching but JIT tiering: Tint's per-line path and GregsEx's interpreter ran in tier-0
code (nothing inlined, three to five times slower) for the first seven to nine passes over a 10,000-line file, and
Passenger's harness, like an editor, keeps compiling new methods, which restarts the runtime's call-counting delay.
`MethodImplOptions.AggressiveOptimization` on the per-line path (design section 6.2; GregsEx 0.5.5 for the scanner
and the interpreter's search, attempt and helpers, its instruction loop left tiered for its profile) fixes it.

.NET 10.0.11, GregsEx 0.5.4 (before) and the 0.5.5 branch (after), 2026-10-29, before and after in the same session
(Microsoft Defender was scanning new worktrees during part of it: errors are larger than usual). Cold: mean of the
ten passes of three fresh processes each (`EditorFilesColdBenchmarks`, lower is better; the first pass also loads the
grammars). Warm: `EditorFilesBenchmarks`, in-process, 2 warmups, 3 iterations. TextMateSharp reads the same grammar
files.

| File | Lines | Tint cold, before | Tint cold, after | TextMateSharp cold | Tint warm, before | Tint warm, after | TextMateSharp warm |
|---|---:|---:|---:|---:|---:|---:|---:|
| `xml.props` | 9,992 | 46.5 ms | **26.4 ms** | 73.1 ms | 11.18 ms | 11.73 ms | 56.6 ms |
| `json.json` | 9,969 | 39.4 ms | **18.3 ms** | 63.1 ms | 8.34 ms | 8.55 ms | 47.6 ms |
| `yaml.yml` | 9,889 | 101.0 ms | **63.9 ms** | 115.2 ms | 28.26 ms | 30.55 ms | 102.6 ms |
| `markdown.md` | 9,960 | 126.9 ms | **84.3 ms** | 320.4 ms | 50.07 ms | 49.59 ms | 308.7 ms |
| `html.html` | 9,759 | 100.2 ms | **66.2 ms** | 229.7 ms | 48.42 ms | 49.94 ms | 216.5 ms |
| `css.css` | 9,961 | 375.4 ms | 351.9 ms | 4,403.7 ms | 337.0 ms | 335.4 ms | 4,354.5 ms |
| `javascript.js` | 9,919 | 287.9 ms | 258.4 ms | 1,802.2 ms | 238.4 ms | 241.4 ms | 1,828.0 ms |
| `shell.sh` | 9,673 | 134.3 ms | **99.6 ms** | 486.3 ms | 64.55 ms | 63.62 ms | 487.2 ms |
| `scss.scss` | 9,997 | 146.9 ms | **102.7 ms** | 1,243.2 ms | 77.98 ms | 78.82 ms | 1,284.1 ms |
| `less.less` | 9,997 | 87.1 ms | **50.9 ms** | 268.6 ms | 29.11 ms | 28.39 ms | 271.0 ms |

Allocations are unchanged (2.9 MB per pass of `xml.props`, 2.7 MB of `markdown.md`, almost all of it the per-line
strings). The bundled grammars (`TintBundled`) are within 2% of the loader rows. The other warm benchmarks moved
within noise: `bigfile.cs` 1.774 s → 1.772 s (kernels 1.413 s → 1.342 s), `medium.cs` 17.46 ms → 17.54 ms, the
docs-heavy languages −3% to +2%.

Marking the interpreter's instruction loop too was measured and rejected: the first passes fell a further 1.5–2×
(XML 21.5 ms, Markdown 78.9 ms cold), but every steady-state number lost 8–12% (`bigfile.cs` 1.99 s, `medium.cs`
19.2 ms, `sample.cs` 112 µs against 95 µs), the loop's dynamic profile being worth that much.

In Passenger's own harness (its `Passenger.HighlightingBenchmarks`, .NET 11 RC2, three processes each, shipped Tint
0.1.2 against this branch), the ten passes over `xml.props` take 841 ms → 630 ms in all, `markdown.md`
1,440 ms → 1,081 ms, `json.json` 722 ms → 404 ms, `yaml.yml` 1,183 ms → 854 ms, `shell.sh` 1,875 ms → 1,464 ms,
`html.html` 1,581 ms → 1,210 ms (medians of the three processes' sums), with identical colour hashes. Its per-pass
medians are not comparable pass for pass: promotion to tier 1 happens after a given wall time, so a faster build
fits more passes before it.

### First use (registry + C# grammar + Dark+ + first line)

Warm process (the JIT has compiled Tint and, after BenchmarkDotNet's first invocation, the kernels):

| Library | Pass 1 | Pass 2 | Allocated |
|---|---:|---:|---:|
| Tint, loader | 2.38 ms | 2.35 ms | 5,898 KB |
| **Tint, bundled grammar** | **0.19 ms** | **0.18 ms** | 558 KB |
| Tint, kernel-compiled grammar | 0.20 ms | 0.19 ms | 651 KB |
| Tint, loader, every reached pattern compiled (N = 0) | 183.8 ms | 179.6 ms | 20,921 KB |
| TextMateSharp 2.0.4 | 4.52 ms | 4.48 ms | 7,812 KB |
| TextMateLib 0.2.1 | 10.09 ms | 9.98 ms | 709 KB (managed only) |

Fresh process per measurement (`FirstUseColdBenchmarks`, 10 launches, one invocation each), so the
time includes the JIT of everything the first line reaches:

| Tint | Pass 1 | Pass 2 | Allocated |
|---|---:|---:|---:|
| Loader | 54.7 ms | 47.3 ms | 6,036 KB |
| Bundled grammar | 70.4 ms | 65.0 ms | 559 KB |
| Kernel-compiled grammar | 221.0 ms | 207.0 ms | 652 KB |

The kernels the first line reaches add about 140–150 ms of JIT in a fresh process; the spike's
1.2 ms per kernel predicts this order of magnitude. Once JIT-compiled, first use costs the same as
the bundled grammar.

The sections below are from the P5 run (same machine, .NET 10.0.11, loader path).

### Rendering `medium.cs` (956 lines, 36 KB)

| Operation | Mean | Allocated |
|---|---:|---:|
| Tokens only (`TokenizeLineEncoded`) | 17.22 ms | 280.2 KB |
| `ToHtml`, Dark+ | 17.32 ms | 596.4 KB |
| `ToHtml`, Light+ and Dark+ (two tokenizations) | 33.75 ms | 988.9 KB |
| `ToHtml` to a `TextWriter` | 17.30 ms | 280.2 KB |
| `ToAnsi`, Dark+ | 17.57 ms | 581.7 KB |

Rendering costs under 2% over tokenizing. Streaming to a writer allocates nothing beyond the
tokenizer's own per-line allocations; the string overloads add only the result string (the HTML of
`medium.cs` is about 160k characters).

### Tier 2: runtime-compiled hot patterns

`TokenizerOptions.CompileHotPatterns` (design section 5.5). Threshold -1 is the interpreter.

| Workload | Threshold | Warm | Cold (fresh registry) | Cold allocated |
|---|---:|---:|---:|---:|
| `bigfile.cs` | off | 1.79 s | 1.73 s | 42.7 MB |
| | 0 | 1.70 s | 2.13 s | 83.6 MB |
| | 16 | 1.72 s | 2.15 s | 87.3 MB |
| | 256 | 1.70 s | 2.12 s | 82.8 MB |
| `medium.cs` | off | 16.94 ms | 89.5 ms | 10.5 MB |
| | 0 | 16.39 ms | 553.4 ms | 49.4 MB |
| | 16 | 16.47 ms | 476.1 ms | 45.1 MB |
| | 256 | 16.43 ms | 337.4 ms | 26.5 MB |
| docs mix (all 8 languages) | off | 16.06 ms | 126.1 ms | 128.2 MB |
| | 0 | 20.26 ms | 1,787.6 ms | 273.7 MB |
| | 16 | 19.28 ms | 1,949.0 ms | 260.4 MB |
| | 256 | 19.61 ms (median) | 1,141.2 ms | 217.6 MB |

Once warm, compiling gains 3–5% on C# and loses 20–26% on short documentation blocks (per
language, from the docs-heavy run: json −10%, yaml −4%, csharp −1%, markdown +12%, bash +25%,
typescript +38%, javascript +35%, html +42%); from a cold registry it costs 0.25 s to 1.8 s. The
option therefore stays off by default, with N = 256 (the fewest compiled patterns for the same warm
C# gain) when enabled. The cold docs runs with N = 0 and 16 have a large spread (medians 247 ms and
575 ms, single iterations up to 4.9 s).

### `TokenizeLineBenchmarks`, before and after P5

Two alternating runs each of `main` (4fd7bfe) and the P5 branch. The tier-2 counter adds one
comparison per scanner search when the option is off; the difference is within noise and the
allocations are unchanged.

| Method | File | `main` run 1 / 2 | P5 run 1 / 2 | Allocated (both) |
|---|---|---:|---:|---:|
| Tokens | medium.cs | 17.04 / 16.53 ms | 17.38 / 16.76 ms | 280.17 KB |
| Encoded | medium.cs | 17.00 / 17.08 ms | 17.02 / 17.02 ms | 280.17 KB |
| Tokens | sample.cs | 93.91 / 93.47 µs | 92.84 / 93.95 µs | 2.42 KB |
| Encoded | sample.cs | 94.70 / 93.46 µs | 93.11 / 92.49 µs | 2.42 KB |
