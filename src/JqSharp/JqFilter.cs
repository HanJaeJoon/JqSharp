#if NET8_0_OR_GREATER
using System.Text.Json;
using System.Text.Json.Nodes;
#endif

namespace JqSharp;

/// <summary>
/// A jq filter from JSON text to JSON text, with the input and output options of the gojq command.
/// </summary>
/// <remarks>
/// <para>
/// The input text is any number of JSON values, one after another (such as NDJSON), and the filter runs once for each.
/// <c>input</c> and <c>inputs</c> read from the same sequence. Every run has its own inputs, so one instance is
/// thread-safe and can be reused.
/// </para>
/// <para>
/// The first error ends the run: a <see cref="JqJsonException"/> for invalid JSON, another <see cref="JqException"/>
/// for a failing filter, <see cref="JqHaltException"/> for <c>halt_error</c>. The command prints an error of the filter
/// and goes on with the next input instead. <c>halt</c> ends the run without an error, as in the command.
/// </para>
/// </remarks>
public sealed class JqFilter
{
    private readonly JqCode _code;
    private readonly object?[] _values;
    private readonly bool _raw;
    private readonly bool _ascii;
    private readonly bool _tab;
    private readonly int _indent;
    private readonly string _separator;
    private readonly bool _slurp;
    private readonly bool _nullInput;
    private readonly bool _rawInput;

    /// <summary>
    /// Parses and compiles a filter.
    /// </summary>
    /// <param name="filter">The jq query.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults. They are copied, so later changes have no effect.</param>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value in <see cref="JqFilterOptions.Args"/> or <see cref="JqFilterOptions.JsonArgs"/> is <see langword="null"/>.</exception>
    /// <exception cref="JqParseException">The filter has a syntax error.</exception>
    /// <exception cref="JqException">
    /// The filter does not compile, a variable name is not valid, or a value in <see cref="JqFilterOptions.JsonArgs"/>
    /// is not valid JSON (like <c>invalid json: $foo: unexpected EOF</c>).
    /// </exception>
    public JqFilter(string filter, JqFilterOptions? options = null)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }
        options ??= new JqFilterOptions();
        _raw = options.RawOutput || options.JoinOutput;
        _ascii = options.AsciiOutput;
        _tab = options.Tab;
        _indent = options.CompactOutput ? -1 : options.Tab ? 1 : options.Indent;
        _separator = options.JoinOutput ? "" : "\n";
        _slurp = options.Slurp;
        _nullInput = options.NullInput;
        _rawInput = options.RawInput;

        Dictionary<string, object?> named = new();
        foreach (KeyValuePair<string, string> arg in options.Args)
        {
            named[arg.Key] = arg.Value ?? throw NullArg(arg.Key);
        }
        foreach (KeyValuePair<string, string> arg in options.JsonArgs)
        {
            named[arg.Key] = ParseJsonArg("$" + arg.Key, arg.Value ?? throw NullArg(arg.Key));
        }
        List<string> names = named.Keys.Select(static name => "$" + name).ToList();
        List<object?> values = named.Values.ToList();
        names.Add("$ARGS");
        values.Add(new Dictionary<string, object?> { ["named"] = named, ["positional"] = new List<object?>() });
        _values = values.ToArray();
        _code = JqQuery.Parse(filter).Compile(new JqCompilerOptions
        {
            Variables = names,
            EnvironLoader = options.EnvironLoader,
            ModuleLoader = options.ModuleLoader,
            InputIter = Array.Empty<object?>(), // allows input/0; each run brings its own inputs
            MaxSteps = options.MaxSteps,
            RegexMatchTimeout = options.RegexMatchTimeout,
            CustomFuncs = options.CustomFuncs,
        });
    }

    /// <summary>
    /// Runs the filter and returns all the outputs in one string.
    /// </summary>
    /// <param name="json">The input text; see <see cref="JqFilter"/>.</param>
    /// <param name="cancellationToken">Stops the run, as in <see cref="JqCode.Run(object?, CancellationToken, object?[])"/>.</param>
    /// <returns>
    /// The outputs separated by <c>\n</c>, or by nothing with <see cref="JqFilterOptions.JoinOutput"/>. There is no
    /// newline after the last output, where the command writes one after each.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JqJsonException">The input is not valid JSON.</exception>
    /// <exception cref="JqException">The filter fails. The outputs before the error are lost; use <see cref="Enumerate(string, CancellationToken)"/> to get them.</exception>
    /// <exception cref="JqLimitException">The filter exceeds <see cref="JqFilterOptions.MaxSteps"/> or <see cref="JqFilterOptions.RegexMatchTimeout"/>.</exception>
    /// <exception cref="OperationCanceledException">The token is canceled.</exception>
    public string Run(string json, CancellationToken cancellationToken = default)
    {
        return string.Join(_separator, Enumerate(json, cancellationToken));
    }

    /// <summary>
    /// Compiles and runs a filter once. To run the same filter more than once, create a <see cref="JqFilter"/>.
    /// </summary>
    /// <param name="filter">The jq query.</param>
    /// <param name="json">The input text; see <see cref="JqFilter"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Stops the run, as in <see cref="JqCode.Run(object?, CancellationToken, object?[])"/>.</param>
    /// <returns>The outputs, as from <see cref="Run(string, CancellationToken)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> or <paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JqParseException">The filter has a syntax error.</exception>
    /// <exception cref="JqException">The filter does not compile or fails, or the input is not valid JSON.</exception>
    /// <exception cref="JqLimitException">The filter exceeds <see cref="JqFilterOptions.MaxSteps"/> or <see cref="JqFilterOptions.RegexMatchTimeout"/>.</exception>
    /// <exception cref="OperationCanceledException">The token is canceled.</exception>
    public static string Run(string filter, string json, JqFilterOptions? options = null, CancellationToken cancellationToken = default)
    {
        return new JqFilter(filter, options).Run(json, cancellationToken);
    }

    /// <summary>
    /// Runs the filter and returns each output formatted with the output options.
    /// </summary>
    /// <param name="json">The input text; see <see cref="JqFilter"/>.</param>
    /// <param name="cancellationToken">Stops the run, as in <see cref="JqCode.Run(object?, CancellationToken, object?[])"/>.</param>
    /// <returns>
    /// The outputs, produced lazily. The input is parsed one value at a time, so an error in it is thrown after the
    /// outputs for the values before it. Each enumeration runs the filter again from the start.
    /// Enumeration throws a <see cref="JqException"/> when the filter fails, a <see cref="JqLimitException"/> when it
    /// exceeds <see cref="JqFilterOptions.MaxSteps"/> or <see cref="JqFilterOptions.RegexMatchTimeout"/>, and an
    /// <see cref="OperationCanceledException"/> when the token is canceled.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    public IEnumerable<string> Enumerate(string json, CancellationToken cancellationToken = default)
    {
        if (json is null)
        {
            throw new ArgumentNullException(nameof(json));
        }
        return Execute(ReadInputs(json), cancellationToken).Select(Format);
    }

