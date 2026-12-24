namespace JqSharp;

/// <summary>
/// Options for <see cref="JqQuery.Compile"/>.
/// </summary>
public sealed class JqCompilerOptions
{
    private long? _maxSteps;
    private TimeSpan? _regexMatchTimeout;

    /// <summary>
    /// Creates options with the defaults: no variables, no environment, no inputs and no module loader.
    /// </summary>
    public JqCompilerOptions()
    {
    }

    /// <summary>
    /// Names of the variables the query can use, each starting with <c>$</c>. Their values are passed to
    /// <see cref="JqCode.Run(object?, object?[])"/> in the same order.
    /// </summary>
    public IReadOnlyList<string>? Variables { get; set; }

    /// <summary>
    /// Returns the environment as <c>NAME=value</c> strings for <c>$ENV</c> and <c>env</c>; it is called by
    /// <c>Compile</c> once for each <c>$ENV</c> or <c>env</c> in the query.
    /// The process environment is not visible by default.
    /// </summary>
    public Func<IEnumerable<string>>? EnvironLoader { get; set; }

    /// <summary>
    /// The values <c>input</c> and <c>inputs</c> read. They are not allowed without it. <c>Compile</c> gets its
    /// enumerator once; the values are read lazily and shared by every run of the compiled code.
    /// </summary>
    public IEnumerable<object?>? InputIter { get; set; }

    /// <summary>
    /// Loads the modules of <c>import</c> and <c>include</c> directives; see <see cref="JqModuleLoader"/> for loading them from files.
    /// </summary>
    public IJqModuleLoader? ModuleLoader { get; set; }

    /// <summary>
    /// The largest number of steps one run of the compiled code can take, or <see langword="null"/> (the default) for
    /// no limit. A run that takes more ends with a <see cref="JqLimitException"/>, which <c>try</c> does not catch.
    /// </summary>
    /// <remarks>
    /// A step is one instruction of the compiled query, so the count does not depend on the speed of the machine;
    /// simple queries take tens of steps for each value they touch. A step inside a builtin can still be slow or
    /// allocate a lot (sorting a large array, repeating a string), so this bounds the work of the query itself and
    /// not the memory.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public long? MaxSteps
    {
        get => _maxSteps;
        set => _maxSteps = CustomFunctions.CheckMaxSteps(value);
    }

    /// <summary>
    /// The longest time one match of a regular expression (<c>test</c>, <c>match</c>, <c>capture</c>, <c>scan</c>,
    /// <c>split</c>, <c>sub</c>, <c>gsub</c>) can take, or <see langword="null"/> (the default) for no limit. A match
    /// that takes longer ends the run with a <see cref="JqLimitException"/>, which <c>try</c> does not catch.
    /// </summary>
    /// <remarks>
    /// Regular expressions backtrack in .NET, so a pattern like <c>(a*)*b</c> can take practically forever on a short
    /// string. Without this limit a canceled <see cref="CancellationToken"/> still stops such a match, but only
    /// after about as long as the match has already run.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive or is longer than about 24 days.</exception>
    public TimeSpan? RegexMatchTimeout
    {
        get => _regexMatchTimeout;
        set => _regexMatchTimeout = CustomFunctions.CheckTimeout(value);
    }

    internal Dictionary<string, Function>? CustomFuncs { get; set; }

    /// <summary>
    /// Adds a function implemented in C# that the query can call by name (gojq's <c>WithFunction</c>).
    /// </summary>
    /// <param name="name">The name of the function in the query. A builtin of the same name and arity takes precedence.</param>
    /// <param name="minArity">The smallest number of arguments, from 0 to 30.</param>
    /// <param name="maxArity">The largest number of arguments, from <paramref name="minArity"/> to 30.</param>
    /// <param name="function">
    /// Gets the input value and the values of the arguments and returns the output value, which can be any value
    /// <see cref="JqCode.Run(object?, object?[])"/> takes as input. The values have the types
    /// listed in <see cref="JqValue"/>: a number is a <see cref="long"/>, a <see cref="double"/> or a
    /// <see cref="System.Numerics.BigInteger"/>, and inside an array or an object it can also be a <see cref="JsonNumber"/>
    /// (<see cref="JsonNumber.ToNumber"/> converts it).
    /// The function is called once for each combination of the outputs of the arguments, and can be called from
    /// several threads at once.
    /// To fail, it throws a <see cref="JqException"/> or a <see cref="JqValueException"/>, which <c>try</c> catches;
    /// any other exception ends the run, and so does a result of another type (an <see cref="ArgumentException"/>
    /// that names the function).
    /// The function must not change the input or the arguments, which can be constants of the query: it returns new
    /// arrays and objects instead. It does not get the <see cref="CancellationToken"/> of the run, so a canceled
    /// run goes on until the function returns.
    /// </param>
    /// <remarks>
    /// Adding a name again with other arities keeps both; for an arity both accept, the function added last is called.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="function"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The arities do not satisfy 0 &lt;= <paramref name="minArity"/> &lt;= <paramref name="maxArity"/> &lt;= 30.</exception>
    /// <exception cref="ArgumentException">The name is not an identifier or is a keyword, or it was added with <see cref="AddIterFunction"/>.</exception>
    public void AddFunction(string name, int minArity, int maxArity, Func<object?, IReadOnlyList<object?>, object?> function)
    {
        CustomFuncs = CustomFunctions.Add(CustomFuncs, name, minArity, maxArity, function);
    }

