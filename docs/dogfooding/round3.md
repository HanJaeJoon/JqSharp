# JqSharp round 3 dogfooding findings

Target: the 0.2.0 work on this branch, packed as `JqSharp 0.2.0-dogfood.1` (at `cd5aa84`) and, after the fixes,
`0.2.0-dogfood.2`, consumed from a local feed with a `PackageReference`.
The purpose of this round is API usability, not jq semantics: the consumer had the README, the XML documentation
file of the package and compiler errors, and did not open the library source.
Reference for outputs: the gojq v0.12.21 release binary (the port follows gojq `main` at `7e9ea74`, 11 commits later).
Devlooped.JQ was not installed (the "before" code of the migration was written from its documented API and not
compiled), and JQLite was neither downloaded nor run.

## Scenarios

- [x] 1. Migration from Devlooped.JQ: a service class with 8 calls (plain, raw, compact, slurp, null input with
  `Args`, `ArgsJson`, a failing filter read from `ExitCode`/`StandardError`, trimmed output) ported with the README's
  migration section only. net8.0
- [x] 2. `JsonElement` / `JsonNode` pipeline on net8.0 and net10.0: 27 checks (disposed input documents, `1.10`,
  integers above 2^53 and above `long`, `JsonSerializer`, mutated `JsonNode` outputs, a `JsonElement` variable value,
  20,000 `Parallel.For` runs on one filter)
- [x] 3. NDJSON: 50,000 lines (5.9 MB) with a reused filter, `Slurp`, `NullInput` with `reduce inputs`, `RawInput`,
  a malformed line in the middle, runaway filters with a 500 ms token
- [x] 4. net48 consumer: the string API, and what the System.Text.Json members look like there
- [x] 5. 85 option, filter and input combinations run against gojq
- [x] 6. Recheck of every finding and every README snippet on `0.2.0-dogfood.2`

---

# Verdict: 0.2.0 can ship with the fixes of this round.

All four consumers were written and ran. The migration table covered every call, and its notes on the `RawOutput`
default, the argument order and trimming each prevented a real mistake. Number literals survived everywhere (text,
`JsonElement`, `JsonNode`, net48), outputs stayed valid after the input document was disposed, and one filter shared
by 20,000 parallel runs gave no error. What the round found was at the edges of the new API: what a plain `halt`
does, how a caller tells bad input from a failing filter, an initializer that did not compile, and README advice
that promised more than a `CancellationToken` can do.

## Findings and what was done

| # | Finding | Result |
|---|---|---|
| 1 | [DOCS] The README told users to bound untrusted filters with a `CancellationToken`, but `test("(a*)*b")` on 39 `a`s ignored a 500 ms token (still running after 8 s), and `def f: 1 + f; f` reached 2.4 GB within a 2 s token | Documented: a builtin is not interrupted, memory is not limited, and `REGEX_DEFAULT_MATCH_TIMEOUT` set before the first regex bounds the regex (verified on net8.0, net10.0, net48) |
| 2 | [API] `JqFilter.Run("1, halt", "0")` threw `halt error: null` and lost the `1`; gojq prints `1` and exits 0 | Fixed: `JqFilter` ends normally on `halt` and keeps the outputs. `halt_error` still throws. 12 `halt` filters match gojq |
| 3 | [API] The position of invalid JSON was only in the message, and the exception type was internal, so bad input and a failing filter could not be told apart | Fixed: public `JqJsonException` with `Offset`, from `JqFilter` and `JqValue.FromJson` |
| 4 | [DOCS] No example set `Args`; `Args = new() { ["x"] = "1" }` failed with CS0144 because the property was an `IDictionary` | Fixed: the properties are `Dictionary<string, string>`, and the README has an example |
| 5 | [BUG] Invalid JSON messages showed the first UTF-8 byte of a non-ASCII character (`invalid character 'í'` for `한`, `'ï'` for a byte order mark) | Fixed: the character is quoted whole and a byte order mark as `'\ufeff'`, as the gojq binary does. Older Go versions printed the byte, which the port had followed |
| 6 | [DOCS] Nothing said that the variables of a `JqFilter` are fixed when it is created | Documented, with the `JqCompilerOptions.Variables` example for per-run values |
| 7 | [API] `JqCode.Run` takes a `JsonDocument`, `JqFilter.Enumerate` does not, and `JqFilter.Run` takes no System.Text.Json type | Not changed: `.RootElement` and `Enumerate(element)` cover it, and the README states which types each takes |
| 8 | [DOCS] Lazy outputs given to `JsonSerializer` fail after a part was written | Documented (`ToList()` first) |
| 9 | [DOCS] On net48 `JqCode.Run(JsonElement)` compiles and throws `ArgumentException` | Documented |
| 10 | [DOCS] `(long)code.Run(doc).Single()` throws when the number passed through unchanged (`JsonNumber`) | Documented |

Regression tests for 2 to 5 are in `tests/JqSharp.Tests/JqFilterTests.cs`.

## Recheck on `0.2.0-dogfood.2`

No regression: every consumer that compiled still compiles, and every output change is explained by fixes 2 to 5.
All 9 C# snippets of the README compile unchanged on net8.0 and net10.0 and print what their comments say.
Against gojq, 72 of the 85 combinations are identical (71 before). The other 13 are the form of JSON error locations
(gojq prints the line with a caret), `halt_error` (an exception instead of standard error and an exit code) and the
documented stop at the first error.

New, smaller findings of the recheck:

- Invalid JSON read through `inputs` is a `JqValueException` (`error: invalid JSON at offset 4: ...`) and not a
  `JqJsonException`, because `inputs` rethrows with `error`, as in gojq. `input` gives the `JqJsonException`. Now in the README.
- Invalid `JsonArgs` text is a plain `JqException` (`invalid json: $x: ...`). The README said "invalid JSON text";
  it now says "invalid JSON input".

## Not fixed

- `JqJsonException.Offset` is where the decoder stopped, which for a truncated literal or a bad `\u` escape is the
  start of the token and not the offending character (`[1, tru` gives 4 where gojq marks 7). Same as the offset in
  the `FromJson` message since 0.1.0.
- A runtime error does not say which input record it came from. The README suggests one `Run` per line when that matters.
- Cancellation does not reach inside a builtin (finding 1), and nothing limits memory.
- Not run: ASP.NET Core, a published trimmed or Native AOT app (only the analyzers, which report no warnings).

## Measurements (scenario 3, net8.0 Release, one run each, not a benchmark)

| Work on 50,000 lines | Time | Allocated |
|---|---|---|
| select over the whole text, `Enumerate` | 228 ms | 149 MB |
| select per line, `File.ReadLines`, reused filter | 169 ms | 175 MB |
| the same with PLINQ | 50 ms | 175 MB |
| aggregate, `Slurp` + `group_by` | 437 ms | 84 MB |
| aggregate, `NullInput` + `reduce inputs` | 139 ms | 122 MB |
| `RawInput`, one string per line | 26 ms | 105 MB |

Runaway filters with a 500 ms token: `def f: 1 + f; f`, `def f: f; f`, `[range(infinite)]`, `last(repeat(1))` and a
3,000,000-item `map | sort` stopped at 501 to 513 ms; `"x" * 1000000000 | length` at 1.9 s.

## Assets

`%TEMP%\jqsharp-dogfood-r3` holds everything: `feed` (both packages), `consumers` (the projects, with their own
`nuget.config` and package folder), `findings.md` and `recheck.md` (the consumer's reports) and `recheck-logs`.
