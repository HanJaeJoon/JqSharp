# JqSharp round 2 dogfooding findings

Target: `JqSharp 0.1.1` packed from `main` at `fbfa28f` into a local feed, against the published `JqSharp 0.1.0`
from nuget.org. The same consumer source was built four ways with a `PackageReference` (net10.0 and net48, each with
0.1.0 and 0.1.1; net48 takes the netstandard2.0 asset and System.Memory 4.6.3) and every output was saved and diffed.
The consumers were written from the README, the CHANGELOG and `round1.md` only.
Reference implementation: the gojq v0.12.21 release binary (the port follows gojq `main` at `7e9ea74`, 11 commits later).
No .NET 8 runtime on this machine, so net8.0 was not run.

The purpose of this round is regression control, not new scenarios: every difference between the two versions
has to be explained.

## Scenarios

- [x] 1. The round 1 scenarios again, as far as they are library-only (CLI-like driver, System.Text.Json interop,
  error messages, edge cases, extreme input, modules, variables, environment, API misuse, public surface dump)
- [x] 2. Common usage: 854 filters over generated realistic documents (orders, log records, a package.json-like
  config, an issues list, GeoJSON) plus variables, `$ENV`, `InputIter`, cancellation and concurrency
- [x] 3. One group of cases for every 0.1.1 CHANGELOG entry, with neighbours that must not change (291 cases)
- [x] 4. Regular expression hammer: 4,698 generated cases (2,497 with characters outside the BMP and their 2,201
  BMP twins) over `test`, `match`, `capture`, `scan`, `split/2`, `splits`, `sub`, `gsub` and the flags
- [x] 5. Timing of 35 representative filters on a 12.7 MB, 50,000-record document, 0.1.0 vs 0.1.1

---

# Verdict: 0.1.1 can ship with the fixes of this round. As packed from `fbfa28f` it had one real regression.

The general suite is clean: 1,962 cases, 168 differences between the versions on net10.0 and 169 on net48, every
one traced to a CHANGELOG entry except an error offset that depends on the stack and changes between two runs of
the same build. The public surface is identical. The regression was in the regular expression work, where the round
was aimed: `gsub("[^a-z ]"; "")`, a common cleanup filter, left U+FFFD in its output for every character outside the
BMP. It and three smaller defects of the new class translation are fixed below, and the hammer was run again on the
fixed build.

## Differences between 0.1.0 and 0.1.1

### General suite (1,962 cases per output file)

| class | net10.0 | net48 |
|---|---|---|
| intended (CHANGELOG entry) | 167 | 168 |
| regression | 0 | 0 |
| unexplained | 1 | 1 |

The unexplained one is `FromJson` of 10,000 nested arrays on a 1 MB thread: `invalid JSON at offset N: exceeded max
depth`, where N is where the stack ran out (3,361 to 3,364 on net10.0, 5,407 to 5,420 on net48). It differs between
two runs of one build, so it is not a version difference. The extra net48 case is the module name with invalid path
characters (`ArgumentException` in 0.1.0, `module not found` in 0.1.1).

Intended differences by CHANGELOG entry: exact comparison of large integers and floats 24, `null` + number literal 26,
Go math algorithms 18, format strings in keys and indexing 12, `search` metadata 12, date rounding 10, astral regexes
9, value argument shadowing 8, null results from options and loaders 7, `@base64d` padding 5, duplicate group names
5, invalid UTF-8 bytes 5, circular imports 3, cleaned search paths 3, `isfinite` 3, `implode` 3, `strptime` zero
instant 3, `nan` sign 3, `transpose` 2, `fdim` 2, deep error values 2, `LoadJson` conversion 2. The `delpaths` race
and the native `splits` are not visible in output (16,000 threaded runs agree in both versions).

Of the 122 differing cases gojq v0.12.21 can run, 0.1.1 matches gojq in 105 where 0.1.0 did not; in 14 only 0.1.0
matches, all of them `null` + number literal, a fix gojq made after v0.12.21; in 3 neither matches (`log` of a
subnormal, `sinh` and `cosh`), which the README documents.

Two intended changes are the ones most likely to be noticed by existing users:

- `import "m" as x {search: "./dir"}` no longer falls back to the directories of the loader (gojq agrees).
- `def f($a): a` is now `function not defined: a/0` unless a function `a` exists (gojq agrees).

### Regular expression hammer (4,698 cases)

