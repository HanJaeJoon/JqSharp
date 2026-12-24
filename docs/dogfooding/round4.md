# JqSharp round 4 dogfooding findings

Target: the 0.3.0 work in the working tree on top of `f4d4df0` (custom functions, `MaxSteps`, `RegexMatchTimeout`,
cancellation inside a regular expression, `Enumerate(JsonDocument)`, the performance changes), packed as
`JqSharp 0.3.0-dogfood.1` and, after the fixes, `0.3.0-dogfood.2`, consumed from a local feed with a
`PackageReference`.
The consumer had the README, the XML documentation file of the package and compiler errors, and did not open the
library source. Reference for outputs: the gojq v0.12.21 release binary, and JqSharp 0.2.0 from nuget.org for the
regression sweep. JQLite was neither downloaded nor run.
Machine: Windows 11, 12 logical CPUs, .NET 10.0.13, .NET 8.0.34, .NET Framework 4.8.

## Scenarios

- [x] 1. Custom functions: 414 checks on net10.0. 5 single-output and 3 iterator functions over JSON text,
  `JsonElement` and `JqCode`; 34 return values, 7 thrown exceptions, 24 builtin-like names, 15 odd names, 40
  filters with paths, `reduce`, `limit`, `label` and `|=`
- [x] 2. Untrusted filters: 165 hostile filters with a 2 s token, `MaxSteps` 10,000,000 and `RegexMatchTimeout`
  500 ms; 30 oversized filters; 26 slow builtins; 147,004 generated builtin and operator calls checked for
  exceptions that are not a `JqException`; 16 threads for 5 s on one limited `JqFilter`
- [x] 3. `JsonDocument` and System.Text.Json: 47 checks on net8.0 and net10.0, and 51,285 filter/input pairs compared
  between text and `JsonDocument` input (0 differences)
- [x] 4. net48 consumer: 37 checks with the same source as net10.0, and the whole of scenario 5
- [x] 5. Regression sweep against 0.2.0: 51,373 filter/input pairs (11,373 written or cross-product, 40,000 random
  filters with a fixed seed) on net10.0 and net48, plus 12,600 regex pairs on net10.0
- [x] 6. README: the 4 C# snippets on the new features and the `JsonDocument` one
- [x] 7. Recheck on `0.3.0-dogfood.2` (by the author, not by the blind consumer): scenarios 3 and 5 and the checks
  of scenario 1 that do not add an invalid name

---

# Verdict: 0.3.0 can ship with the fixes of this round.

No regression against 0.2.0: 0 differences in outputs, partial outputs before an error, or messages on 51,373 pairs
on both runtimes and on 12,600 regex pairs. No limit could be caught or swallowed by a filter (`try`, `?`, `//`,
`label`, `first`, recursion through `try`), a shared limited `JqFilter` gave 0 wrong results on 16 threads, and the
same `JqFilter` works after a limit. The round found two bugs that 0.2.0 has too, and a README that promised more
than the limits deliver: single steps that no protection interrupts, and a `round` example that broke on ordinary
input.

## Findings and what was done

