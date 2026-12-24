# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.3.0] - 2026-12-24

### Added

- Custom functions (gojq's `WithFunction` and `WithIterFunction`): `AddFunction` and `AddIterFunction` on
  `JqFilterOptions` and `JqCompilerOptions` add functions written in C# that a filter calls by name. A function
  fails by throwing a `JqException` or a `JqValueException`, which now have public constructors
  (`JqException(string)`, `JqException(string, Exception)`, `JqValueException(object)`).
- `JsonNumber.ToNumber()` gives the `long`, `double` or `BigInteger` of a number kept as its literal.
- Limits for filters that may not finish, on `JqFilterOptions` and `JqCompilerOptions`: `MaxSteps` (interpreter
  instructions for each run) and `RegexMatchTimeout` (for each match of a regular expression). Exceeding one ends the
  run with the new `JqLimitException`, which `try` does not catch.
- `JqFilter.Enumerate` takes a `JsonDocument` (.NET 8 and later).
- A benchmark project (`benchmarks/JqSharp.Benchmarks`), and an app that CI publishes as Native AOT and as trimmed
  and runs (`tests/JqSharp.AotSmoke`).

### Changed

- A canceled `CancellationToken` now also stops a regular expression that is still matching (`test("(a*)*b")` on a
  long run of `a`), after about as long as the match has already run. Before, the match went on to its end.
- With the process-wide `REGEX_DEFAULT_MATCH_TIMEOUT` set, a match that times out throws a `JqLimitException`
  instead of a `RegexMatchTimeoutException`.
- Faster, with the same results:
  - A number from JSON text is parsed once instead of at every use, so `sort_by`, `group_by`, `unique_by`, `min_by`
    and `max_by` on such numbers no longer parse at every comparison (`sort_by(.price)` on 10,000 records takes
    a third of the time, with a ninth of the allocations). Each number is 8 bytes larger for it: `.` on the same
    records as text is 6% slower on .NET Framework, and unchanged on .NET 10.
  - `.[]` no longer copies the elements and allocates for each one, which speeds up `map`, `to_entries`,
    `with_entries` and `..` (`.[] | select(...)` by 30 to 40% in the benchmarks, the others by 5 to 15%).
  - `.a?`, `.[]?` and `..` do not build the message of an error they discard.
  - `range` over integers, and sorting the keys of small objects.

### Fixed

- `//=` followed directly by its operand skipped a character: `.n//=12` set `2`, and `.a//=1` did not parse.
- The message of a `delpaths` error could not be read when an earlier path of the same call had deleted a value
  (`[1,2,3] | delpaths([["a"],[0]])`): the `Message` getter threw an `InvalidOperationException`, and so did the
  run under `try`. The message now shows the value without the deleted elements, where gojq ends it at the first
  one (`array ([)`).

## [0.2.0] - 2026-12-22

### Added

- `JqFilter`: a filter from JSON text to JSON text in one call (`JqFilter.Run(filter, json)`), or compiled once and
  reused from many threads (`new JqFilter(filter, options)` with `Run` and `Enumerate`). The input can be any number
  of concatenated JSON values, such as NDJSON, and every run has its own `input`/`inputs`.
- `JqFilterOptions` with the input and output options of the gojq command: `RawOutput` (`-r`), `JoinOutput` (`-j`),
  `CompactOutput` (`-c`), `Indent` (`--indent`), `Tab` (`--tab`), `Slurp` (`-s`), `NullInput` (`-n`), `RawInput`
  (`-R`), `Args` (`--arg`) and `JsonArgs` (`--argjson`) with `$ARGS.named`, plus `AsciiOutput` (jq's `-a`).
- `JqJsonException` with the `Offset` of the error, thrown for invalid JSON by `JqValue.FromJson` and `JqFilter`
  (it was a plain `JqException` with the same message).
- System.Text.Json interop on .NET 8 and later (no new dependency; not in the netstandard assets):
  `JqValue.FromJsonElement`, `FromJsonNode`, `ToJsonElement`, `ToJsonNode`, `JqFilter.Enumerate` for `JsonElement`
  and `JsonNode`, and `JqCode.Run`, `JqQuery.Run` and `JqValue.ToJson` accept `JsonElement`, `JsonDocument` and
  `JsonNode` values. Numbers keep their literal text, so large integers survive the conversion.
- The net8.0 and net10.0 assets are marked trimmable and Native AOT compatible.
- README: a guide for moving from Devlooped.JQ and a comparison of the .NET jq libraries.
- Package icon.

### Changed

- On .NET 8 and later a `JsonElement`, `JsonDocument` or `JsonNode` passed to `Run` or `ToJson` is converted instead
  of throwing an `ArgumentException`.
- Messages for invalid JSON (`JqValue.FromJson`, `fromjson`) show a character outside ASCII as it is
  (`invalid character '한'`), like gojq built with a current Go, instead of the first byte of its UTF-8 encoding.

## [0.1.1] - 2026-12-22

### Fixed

Synced with gojq `main` at `7e9ea74` (v0.12.21 and the fixes after it):

- Large integers and floats are compared exactly, so `9007199254740993 > 9007199254740992.0` is `true` and
  `sort`, `unique`, `group_by`, `contains` and `inside` no longer treat such numbers as equal.
- Format strings are accepted in object keys, object patterns and indexing (`{@base64 "\(.a)": 1}`,
  `.@json "\(.a)"`).
- Circular module imports report `circular import of "..."` instead of overflowing the stack.
- The `search` metadata of an `import` accepts an array of paths, and replaces the search directories of the
  loader instead of being tried before them.
- A value argument no longer shadows a function of the same name: in `def x: 0; def f($x): x; f(1)` the body
  calls the outer `x`.
- Adding `null` to a number keeps the literal of an input number (`1.10` stays `1.10`).
- `transpose` treats `null` elements as empty arrays.
- `isfinite` (and `finites`) is `false` for `nan`.
- `fdim(infinite; infinite)` is `0` instead of `nan`.
- `implode` reports an error for `nan` code points.
- `@base64d` rejects characters after the padding.
- `capture`, `sub` and `gsub` keep the matched value when a group name is used more than once.
- Date functions round fractional seconds to the nearest nanosecond (`1.001 | strftime("%S.%f")` is `01.001000`).
- `strptime` accepts the zero time instant (`"0001-01-01T00:00:00Z"`).
- `delpaths` no longer writes to a shared input value, which was a data race when one value was used by
  concurrent runs.

Found in the audit for this release:

- A module importing itself through a `search` path such as `"./"` overflowed the stack and killed the process;
  search paths are now cleaned, so it is reported as a circular import.
- `JqValueException.Message` and `JqHaltException.Message` threw `exceeded max depth` for a deeply nested value.
- Values returned by a custom `IJqModuleLoader.LoadJson` are converted like `Run` inputs (`int` works, unsupported
  types throw an `ArgumentException`).
- `EnvironLoader` returning `null` or a `null` entry, `LoadInitModules` returning `null`, a `null` variable name and
  a `null` search directory caused a `NullReferenceException`.
- On .NET Framework a module name with invalid path characters threw an `ArgumentException` instead of
  `module not found`.

- Regular expressions: a quantifier after an astral character applied to half of it (`"😀😀" | test("^😀+$")` was
  `false`), and astral characters in a class did not match (`[😀]`, `[a-😀]`) or were an error (`[😀-😂]`).
- `sin`, `cos`, `tan`, `asin`, `acos`, `atan`, `atan2`, `log`, `log10` and `log2` used `System.Math` and differed
  from gojq in the last digit of many results; they now use the algorithms of the Go standard library, as do
  `sinh`, `cosh` and `tanh` (see the README for the rest).
- `@base64d` and `@urid` produced one U+FFFD for a truncated UTF-8 sequence instead of one for each invalid byte.
- `nan` had the sign bit set, so `copysign(1; nan)` was `-1`.

### Changed

- `splits`, `split/2`, `sub` and `gsub` split the string natively, and `match`, `index`, `rindex` and `indices` on
  strings count code points incrementally: linear instead of quadratic time on long strings.

## [0.1.0] - 2026-11-01

### Added

- Initial C# port of gojq: the jq lexer, parser, compiler, bytecode interpreter and builtins, with
  `JqQuery.Parse`, `JqQuery.Compile` and `JqCode.Run`, compiler options for variables, the environment,
  `input`/`inputs` and module loading, and `JqValue.FromJson`/`JqValue.ToJson`.
- Cancellation, the counterpart of gojq's `RunWithContext`: `JqCode.Run(input, cancellationToken, values)` and
  `JqQuery.Run(input, cancellationToken)` check the token before every interpreter instruction and throw
  `OperationCanceledException`, so runaway queries such as `def f: 1 + f; f` can be stopped.

### Fixed

Found in dogfooding round 1 (`docs/dogfooding/round1.md`):

- Enumerating the results of `JqCode.Run` a second time continued the first run instead of starting over
  (`results.Any()` followed by `foreach` skipped the first output).
- Deeply nested JSON, values or queries overflowed the stack and killed the process; they now throw a
  `JqException` with `exceeded max depth`.
- Unsupported input types (`int[]`, `JsonElement`, ...) made `JqException.Message` itself throw, or failed only
  during enumeration; `Run` and `ToJson` now throw an `ArgumentException` naming the type.
- Regular expressions split surrogate pairs: `.` matched half of an emoji, and empty matches were reported inside
  a pair (`gsub(""; "-")` inserted an extra `-`).
- `JqModuleLoader` loaded modules by absolute path from outside its search directories; like gojq, a module name
  is now always resolved under a search directory.
- `new JqModuleLoader(null)` threw `NullReferenceException` instead of `ArgumentNullException`.
- `JqValue.FromJson` errors read like the `fromjson` builtin (`fromjson cannot be applied to: ...`) with no
  reason; they now give the reason and offset (`invalid JSON at offset 2: invalid character '2' after top-level value`).
  The `fromjson` builtin keeps gojq's message.
- A custom `IJqModuleLoader` returning `null` from `LoadModule` caused a `NullReferenceException`; it is now
  reported as `module not found`.

[Unreleased]: https://github.com/HanJaeJoon/JqSharp/compare/v0.3.0...HEAD
[0.3.0]: https://github.com/HanJaeJoon/JqSharp/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/HanJaeJoon/JqSharp/compare/v0.1.1...v0.2.0
[0.1.1]: https://github.com/HanJaeJoon/JqSharp/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/HanJaeJoon/JqSharp/releases/tag/v0.1.0