    /// <summary>
    /// Adds a function implemented in C# that outputs any number of values (gojq's <c>WithIterFunction</c>).
    /// </summary>
    /// <param name="name">The name of the function in the query. A builtin of the same name and arity takes precedence.</param>
    /// <param name="minArity">The smallest number of arguments, from 0 to 30.</param>
    /// <param name="maxArity">The largest number of arguments, from <paramref name="minArity"/> to 30.</param>
    /// <param name="function">
    /// Gets the input value and the values of the arguments, as in <see cref="AddFunction"/>, and returns the output
    /// values. They are read lazily, one for each output the query asks for, and the enumerator is disposed only
    /// when it is read to the end: not when the query stops reading (<c>first</c>, <c>limit</c>) or the run ends
    /// early. An exception thrown while they are read is handled as in <see cref="AddFunction"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="function"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The arities do not satisfy 0 &lt;= <paramref name="minArity"/> &lt;= <paramref name="maxArity"/> &lt;= 30.</exception>
    /// <exception cref="ArgumentException">The name is not an identifier or is a keyword, or it was added with <see cref="AddFunction"/>.</exception>
    public void AddIterFunction(string name, int minArity, int maxArity, Func<object?, IReadOnlyList<object?>, IEnumerable<object?>> function)
    {
        CustomFuncs = CustomFunctions.AddIter(CustomFuncs, name, minArity, maxArity, function);
    }
}

// The limits and the functions of AddFunction and AddIterFunction, shared by JqCompilerOptions and JqFilterOptions
// (gojq option.go).
internal static class CustomFunctions
{
    public static long? CheckMaxSteps(long? value)
    {
        return value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "the step limit must be positive");
    }

    public static TimeSpan? CheckTimeout(TimeSpan? value)
    {
        // the range a Regex accepts
        return value is null || (value > TimeSpan.Zero && value.Value.TotalMilliseconds < int.MaxValue)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "the timeout must be positive and shorter than 2^31 ms");
    }

    public static Dictionary<string, Function> Add(Dictionary<string, Function>? funcs, string name, int minArity, int maxArity, Func<object?, IReadOnlyList<object?>, object?> function)
    {
        if (function is null)
        {
            throw new ArgumentNullException(nameof(function));
        }
        return Add(funcs, name, minArity, maxArity, false, (v, args) =>
        {
            try
            {
                object? input = Number(v);
                object? result = function(input, Numbers(args));
                // The input given back keeps its literal (1.10) and stays the same value for path(f).
                return ReferenceEquals(result, input) ? v : Result(name, result);
            }
            catch (JqException err) when (err is not JqLimitException)
            {
                return err;
            }
        });
    }

    public static Dictionary<string, Function> AddIter(Dictionary<string, Function>? funcs, string name, int minArity, int maxArity, Func<object?, IReadOnlyList<object?>, IEnumerable<object?>> function)
    {
        if (function is null)
        {
            throw new ArgumentNullException(nameof(function));
        }
        return Add(funcs, name, minArity, maxArity, true, (v, args) =>
        {
            try
            {
                return new EnumeratorIter(name, (function(Number(v), Numbers(args)) ?? Enumerable.Empty<object?>()).GetEnumerator());
            }
            catch (JqException err) when (err is not JqLimitException)
            {
                return err;
            }
        });
    }

    // A number from JSON text keeps its literal; a function gets the number jq would calculate with.
    private static object? Number(object? v)
    {
        return v is JsonNumber n ? Jq.ParseNumber(n) : v;
    }

    private static object?[] Numbers(object?[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            args[i] = Number(args[i]);
        }
        return args;
    }

    private static object? Result(string name, object? value)
    {
        try
        {
            return JqValue.Normalize(value);
        }
        catch (ArgumentException err)
        {
            // the stack trace has no frame of the function that returned the value
            throw new ArgumentException("the function " + name + " returned an unsupported value: " + err.Message, err);
        }
    }

    private static Dictionary<string, Function> Add(Dictionary<string, Function>? funcs, string name, int minArity, int maxArity, bool iter, Func<object?, object?[], object?> callback)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }
        if (!Lexer.IsFuncName(name))
        {
            throw new ArgumentException("a query cannot call a function named " + Encoder.Marshal(name) + ": the name must be an identifier and not a keyword", nameof(name));
        }
        if (minArity < 0 || minArity > maxArity)
        {
            throw new ArgumentOutOfRangeException(nameof(minArity), minArity, "arities must satisfy 0 <= minArity <= maxArity <= 30");
        }
        if (maxArity > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(maxArity), maxArity, "arities must satisfy 0 <= minArity <= maxArity <= 30");
        }
        // Copied, so that a JqFilter created with the old table is not affected.
        funcs = funcs == null ? new Dictionary<string, Function>() : new Dictionary<string, Function>(funcs);
        int argCount = (int)((1L << (maxArity + 1)) - (1L << minArity));
        if (funcs.TryGetValue(name, out Function? fn))
        {
            if (fn.Iter != iter)
            {
                throw new ArgumentException("cannot define both iterator and non-iterator functions for " + Encoder.Marshal(name), nameof(name));
            }
            Func<object?, object?[], object?> added = callback;
            int addedCount = argCount;
            callback = (v, args) => (addedCount & (1 << args.Length)) != 0 ? added(v, args) : fn.Callback!(v, args);
            argCount |= fn.ArgCount;
        }
        funcs[name] = new Function(argCount, iter, callback);
        return funcs;
    }

    private sealed class EnumeratorIter(string name, IEnumerator<object?> values) : IIter
    {
        private bool _done;

        public bool Next(out object? value)
        {
            value = null;
            if (_done)
            {
                return false;
            }
            try
            {
                if (values.MoveNext())
                {
                    value = Result(name, values.Current);
                    return true;
                }
                _done = true;
                values.Dispose();
                return false;
            }
            catch (JqException err) when (err is not JqLimitException)
            {
                _done = true;
                value = err;
                return true;
            }
        }
    }
}