| # | Finding | Result |
|---|---|---|
| 1 | [BUG, also 0.2.0] `//=` swallowed the character after it: `.n//=12` set `2` silently, `.a//=1` did not parse | Fixed in the lexer. 8 forms match gojq |
| 2 | [BUG, also 0.2.0] After `delpaths` deleted one path and failed on the next (`[1,2,3] \| delpaths([["a"],[0]])`), reading `Message` threw `InvalidOperationException`, and under `try` the run threw it | Fixed: the placeholders of the deleted values are removed before the error is made. The message shows the value without them (`array ([2,3])`); gojq ends it at the placeholder (`array ([)`) |
| 3 | [API] A number inside an array or object argument is a `JsonNumber` when it comes from the input, with no public conversion | Added `JsonNumber.ToNumber()` |
| 4 | [API] The `ArgumentException` for an unsupported return value did not name the function, and the stack trace has no frame of the delegate | Fixed: `the function d returned an unsupported value: ...`, with the original as inner exception |
| 5 | [API] With `RegexMatchTimeout` longer than the deadline, a canceled token is seen only at the timeout (999 ms with a 200 ms deadline) | Not changed: slicing the match as without a timeout would make the limit itself up to 2.5 times later. Documented: choose a timeout no longer than the delay accepted after a cancel |
| 6 | [API] `JqLimitException` has no property for which limit was hit | Not changed; the messages differ |
| 7 | [API] A custom function cannot see the `CancellationToken` of the run | Documented (README and XML docs): the run goes on until the delegate returns |
| 8 | [API] The enumerator of an `AddIterFunction` function is not disposed when the run ends early (`break` in the caller, a limit, cancellation, an error, `first`) | Documented in full; the README had only the case where the filter stops reading |
| 9 | [API] `JqException` had no constructor with an inner exception | Added `JqException(string, Exception)` |
| 10 | [API] Names a filter can never call (`a-b`, `""`, `1a`, `$x`, `and`) were accepted silently | Fixed: `AddFunction` and `AddIterFunction` throw an `ArgumentException` unless the name is an identifier that is not a keyword |
| 11 | [API] `Enumerate(input: null)`, a `JsonNode` null in 0.2.0, became ambiguous (CS0121) | Fixed: the parameter of the `JsonDocument` overload is named `document`. `Enumerate(null)` was ambiguous in 0.2.0 already (`string` and `JsonNode`) |
| 12 | [DOCS] "A regular expression is the one builtin that can run practically forever" is wrong: `reduce range(21) as $i (7;.*.) \| tostring` ran 86.7 s past a 1 s deadline with every protection set | Documented: the sentence is gone, and the limits section lists the slow single steps (integer to text, `indices`, array subtraction, `jn`) and advises a separate process |
| 13 | [DOCS, also 0.2.0] Parsing and compiling are covered by no limit; `.` with 40,000 `?` allocates about 600 MB | Documented: limit the length of the filter text |
| 14 | [DOCS] `OutOfMemoryException` as an outcome was not mentioned | Documented |
| 15 | [DOCS] The README `round` function ended the run on `round(1.0)`, big integers and strings | Fixed: the example tests the types, clamps the digits and throws a `JqException`; the text says a whole number can be a `double` |
| 16 | [DOCS] Nothing said a custom function must not change its input or arguments (a constant of the filter grew from run to run) | Documented (README and XML docs) |
| 17 | [DOCS] A token that is never canceled makes a regex match of more than 100 ms 2 to 4 times slower | Documented, with `RegexMatchTimeout` as the way out |
| 18 | [DOCS] The memory guide for `MaxSteps` was not the worst case (`def f: f,f; f`: 432 to 540 MB at 10,000,000 steps) | Documented: 180 to 500 MB |
| 19 | [DOCS] XML docs missed `JqLimitException` on the static `JqFilter.Run`, `Enumerate` and `JqCode.Run`, and the `ArgumentException` of `AddFunction` | Fixed |

Regression tests for 1 to 4, 9 and 10 are in `tests/JqSharp.Tests/DogfoodRound4Tests.cs`, for 11 in
`SystemTextJsonTests.cs`, and for 15 in `CustomFunctionTests.cs`.

## Recheck on `0.3.0-dogfood.2`

- Scenario 5 on net10.0: 27 of the 51,373 pairs differ from 0.2.0, and all are the two fixes (18 are
  `try (.[]//=1) catch .`, 9 are `try delpaths([["a"],[0]]) catch .`).
- Scenario 3 on net8.0 and net10.0: the only change is the parameter name in the `ArgumentNullException` for a null
  `JsonDocument` (`document`).
- Scenario 1: the consumer stops where it adds a function named `reduce`, which is now an `ArgumentException`
  (finding 10); the second part (64 checks) runs as before, with the new message of finding 4.
- Scenarios 2, 4 and 6 and the net48 sweep were not run again.

## Not fixed

- Findings 5 to 8 (see the table): a property for the kind of limit, the token for custom functions and disposing
  open enumerators at the end of a run are candidates for a later version.