#if NET8_0_OR_GREATER
    /// <summary>
    /// Runs the filter with a <see cref="JsonElement"/> as the only input.
    /// </summary>
    /// <param name="input">The input value, converted like <see cref="JqValue.FromJsonElement"/> before this method returns.</param>
    /// <param name="cancellationToken">Stops the run, as in <see cref="JqCode.Run(object?, CancellationToken, object?[])"/>.</param>
    /// <returns>
    /// The outputs, produced lazily and converted like <see cref="JqValue.ToJsonElement"/>. They do not depend on the
    /// document of the input. Enumeration throws as in <see cref="Enumerate(string, CancellationToken)"/>.
    /// </returns>
    /// <remarks>
    /// With <see cref="JqFilterOptions.Slurp"/> the filter gets an array of the one value, and with
    /// <see cref="JqFilterOptions.NullInput"/> it gets <see langword="null"/> and <c>input</c> reads the value.
    /// <see cref="JqFilterOptions.RawInput"/> and the output options do not apply.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="input"/> is <c>default(JsonElement)</c>.</exception>
    /// <exception cref="JqException">The input is nested too deeply ("exceeded max depth").</exception>
    public IEnumerable<JsonElement> Enumerate(JsonElement input, CancellationToken cancellationToken = default)
    {
        return Execute(SingleInput(JqValue.FromJsonElement(input)), cancellationToken).Select(JqValue.ToJsonElement);
    }

    /// <summary>
    /// Runs the filter with the root element of a <see cref="JsonDocument"/> as the only input, like
    /// <see cref="Enumerate(JsonElement, CancellationToken)"/>.
    /// </summary>
    /// <param name="document">The document, read before this method returns; the outputs stay valid after it is disposed.</param>
    /// <param name="cancellationToken">Stops the run, as in <see cref="JqCode.Run(object?, CancellationToken, object?[])"/>.</param>
    /// <returns>The outputs, as from <see cref="Enumerate(JsonElement, CancellationToken)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed.</exception>
    /// <exception cref="JqException">The input is nested too deeply ("exceeded max depth").</exception>
    // Not named input: Enumerate(input: null) would be ambiguous with the JsonNode overload.
    public IEnumerable<JsonElement> Enumerate(JsonDocument document, CancellationToken cancellationToken = default)
    {
        return Enumerate((document ?? throw new ArgumentNullException(nameof(document))).RootElement, cancellationToken);
    }

    /// <summary>
    /// Runs the filter with a <see cref="JsonNode"/> as the only input.
    /// </summary>
    /// <param name="input">The input value, converted like <see cref="JqValue.FromJsonNode"/> before this method returns.</param>
    /// <param name="cancellationToken">Stops the run, as in <see cref="JqCode.Run(object?, CancellationToken, object?[])"/>.</param>
    /// <returns>The outputs, produced lazily and converted like <see cref="JqValue.ToJsonNode"/>. They share nothing with the input.</returns>
    /// <remarks>The options apply as in <see cref="Enumerate(JsonElement, CancellationToken)"/>.</remarks>
    /// <exception cref="ArgumentException">The input contains a number JSON cannot represent, like <see cref="double.NaN"/>.</exception>
    /// <exception cref="JqException">The input is nested too deeply ("exceeded max depth").</exception>
    public IEnumerable<JsonNode?> Enumerate(JsonNode? input, CancellationToken cancellationToken = default)
    {
        return Execute(SingleInput(JqValue.FromJsonNode(input)), cancellationToken).Select(JqValue.ToJsonNode);
    }

    private object?[] SingleInput(object? value)
    {
        return new[] { _slurp ? new List<object?> { value } : value };
    }
