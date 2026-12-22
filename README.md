# JqSharp

[![NuGet](https://img.shields.io/nuget/v/JqSharp)](https://www.nuget.org/packages/JqSharp)
[![NuGet Downloads](https://img.shields.io/nuget/dt/JqSharp)](https://www.nuget.org/packages/JqSharp)
[![Build](https://github.com/HanJaeJoon/JqSharp/actions/workflows/nuget-publish.yml/badge.svg)](https://github.com/HanJaeJoon/JqSharp/actions/workflows/nuget-publish.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

JqSharp is a pure C# implementation of the [jq](https://github.com/jqlang/jq) JSON filter language.
It is a port of [gojq](https://github.com/itchyny/gojq) by itchyny: the lexer, parser, compiler, bytecode
interpreter and builtins follow gojq file by file, and the error messages are the same as gojq's.
The port follows gojq `main` at [`7e9ea74`](https://github.com/itchyny/gojq/commit/7e9ea74) (2026-12-22,
11 commits after v0.12.21), so it includes fixes made since that release.
It has no dependencies except System.Memory on netstandard2.0. The System.Text.Json support on .NET 8 and later uses
the framework's own assembly, and the .NET 8+ assets are trimmable and Native AOT compatible.

Targets `netstandard2.0`, `netstandard2.1`, `net8.0`, and `net10.0`.

``` c#
using JqSharp;

string names = JqFilter.Run(".items[] | select(.price > 10) | .name", json); // "b"
```

## Installation

``` bash
dotnet add package JqSharp
```

## Usage

### JSON text in, JSON text out

`JqFilter.Run(filter, json)` compiles the filter, runs it and returns the outputs as one string, separated by `\n`.
To run a filter more than once, create a `JqFilter`: it is compiled once, and one instance can be used from many
threads.

``` c#
using JqSharp;

JqFilter filter = new(".user | {name, admin: (.roles | index(\"admin\") != null)}",
    new JqFilterOptions { CompactOutput = true });

string output = filter.Run("{\"user\": {\"name\": \"kim\", \"roles\": [\"admin\"]}}");
// {"admin":true,"name":"kim"}
```

The input is any number of JSON values one after another, so NDJSON and concatenated documents work as they do with
`jq`. `Enumerate` returns the outputs one by one, lazily, instead of as one string:

``` c#
JqFilter errors = new("select(.level == \"error\") | .msg", new JqFilterOptions { RawOutput = true });

foreach (string msg in errors.Enumerate(File.ReadAllText("app.ndjson")))
{
    Console.WriteLine(msg);
}
```

Variables are given as options. `Args` and `JsonArgs` are dictionaries of names without the `$`:

``` c#
JqFilterOptions options = new()
{
    Args = { ["user"] = "kim" },      // --arg user kim: $user is the string "kim"
    JsonArgs = { ["min"] = "10" },    // --argjson min 10: $min is the number 10
};
string output = JqFilter.Run(".items[] | select(.owner == $user and .price >= $min)", json, options);
```

Their values are fixed when the `JqFilter` is created. For a compiled filter with values that change from run to
run, use `JqCompilerOptions.Variables` (see [below](#values-and-compiled-queries)).

`JqFilterOptions` has the options of the gojq command:

| Option | Command line | Meaning |
|---|---|---|
| `RawOutput` | `-r` | Strings are output as their text, not as JSON strings. |
| `JoinOutput` | `-j` | Like `RawOutput`, and `Run` puts nothing between the outputs. |
| `AsciiOutput` | `-a` (jq) | Characters outside ASCII are escaped as `\uXXXX`. |
| `CompactOutput` | `-c` | No line breaks or indentation. The default is an indentation of 2 spaces, as on the command line. |
| `Indent` | `--indent n` | Spaces per level, 0 to 9. As in gojq, 0 keeps the line breaks. |
| `Tab` | `--tab` | One tab per level. |
| `Slurp` | `-s` | All the inputs become one array. With `RawInput`, the whole text becomes one string. |
| `NullInput` | `-n` | The filter runs once with `null`; `input` and `inputs` read the inputs. |
| `RawInput` | `-R` | Each line is a string input. |
| `Args` | `--arg name value` | String variables (`$name`, `$ARGS.named`). |
| `JsonArgs` | `--argjson name json` | Variables given as JSON text. |
| `ModuleLoader`, `EnvironLoader` | | As in `JqCompilerOptions` below. The environment is not visible by default. |

Object keys are always sorted, as in gojq, so there is no `--sort-keys` option. `Run` does not end the string with a
newline. The first error throws where the command would print it and go on with the next input: a `JqJsonException`
with the `Offset` in the text for invalid JSON input, another `JqException` when the filter fails (see the exceptions
below). `Enumerate` gives the outputs produced before the error; to know which record of an NDJSON file failed, or
to skip it, call `Run` once for each line. Invalid JSON read by `inputs` is a `JqValueException` with the same message,
since `inputs` passes the error through `error` (as in gojq); invalid `JsonArgs` text is a plain `JqException`.
`halt` ends the run without an error. `Run` and `Enumerate` take a
`CancellationToken`.

### System.Text.Json (.NET 8 and later)

`JqFilter.Enumerate` also takes a `JsonElement` or a `JsonNode` and returns the outputs as the same type:

``` c#
using System.Text.Json;
using JqSharp;

using JsonDocument document = JsonDocument.Parse(json);
JqFilter filter = new(".items[] | select(.price > 10)");

foreach (JsonElement item in filter.Enumerate(document.RootElement))
{
    Console.WriteLine(item.GetProperty("name").GetString());
}
```

`JqValue.FromJsonElement`, `FromJsonNode`, `ToJsonElement` and `ToJsonNode` convert single values, and `JqCode.Run`
accepts a `JsonElement`, `JsonDocument` or `JsonNode` as input or variable value. The outputs do not depend on the
input document, so they stay valid after it is disposed. The outputs of `Enumerate` are lazy, so a failing filter
throws while they are read: call `ToList()` first when a consumer such as `JsonSerializer` must not see a part of
the outputs.

Numbers keep their literal text in both directions, exactly as with JSON text input: `100000000000000000000001` and
`1.10` come out as they went in, and arithmetic follows jq (integers are exact at any size, other numbers are
doubles). An integer result outside the range of `long` is still a JSON number: `GetInt64` fails on it, but
`GetRawText`, `GetDecimal` (within its range) and `BigInteger.Parse(element.GetRawText())` work. As in jq, a `nan`
result becomes `null` and an infinite one the largest finite double. A `JsonNode` input can be nested up to 1000
levels.

These members are not in the `netstandard2.0` and `netstandard2.1` assets, which .NET Framework and .NET 6 projects
use. There `JqCode.Run` still compiles with a `JsonElement` (its parameter is `object?`) and throws an
`ArgumentException`; pass `element.GetRawText()` to the text API instead.

### Values and compiled queries

`JqFilter` is built on the API that follows gojq's library, which works on values instead of text:

``` c#
using JqSharp;

JqQuery query = JqQuery.Parse(".items[] | select(.price > 10) | .name");
JqCode code = query.Compile();

object? input = JqValue.FromJson("{\"items\": [{\"name\": \"a\", \"price\": 5}, {\"name\": \"b\", \"price\": 20}]}");
foreach (object? value in code.Run(input))
{
    Console.WriteLine(JqValue.ToJson(value)); // "b"
}
```

Values are `null`, `bool`, numbers (`long`, `double`, `BigInteger`, or `JsonNumber`, which keeps the literal text of a
decoded JSON number), `string`, `List<object?>` for arrays and `Dictionary<string, object?>` for objects. Other
primitive numbers passed as input (`int`, `float`, ...) are converted; any other type (`int[]`, `DateTime`, ...)
throws an `ArgumentException`. Outputs can share arrays and objects with the input and with constants of the query,
so copy a value before changing it. Enumerating the results of `Run` again runs the query again.
A number that comes from JSON text and reaches the output unchanged is a `JsonNumber` (parse its `Value`), while a
computed one is a `long`, `double` or `BigInteger`, so do not cast an output to `long` directly; with `JqFilter`
or `ToJsonElement` the question does not come up.

Variables whose values change from run to run are declared when compiling and passed to `Run` in the same order:

``` c#
JqCode byPrice = JqQuery.Parse(".items[] | select(.price >= $min)")
    .Compile(new JqCompilerOptions { Variables = ["$min"] }); // with the $, unlike JqFilterOptions.Args

foreach (object? value in byPrice.Run(input, 10)) { /* ... */ }
```

Errors are `JqException`s: `JqParseException` for syntax errors, `JqValueException` for `error/1` (with the value),
`JqHaltException` for `halt` and `halt_error` (`JqFilter` ends normally on `halt`), `JqJsonException` for invalid
JSON input. Compile errors are thrown by `Compile` (and the `JqFilter`
constructor), runtime errors while enumerating the results. Exceptions thrown by `EnvironLoader`, `InputIter` and
module loaders propagate unchanged.

To bound a query that may not finish (like `def f: 1 + f; f` from an untrusted user), pass a `CancellationToken`,
the counterpart of gojq's `RunWithContext`. The token is checked before every interpreter instruction, and
enumeration throws an `OperationCanceledException` once it is canceled:

``` c#
using CancellationTokenSource cts = new(TimeSpan.FromSeconds(1));
foreach (object? value in code.Run(input, cts.Token)) // or code.Run(input, cts.Token, variableValues)
{
    // ...
}
```

Cancellation does not interrupt a single builtin. In particular a regular expression that backtracks without end
(`test("(a*)*b")` on a long run of `a`) keeps running after the token is canceled, and memory is not limited
(`def f: 1 + f; f` can allocate gigabytes before a timeout of a few seconds). For filters from untrusted users, also
set a process-wide regex timeout before the first regular expression is used
(`AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(1))`; the
`RegexMatchTimeoutException` is not a `JqException`) and run them where memory is limited.

`JqCompilerOptions` provides:

- `Variables`: names of variables (like `$x`) whose values are passed to `Run`.
- `EnvironLoader`: the environment for `$ENV` and `env` (not visible by default).
- `InputIter`: the values `input` and `inputs` read.
- `ModuleLoader`: an `IJqModuleLoader` for `import` and `include`; `JqModuleLoader` loads modules from directories.

## Migrating from Devlooped.JQ

[Devlooped.JQ](https://www.nuget.org/packages/Devlooped.JQ) runs the jq executable as a process; JqSharp interprets
the filter in-process. A call like `await JQ.ExecuteAsync(json, query)` becomes:

``` c#
string output = JqFilter.Run(query, json, new JqFilterOptions { RawOutput = true });
```

Note the argument order (filter first), that the call is synchronous, and that `RawOutput` is off by default here
while `JqParams.RawOutput` defaults to `true`.

| `JqParams` | `JqFilterOptions` |
|---|---|
| `Json`, `Query` | the `json` and `filter` arguments |
| `RawOutput` (default `true`) | `RawOutput` (default `false`) |
| `CompactOutput` | `CompactOutput` |
| `JoinOutput` | `JoinOutput` |
| `AsciiOutput` | `AsciiOutput` |
| `Indent` | `Indent` (0 keeps the line breaks; use `CompactOutput` for jq's `--indent 0`) |
| `Tab` | `Tab` |
| `SortKeys` | not needed: keys are always sorted |
| `Slurp` | `Slurp` |
| `NullInput` | `NullInput` |
| `Args` | `Args` |
| `ArgsJson` | `JsonArgs` |
| `SlurpFiles`, `RawFiles` | none: read the file and pass its text in `JsonArgs` or `Args` |
| `ColorOutput`, `MonochromeOutput` | none: the output has no colors |
| `ExitStatus` | none: there is no exit code |
| (none) | `RawInput` (`-R`) |

Other differences to check when moving:

- Errors. `JQ.ExecuteAsync` reports a failing filter or invalid JSON through `JqResult.ExitCode` and
  `StandardError`; JqSharp throws a `JqException` (`JqJsonException` for invalid input,
  `JqHaltException.ExitCode` for `halt_error`). `halt` ends the run without an error, as exit code 0 does.
- Output. Both return all outputs in one string without a newline at the end. Devlooped.JQ trims the whole output,
  JqSharp adds nothing to it, so a raw string output that starts or ends with white space keeps it here.
- Language. The filter runs with gojq's semantics, not jq's: see
  [the differences listed by gojq](https://github.com/itchyny/gojq#differences-from-jq) (sorted keys, exact large
  integers, no `keys_unsorted` or `input_line_number`, ...) and the section below.
- Environment. `$ENV` and `env` are empty unless `EnvironLoader` is set.

## Alternatives

Facts from each project's README and nuget.org page, checked on 2026-12-22. They change; follow the links.

| | JqSharp | [Devlooped.JQ](https://www.nuget.org/packages/Devlooped.JQ) | [JQLite](https://www.nuget.org/packages/JQLite) | [Lokad.Jq](https://www.nuget.org/packages/Lokad.Jq) |
|---|---|---|---|---|
| Version checked | 0.2.0 | 1.8.1.1 | 1.0.2 | 0.2.0 |
| How it runs | in-process interpreter | the jq executable as a process | in-process interpreter | in-process runtime; the caller supplies I/O through `IJqHost` |
| Language | gojq (`main` at `7e9ea74`) | jq (the bundled binary) | "the profile of jq 1.8" | jq 1.8.2; "compatibility with upstream jq is incomplete" |
| Target frameworks | netstandard2.0, netstandard2.1, net8.0, net10.0 | netstandard2.0, net6.0, net8.0 | net8.0 | net10.0 |
| Dependencies | none (System.Memory on netstandard2.0) | CliWrap | none | none |
| License | MIT | MIT | source MIT; the package comes with an Open Source Maintenance Fee agreement for users who generate revenue with it | MIT |
| Input and output | JSON text, `JsonElement`, `JsonNode`, or .NET values | JSON text | `JsonElement` | UTF-8 JSON through the host's descriptors |
| Call style | synchronous, `CancellationToken` | `async`, no `CancellationToken` | synchronous, and `async` over `IAsyncEnumerable<JsonElement>` | `async`, `CancellationToken` |
| Platforms | any .NET runtime | Linux (AMD64, ARM64), macOS (AMD64, ARM64), Windows (AMD64, i386) | .NET 8 or later | .NET 10 |
| Numbers | integers exact at any size, others double, literals kept | as jq | doubles | not stated |
| `input` / `inputs` | yes | yes (jq) | no | not stated |
| Trimming / Native AOT | yes on .NET 8+ | not stated | yes | not stated |

## Differences from gojq

- The first runtime error ends the enumeration; gojq's iterator can continue after an error.
- Regular expressions use .NET `System.Text.RegularExpressions` instead of Go's RE2, so rare syntax and error
  messages differ (`\d`, `\w`, `\s` and `$` follow .NET rules). `.`, literals and positive classes match a whole code
  point as in RE2, but negated classes such as `[^a]` or `\W` can match half of a surrogate pair (`match` then
  reports `"\ufffd"`; `sub`, `gsub`, `split/2` and `splits` take the whole code point), and `\p{L}` and other Unicode
  classes never match characters outside the BMP. POSIX classes (`[[:alpha:]]`) are not supported and do not report an
  error, case-insensitive matching uses .NET case folding (`s` does not match `\u017f`, and letters outside the BMP
  are not folded), and a capture group inside a repetition reports its last iteration as .NET does
  (`"aa" | match("(a*)*")`). The engine backtracks, so a pattern like `(a*)*b`, or several adjacent repetitions of a
  class with characters outside the BMP, can take exponential or cubic time where RE2 is linear.
- `exp`, `exp10`, `pow`, `sinh`, `cosh` and `tanh` can differ from gojq in the last digit: gojq uses the assembly `exp`
  of the Go runtime on amd64. On subnormal numbers `log` gives the exact result, where gojq on amd64 does not.
- On .NET Framework the runtime parses and prints a few doubles differently: `-0.0` in JSON text is read as `0`,
  and some 17-digit numbers differ in the last digit.
- Recursion over values and queries runs on the .NET thread stack, so very deep nesting fails with
  `exceeded max depth`: about 700 to 5,000 levels on a 1 MB stack, depending on the operation and the runtime
  (gojq accepts JSON up to 10,000 levels). Run on a thread with a larger stack for deeper data.
- Strings are .NET strings and cannot hold invalid UTF-8: the bytes gojq keeps in binary strings (from `@base64d` or
  `@urid` on data that is not UTF-8) become U+FFFD, so `"%FF" | @urid | @uri` gives `"%EF%BF%BD"` where gojq gives
  `"%FF"`. Lone surrogates in input strings are read as U+FFFD.
- `%Z` in `strflocaltime` prints a numeric zone name (like `+09`) since .NET does not expose zone abbreviations.
- Not ported: the gojq command line program itself (`JqFilter` has its input and output options, but not `debug`,
  `stderr`, `input_filename`, colors, file arguments, YAML, `--stream` and `--seq`), and custom functions
  (`WithFunction`, `WithIterFunction`).

## Tests

The tests run the data-driven suite of gojq (`cli/test.yaml`, converted to `tests/JqSharp.Tests/testdata/cli-cases.jsonl`)
through the library, plus the examples of gojq's `query_test.go`, `compiler_test.go`,
`compare_test.go`, `encoder_test.go` and `preview_test.go`, and the module cases of `cli/test.yaml` that need library
paths (`ModuleLoaderTests`). Cases that need the command line program are listed in `CliCaseTests.SkippedCases` with the reason.

## License

MIT. JqSharp is derived from gojq, Copyright (c) 2019-2026 itchyny, also under the MIT license; see [LICENSE](LICENSE).
The math functions are ported from the Go standard library (BSD license), and `strftime`/`strptime` from
[timefmt-go](https://github.com/itchyny/timefmt-go) (MIT).