| class | as packed, net10.0 / net48 | after the fixes |
|---|---|---|
| fixed to gojq's output | 797 / 796 | 827 / 827 |
| regression (0.1.0 gave gojq's output) | 16 / 16 | 1 / 1 |
| changed, neither equals gojq | 94 / 99 | 64 / 44 |

0.1.1 differs from gojq in 466 of 4,698 cases on net10.0 (0.1.0: 1,292), nearly all of them the documented .NET
regex differences. No exception other than `JqException` in any case.

## Bugs found (all fixed in this round)

Regression tests: `tests/JqSharp.Tests/GojqParityTests.cs` (11 cases).

### 1. [REGRESSION] `sub`, `gsub`, `split/2` and `splits` left half of a character behind a negated class

| filter | input | 0.1.0 and gojq | 0.1.1 as packed |
|---|---|---|---|
| `gsub("[^a-z ]"; "")` | `"hi 😀 there 𠀀!"` | `"hi  there "` | `"hi \ufffd there \ufffd"` |
| `gsub("[^\\x00-\\x7f]"; "")` | `"café 😀 ok"` | `"caf  ok"` | `"caf \ufffd ok"` |
| `split("\\W"; "g")` | `"😀a"` | `["","a"]` | `["","\ufffda"]` |

A negated class matches one UTF-16 unit, the high surrogate. 0.1.0 cut the string by code point offsets, which took
the whole character by accident of the arithmetic; the native split ported from gojq cuts at the UTF-16 match and
left the low surrogate. Fixed in `FuncSplits`: a match that ends inside a surrogate pair takes the pair. 14 hammer
cases and both long-string cases.

### 2. [BUG] A class range from the BMP into the astral planes matched half of characters above the range

`gsub("[ -😀]"; "")` on `"a 😀😁𠀀"` gave `"\ufffd\ufffd"` (gojq: `"😁𠀀"`; 0.1.0 gave `"𠀀"`, wrong in another way).
The BMP part of the translated range ran to U+FFFF and so included the surrogates. It now leaves them out.

### 3. [BUG] `[😀-\d]` was accepted

A range ending in a class escape is an error in gojq and was one in 0.1.0; the new translation read it as three
members. It is left to .NET again, which rejects it.

### 4. [polish] Regex error messages quoted the translated pattern

`test("[😀😁]\\k<a>")` reported `Invalid pattern '(?:\ufffd[\ufffd-\ufffd]|...)\k<a>'`. The message now quotes the
pattern as written (the offset in it still counts in the translated pattern).

## Not fixed

- `gsub("[𐐀]"; ...; "gi")` on `"𐐨𐐀"` replaces only `𐐀` (0.1.0 and gojq replace both; the one remaining hammer
  "regression"). 0.1.0 was right by accident, matching half of each character. .NET does not case-fold letters
  outside the BMP; now in the README.
- `test("[😀-😂]*[😀-😂]*[😀-😂]*x")` on 300 emoji takes 7.5 s on net10.0 (0.1.0 rejected the pattern). An astral class
  is an alternation, which loses the loop optimizations of .NET; the BMP twin takes 0.5 ms on net10.0 and 8.5 s on
  net48 in both versions. Now in the README. The other direction also exists: `^([😀a]+)+$` went from a 12 s
  timeout to 160 ms.
- `\p{L}` never matches characters outside the BMP, `\b` differs near non-ASCII characters, and .NET-only syntax
  (backreferences, class subtraction, `(?x)`) is accepted where gojq reports an error. Same in 0.1.0.
- .NET Framework, both versions: `"-0.0" | tonumber` is `0` (so `copysign(1; ...)` is `1`), and
  `5.2716922342837504 == 5.27169223428375` is `true`; the runtime parses and prints a few doubles one digit off.
  Now in the README.
- `fromjson` error texts differ from the gojq v0.12.21 binary in 5 cases (the wording follows the Go version gojq is
  built with). Same in 0.1.0; known from the 0.1.1 audit.

## Performance (0.1.0 vs 0.1.1, net10.0, median of 7 alternating rounds, ms)

| filter | 0.1.0 | 0.1.1 | ratio |
|---|---|---|---|
| `.` | 74 | 70 | 0.95 |
| select, length | 94 | 113 | 1.20 (0.98 on a 15-round recheck) |
| `group_by` | 373 | 322 | 0.86 |
| `sort_by` | 458 | 418 | 0.91 |
| `unique_by(.email \| ascii_downcase)` | 181 | 232 | 1.29 |
| `[paths]` | 1,044 | 1,034 | 0.99 |
| `tojson`, `fromjson` | 318 | 269 | 0.85 |
| `test` / `match` / `capture` per record | 105 / 131 / 225 | 92 / 113 / 175 | 0.88 / 0.86 / 0.78 |
| `gsub` / `sub` / `splits` / `split/2` per record | 2,717 / 392 / 298 / 548 | 590 / 175 / 104 / 113 | 0.22 / 0.45 / 0.35 / 0.21 |
| `match` g / `gsub` / `splits` / `scan` on 100,000 characters | 1,979 / 4,492 / 771 / 1,011 | 24 / 21 / 7 / 14 | 0.01 |
| `indices`, `index`, `rindex` | 9.7 | 5.8 | 0.59 |
| sort of mixed large integers and floats | 580 | 482 | 0.83 |
| trigonometry and logarithms | 347 | 297 | 0.86 |
| dates | 167 | 104 | 0.62 |
| `\|=` / `del` | 198 / 90 | 131 / 53 | 0.66 / 0.58 |
| `reduce` / `foreach` / `inputs` | 132 / 61 / 36 | 108 / 51 / 37 | 0.81 / 0.83 / 1.01 |

The machine was shared with other jobs and the spread within one version was often 2x to 5x, so only ratios far from
1 or repeated in re-runs count. Outputs of the timed filters are identical between the versions, except the count of
unique mixed numbers (49,563 vs 49,670; gojq gives 49,670, the exact comparison fix).

One slowdown was confirmed, on net48 only: `unique_by(.email | ascii_downcase)` and `group_by(.email |
ascii_downcase)` take 1.5 to 2 times as long (150-192 ms vs 85-131 ms, three runs). The same filters with
`ascii_upcase`, with plain `.email`, or `map(ascii_downcase)` alone are not slower. Likely cause, not verified by
experiment: since the sync `ascii_downcase` returns the input string itself when nothing changes (as gojq does), so
the sort keys are the strings scattered through the parsed document instead of freshly allocated neighbours, and
the comparisons lose cache locality. Not treated as blocking.

## Assets

`%TEMP%\jqsharp-dogfood-r2` holds everything: `feed` (the 0.1.1 package as packed from `fbfa28f`), `general` and
`regex` (consumer projects with their own `nuget.config` and package folders, so the unpublished 0.1.1 is not in
the machine-wide NuGet cache; `out` has the saved outputs and diffs, `outfixed` the re-run with the fixed build
copied over the 0.1.1 assemblies).