#endif

    private IEnumerable<object?> Execute(IEnumerable<object?> source, CancellationToken cancellationToken)
    {
        using IEnumerator<object?> inputs = source.GetEnumerator();
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            object? input = null;
            if (!_nullInput)
            {
                if (!inputs.MoveNext())
                {
                    yield break;
                }
                input = inputs.Current;
            }
            using IEnumerator<object?> run = _code.RunWithInputs(input, _values, inputs, cancellationToken).GetEnumerator();
            while (true)
            {
                bool halted = false;
                try
                {
                    if (!run.MoveNext())
                    {
                        break;
                    }
                }
                catch (JqHaltException halt) when (halt.Value is null && halt.ExitCode == 0)
                {
                    // A plain halt ends everything without an error, as in the command.
                    halted = true;
                }
                if (halted)
                {
                    yield break;
                }
                yield return run.Current;
            }
        }
        while (!_nullInput);
    }

    private IEnumerable<object?> ReadInputs(string text)
    {
        if (_rawInput)
        {
            return _slurp ? new[] { text } : ReadLines(text);
        }
        return _slurp ? SlurpJson(text) : ReadJson(text);
    }

    private static IEnumerable<object?> ReadLines(string text)
    {
        for (int start = 0; start < text.Length;)
        {
            int end = text.IndexOf('\n', start);
            if (end < 0)
            {
                end = text.Length;
            }
            yield return text.Substring(start, end - start);
            start = end + 1;
        }
    }

    // An iterator so that the text is not parsed until the input is read.
    private static IEnumerable<object?> SlurpJson(string text)
    {
        yield return ReadJson(text).ToList();
    }

    private static IEnumerable<object?> ReadJson(string text)
    {
        int pos = 0;
        while (true)
        {
            object? v;
            try
            {
                if (!Decoder.TryDecode(text, ref pos, out v))
                {
                    yield break;
                }
            }
            catch (JqException err)
            {
                throw JqValue.InvalidJson(pos, err);
            }
            yield return v;
        }
    }

    private string Format(object? v)
    {
        return _raw && !_ascii && v is string s ? s : Encoder.Marshal(v, _indent, _tab, _ascii);
    }

    private static object? ParseJsonArg(string name, string json)
    {
        try
        {
            int pos = 0;
            return JqValue.DecodeSingle(json, ref pos);
        }
        catch (JqException err)
        {
            throw new JsonParseError(name, err);
        }
    }

    private static ArgumentException NullArg(string name)
    {
        return new ArgumentException("the value of the argument $" + name + " is null", "options");
    }
}