- A single slow step (finding 12) is still not interrupted, and big integers have no size limit.
- `tojson` on an array nested 3,000 deep gives `6000` or `exceeded max depth` from run to run on the same build:
  the depth limit is the free stack space, which depends on how far the JIT has optimized. Seen in the recheck
  (1 pair of 51,373, in one of three runs); 0.2.0 has the same check.
- `[limit(1;.[]?)]=1` on `[]` is `invalid path against: array ([])` where gojq outputs `1`, because gojq treats any
  two empty arrays as the same path. Same in 0.2.0.
- The 0.2.0 against 0.3.0 benchmark comparison was run after this round, on a quiet machine (2026-12-24,
  `benchmarks/JqSharp.Benchmarks`, default job, mean time of 0.3.0 as a share of 0.2.0 on net10.0 / net48):
  `SortBy` 33% / 30%, `Select` 60% / 71%, `Sort` 77% / 86%, `GroupBy` 85% / 83%, `UniqueBy` 89% / 84%,
  `Regex` 85% / 97%, `Strings` 87% / 91%, `Reduce` 89% / 89%, `Paths` 89% / 84%, `Entries` 90% / 96%,
  `Update` 96% / 92%, `TextSelectNdjson` 98% / 98%, `Compile` 104% / 98%, `TextIdentity` 100% / 106%.
  - `unique_by` and `group_by` are 1.6 times slower on net48 than on net10.0, like every other benchmark (1.2 to
    2.0 times): it is the runtime, not a slow path of these builtins.
  - `TextIdentity` on net48 is the one regression, measured twice (48.6 and 49.2 ms against 45.7 and 45.8 ms). The
    cause is the parsed value cached in `JsonNumber`, which makes each number 8 bytes larger: without the field
    the benchmark takes 45.2 ms and allocates what 0.2.0 does. Kept, as the price of the faster sorts.

## Measurements (net10.0 unless noted, from the consumer)

Time from start to `OperationCanceledException`, `test("(a*)*b")` on 50 `a`, no `RegexMatchTimeout`:

| Deadline | net10.0 | net48 |
|---|---|---|
| 200 ms | 310 to 353 ms | 313, 314 ms |
| 1000 ms | 1522 to 1540 ms | 1528, 1531 ms |
| 3000 ms | 3139 to 3141 ms | 3139, 3141 ms |

Outcomes of the hostile filters (2 s token, `MaxSteps` 10,000,000, `RegexMatchTimeout` 500 ms):

| Group | Outcome | Time | Memory |
|---|---|---|---|
| Recursion, `repeat`, `range(infinite)`, `until`, `while`, `reduce range(1e9)` | step limit | 36 to 395 ms, `[range(infinite)]` 1159 ms | up to 504 MB |
| Swallowing the limit with `try`, `?`, `//`, `label`, `limit`, `first` | step limit, never swallowed | 143 to 276 ms | 13 to 360 MB |
| 28 catastrophic regex filters | regex limit, never swallowed | 487 to 510 ms | 0 MB |
| `"x"*1e9`, a string doubled 40 times, `.[536870911]=1` | `OutOfMemoryException` in the host | up to 2.7 s | up to 1.9 GB |
| Values nested 100,000 deep (`tojson`, `flatten`, `sort`, `==`, `setpath`, `fromjson`) | `exceeded max depth` | 5 to 55 ms | up to 12 MB |
| `[paths]` on 20,000 levels, `tostream` on 100,000 levels | canceled by the token | 2010, 2060 ms | 838, 309 MB |

`.[] | select(.price > 500) | {name}` took 30 steps for each element. 16 threads on one limited `JqFilter` for 5 s:
1434 correct results, 666 step limits, 709 regex limits, 672 filter errors, 0 wrong.

## Assets

`%TEMP%\jqsharp-dogfood-r4` holds everything: `feed` (both packages), `consumers` (`s0` to `s6`, with their own
`nuget.config` and package folder), `findings.md` (the consumer's report) and the outputs of the sweeps
(`old.txt` for 0.2.0, `new.txt` for dogfood.1, `new2.txt` to `new4.txt` for dogfood.2). The `s2*` consumers allocate
several GB on purpose; the consumer ran them with `DOTNET_GCHeapHardLimit`.
