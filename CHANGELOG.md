# Changelog

All notable changes to the Tint packages. Versions follow [Semantic Versioning](https://semver.org); the
packages always ship together with the same version.

## Unreleased

### Tint

- GregsEx 0.7.2 (from 0.7.0).
  - 0.7.1 adds versioned span search on `OnigurumaScanner` (`FindNextMatch(ReadOnlySpan<char>, long inputVersion, ...)`,
    sebastienros/gregsex#47), filters starts by look-behind preceding units (#44), keeps leading-run skips in patterns
    with subexpression calls (#45) and defers single-search timeout clock reads (#41). `Tokenizer` now increments a
    per-line version counter and passes it to `RuleScanner`, letting each scanner retain its per-line state across
    searches of the reused line buffer without allocating a line string.
  - 0.7.2 replaces runtime compilation (`OnigurumaPattern.Compile()`, `GregsEx.RuntimeCompilation.Auto`) with `Auto`'s
    lazily planned interpreted kernels (sebastienros/gregsex#48). `TokenizerOptions.CompileHotPatterns`,
    `TokenizerOptions.HotPatternThreshold` and `TokenizerOptions.DefaultHotPatternThreshold` are removed.
  - Warm tokenization on an Intel Xeon 2.30 GHz VM (Linux x64, .NET 10.0.15, BenchmarkDotNet in-process, 3 warmups, 8
    iterations): `scss.scss` 57.25 ms → 38.21 ms (1.50×), `markdown.md` 76.33 ms → 69.40 ms (1.10×), TypeScript and HTML
    docs fences 1.07× faster, `medium.cs` encoded 10.05 ms → 9.42 ms (1.07×), `bigfile.cs` bundled 1.199 s → 1.154 s
    (1.04×) and loader 1.196 s → 1.135 s (1.05×), with identical allocations. Source-generated grammar IL sizes on disk
    (`Tint.Grammars.dll` 5.224 MB, `Tint.Generator.Sample.dll` 1.858 MB) are unchanged; `GregsEx.dll` (`net10.0`) shrinks
    from 2.920 MB to 2.691 MB (-7.86%) and `Tint.dll` (`net10.0`) from 0.142 MB to 0.140 MB (-1.80%).

## 0.3.0 (2026-11-10)

### Tint

- GregsEx 0.7.0 (from 0.5.8). Since 0.6.0 its Oniguruma scanner walks the starts from the search position once for
  all of a rule's patterns, as Oniguruma's `ONIG_REGSET_POSITION_LEAD` does, instead of searching each pattern in
  turn, so no pattern runs past the winning start (sebastienros/gregsex#42); alternations jump to the first branch
  that can start at a position (sebastienros/gregsex#38) and the failure memo covers more patterns
  (sebastienros/gregsex#39). Warm tokenization with interpreted patterns (the default), on an Apple M4 Pro:
  `bigfile.cs` takes 858 ms → 281 ms; on an x64 cloud VM 1.57 s → 0.55 s, `medium.cs` and the C# documentation
  fences about 3× less time, the CSS editor file 4.6× less, JavaScript, shell, SCSS, Less and Markdown 2.1–2.8× less,
  and XML, YAML, HTML and JSON 1.2–1.4× less (benchmarks/README.md).
- A warm line no longer allocates a string for its text: the tokenizer copies the line into a buffer it reuses and
  the scanners search a span over it, which the new scanner makes as fast as the string-backed lines its per-string
  cache needed (docs/design.md section 5.6). `bigfile.cs` allocates 18.3 MB instead of 32.6 MB, the editor files
  28–57% less.
- Ahead-of-time kernels (`Kernels="true"`) and tier 2 (`TokenizerOptions.CompileHotPatterns`) now tokenize in the
  interpreted time, with the same allocations. GregsEx 0.6.0 searched a compiled pattern whole instead of inside its
  walk, which made both about 3.5× slower than the interpreter on `bigfile.cs` (1,013 ms and 980 ms against 292 ms);
  GregsEx 0.7.0 attempts compiled patterns in the walk with the interpreter and runs compiled code only where it
  searches a pattern whole (sebastienros/gregsex#43): 279 ms and 278 ms against 281 ms. Both stay opt-in: they cost
  IL or compile time and no longer buy tokenization speed.

## 0.2.4 (2026-11-07)

### Tint

- GregsEx 0.5.8, which indexes Oniguruma's multi-code-point case folds by first code point instead of scanning the
  whole table for every ignore-case character (sebastienros/gregsex#37). TextMate keyword rules are long ignore-case
  alternations, so grammars that use them (SQL, CSS, PowerShell, ...) parse their patterns about twice as fast;
  tokenization itself is unchanged. In a fresh process, the first pass over Passenger's CSS and SCSS files (grammar
  loading included) takes 22% and 38% less time; the other eight editor files are unchanged.

### Tint.Grammars, Tint.Themes

- Synced with microsoft/vscode@d041bd1a (#27): the 2026 Dark, 2026 Light and Quiet Light themes gain or change
  workbench colors (`colors`); no grammar and no token color changes.

## 0.2.3 (2026-11-02)

### Tint

- GregsEx 0.5.7. 0.5.6 searches a scanner's later patterns only up to the start of the best match so far, as
  Oniguruma's `ONIG_REGSET_REGEX_LEAD` does; 0.5.7 skips interpreter work that a pattern's start units rule out and
  looks up text several patterns of a scanner require once. Against GregsEx 0.5.5, warm tokenization of `medium.cs`
  takes 54% less time, CSS, SCSS and JavaScript editor files 44–58% less, HTML, Markdown, shell and YAML 14–17% less
  and Less 5% less; JSON is unchanged and XML is about 9% slower.

## 0.2.2 (2026-10-29)

### Tint

- The per-line path is compiled fully optimized on first use (`MethodImplOptions.AggressiveOptimization`) instead of
  starting in tier 0, where it ran three to five times slower until the runtime promoted it, which an editor's steady
  stream of new methods postpones indefinitely (docs/design.md section 6.2). GregsEx 0.5.5 does the same for its
  Oniguruma scanner and interpreter, except the instruction loop, whose dynamic profile is worth keeping. The first
  passes over a 10,000-line file in a fresh process are about twice as fast (benchmarks/README.md, editor files);
  the steady state is unchanged.
- GregsEx 0.5.5.
- `EditorFilesBenchmarks` and `EditorFilesColdBenchmarks`: the ten files of Passenger's highlighting benchmark
  (`benchmarks/samples/passenger`), warm and in a fresh process, against TextMateSharp reading the same grammar files.

## 0.2.1 (2026-10-29)

### Tint

- `StateStack.Scopes`: the scopes open at the end of a line, which the next line's tokens inherit. An editor can tell
  a scope that continues across lines from an equal one opened again, such as two adjacent line comments.
- `TokenizeLine` and `TokenizeLineEncoded` no longer write to the state they start from: line positions are cleared
  before a state is returned, so kept states are never modified and can be shared across threads.
- `GrammarLoader` documents its JSON dialect: comments and trailing commas are accepted; unquoted or single-quoted
  property names and content after the root value are not.

## 0.2.0 (2026-10-28)

### Tint

- .NET Framework hosts: the runtime also targets `netstandard2.0`, with runtime grammar loading and interpreted
  tokenization (no runtime regex compilation, NativeAOT or trimming on that target). The prebuilt grammar and theme
  bundles stay on modern .NET. Every assembly is strong-named with the repository's deliberately public development
  key, `Tint.Development.snk`: it gives signed hosts an assembly identity to reference, not package authenticity.
- `AttributedScopeStack.GrammarScopeName`: the root scope of the grammar whose rule introduced a scope, so an editor
  can tell an embedded language's scopes from the host's. Scope stacks are equal only when each scope comes from the
  same grammar.
- `Tokenizer.LineEndScopes`: the scopes of the line's synthetic newline, which `TokenizeLine` and
  `TokenizeLineEncoded` drop from their tokens.
- GregsEx 0.5.4: patterns with subexpression calls compile on .NET Framework.

### Tint.Grammars, Tint.Themes

- Strong-named with the same development key; no content change.

## 0.1.2 (2026-10-26)

### Tint

- GregsEx 0.5.3: binding a generated kernel (every pattern of a grammar generated with `Kernels="true"`, on its first
  use in each registry) re-plans the pattern to check its fingerprint, and 0.5.2's new analyses had made that five
  times dearer (the C# grammar's 547 patterns: 37 ms in 0.5.1, 170-200 ms in 0.5.2, 38-52 ms now). A native AOT tool
  highlighting one page with four kernel grammars paid 350 ms more with 0.1.1; it is back to the 0.5.1 cost. Grammars
  generated with `Kernels="true"` must be rebuilt against 0.5.3 (the fingerprint changed).

### Tint.Grammars, Tint.Themes

- No content change; shipped with the same version.

## 0.1.1 (2026-10-26)

### Tint

- GregsEx 0.5.2: ahead-of-time kernels now cover patterns with subexpression calls (`\g<name>`, recursion included),
  which are the VS Code C# grammar's type-name, generic, tuple and declaration patterns, and every kernel gained the
  interpreter's alternative skipping and possessive runs. With `Kernels="true"` the C# grammar gets kernels for 327 of
  its 338 patterns (293 before) and tokenizes TextMateSharp's `bigfile.cs` in 0.75 of the interpreted time (1.34 s
  against 1.79 s on an Apple M4 Pro), where 0.5.1 gained 3-4%. Runtime-compiled hot patterns
  (`TokenizerOptions.CompileHotPatterns`) gain the same. Grammars generated with `Kernels="true"` must be rebuilt
  against 0.5.2: a kernel of another GregsEx revision is ignored at run time and the pattern runs interpreted.

### Tint.Grammars, Tint.Themes

- No content change; shipped with the same version.

## 0.1.0 (2026-10-26)

First public release.

### Tint

TextMate syntax colorization for .NET 8 and .NET 10, without native dependencies, trimming and NativeAOT safe.

- A port of [vscode-textmate](https://github.com/microsoft/vscode-textmate) 9.3.2's tokenizer (`Tokenizer`,
  `StateStack`, injections, `while` rules, captures with retokenization, back-referenced `end`/`while` patterns, time
  budget), over [GregsEx](https://github.com/sebastienros/gregsex)'s Oniguruma flavor. Every case of the
  vscode-textmate test suites passes, through runtime-loaded and generated grammars alike.
- `TokenizeLine` (ranges and scope stacks) and `TokenizeLineEncoded` (vscode-textmate's binary `tokenizeLine2`
  layout, with token types and balanced bracket flags from `GrammarInfo`). No allocation per line once warm.
- `GrammarRegistry`: grammars, embedded languages, injections, missing-grammar reporting, tokenizers and
  highlighters.
- Themes: VS Code JSON color themes (with `include`) and `.tmTheme` files, resolved as VS Code does
  (`ThemeLoadMode.VSCode`) or as written (`ThemeLoadMode.Raw`); `Theme.FromSource`, `Theme.Match`, `ColorMap`.
- `GrammarLoader` and `ThemeLoader` read JSON and plist files at runtime.
- `Highlighter` with shiki-compatible HTML (`HtmlRenderer`: inline styles or CSS classes, line numbers, a light and
  a dark theme or more through CSS variables) and 24-bit ANSI output (`AnsiRenderer`), to strings, `TextWriter`,
  `IBufferWriter<char>` or `StringBuilder`.
- The Tint source generator, in the package: `<TintGrammar>`/`<TintTheme>` items and `[TextMateGrammar]`/
  `[TextMateTheme]` attributes turn grammar and theme files into classes at build time; every regex is validated
  then (an invalid pattern is a build error with its position), patterns are parsed on first use, and hot grammars
  can opt into ahead-of-time compiled GregsEx kernels (`Kernels`).
- Opt-in tier-2 compilation of hot patterns at runtime (`TokenizerOptions.CompileHotPatterns`).
- Themes whose file has no `name` take it from the `DisplayName` item metadata or attribute property (VS Code labels
  Monokai, Monokai Dimmed and Tomorrow Night Blue from their extension's `package.json`).

### Tint.Grammars

The 84 grammar files of Visual Studio Code's built-in extensions (51 extensions, synced from `microsoft/vscode`
`3ac0f056`), generated with Tint's source generator: one class per grammar (`CSharpGrammar.Instance`),
`TintGrammars.CSharp`-style properties, `TintGrammars.All` and `TintGrammars.Find(scopeName)`. Trimming keeps only
the grammars an application references. Licenses in `licenses/THIRD-PARTY-NOTICES.txt`.

### Tint.Themes

The 19 color themes of Visual Studio Code (Dark+, Light+, Dark Modern, the 2026 themes, high contrast, Monokai,
Solarized, Abyss and the others), generated the same way: `TintThemes.DarkPlus`, `TintThemes.All`,
`TintThemes.Find(name)`.

### Tint.Grammars.Sources and Tint.Themes.Sources

File-only development dependencies with the same VS Code grammar and theme files, for applications that generate
their own classes: `$(TintGrammarsSourcesPath)`/`$(TintThemesSourcesPath)` point at the files, `@(TintGrammarsSourcesAll)`
and `@(TintThemesSourcesAll)` list them with the bundles' metadata, and the generator compiles only the ones an
application includes, with its own names and kernels. Nothing ships with the application.

### Verification

- vscode-textmate suites: 95 tokenization cases and the 72-file themes suite, through the loader and generated paths.
- Differential corpus check against TextMateSharp 2.0.4 over 10,345 files and 3.3 million lines, every difference
  judged by vscode-textmate ([report](docs/research/corpus-check-2026-10-25.md)), and a 20-minute differential fuzz
  campaign over the 84 grammars ([report](docs/research/fuzz-2026-10-25.md)).
- Trimmed and NativeAOT smoke apps on linux-x64 and osx-arm64.
