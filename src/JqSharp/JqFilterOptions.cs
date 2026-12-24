namespace JqSharp;

/// <summary>
/// Options for <see cref="JqFilter"/>, named after the options of the gojq command.
/// </summary>
/// <remarks>
/// Object keys are always sorted, as in gojq, so there is no counterpart of <c>jq --sort-keys</c>.
/// </remarks>
public sealed class JqFilterOptions
{
    private int _indent = 2;
    private Dictionary<string, string> _args = new Dictionary<string, string>();
    private Dictionary<string, string> _jsonArgs = new Dictionary<string, string>();
    private long? _maxSteps;
    private TimeSpan? _regexMatchTimeout;

    /// <summary>
    /// Creates options with the defaults of the command: JSON input, and JSON output indented with two spaces.
    /// </summary>
    public JqFilterOptions()
    {
    }

    /// <summary>
    /// Outputs strings as their text instead of as JSON strings (<c>-r</c>).
    /// </summary>
    public bool RawOutput { get; set; }

    /// <summary>
    /// Joins the outputs of <see cref="JqFilter.Run(string, CancellationToken)"/> without a separator (<c>-j</c>);
    /// implies <see cref="RawOutput"/>.
    /// </summary>
    public bool JoinOutput { get; set; }

    /// <summary>
    /// Outputs only ASCII characters, with the others escaped as <c>\uXXXX</c> (<c>-a</c>). gojq has no such option,
    /// so this follows jq, also in that it takes precedence over <see cref="RawOutput"/> and <see cref="JoinOutput"/>
    /// for strings: they are output as escaped JSON strings with the quotes.
    /// </summary>
    public bool AsciiOutput { get; set; }

    /// <summary>
    /// Outputs JSON without line breaks and indentation (<c>-c</c>); takes precedence over <see cref="Tab"/> and <see cref="Indent"/>.
    /// </summary>
    public bool CompactOutput { get; set; }

    /// <summary>
    /// The number of spaces for indentation, from 0 to 9 (<c>--indent n</c>); 2 by default. As in gojq, 0 keeps the
    /// line breaks (jq outputs the compact form instead).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 0 or greater than 9.</exception>
    public int Indent
    {
        get => _indent;
        set => _indent = value is >= 0 and <= 9 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "indentation count must be from 0 to 9");
    }

    /// <summary>
    /// Indents with one tab for each level (<c>--tab</c>); takes precedence over <see cref="Indent"/>.
    /// </summary>
    public bool Tab { get; set; }

    /// <summary>
    /// Reads all the inputs into one array and runs the filter once with it (<c>-s</c>); an empty input gives an empty
    /// array. With <see cref="RawInput"/> the input is the whole text as one string.
    /// </summary>
    public bool Slurp { get; set; }

    /// <summary>
    /// Runs the filter once with <see langword="null"/> (<c>-n</c>); <c>input</c> and <c>inputs</c> read the inputs.
    /// </summary>
    public bool NullInput { get; set; }

    /// <summary>
    /// Reads each line as a string instead of parsing JSON (<c>-R</c>). Lines end with <c>\n</c>; a <c>\r</c> before it
    /// is part of the string.
    /// </summary>
    public bool RawInput { get; set; }

    /// <summary>
    /// String values of variables by name, without the <c>$</c> (<c>--arg name value</c>). The variables are also
    /// visible in <c>$ARGS.named</c>. The values are fixed when the <see cref="JqFilter"/> is created; for values
    /// that change from run to run use <see cref="JqCompilerOptions.Variables"/> and <see cref="JqCode"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Dictionary<string, string> Args
    {
        get => _args;
        set => _args = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// JSON texts of the values of variables by name, without the <c>$</c> (<c>--argjson name json-text</c>). A name
    /// that is also in <see cref="Args"/> gets the value from here (the command uses whichever option comes first on
    /// the command line, an order these properties do not have).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Dictionary<string, string> JsonArgs
    {
        get => _jsonArgs;
        set => _jsonArgs = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Loads the modules of <c>import</c> and <c>include</c> directives, like <see cref="JqCompilerOptions.ModuleLoader"/>.
    /// The default search paths of the command, such as <c>~/.jq</c>, are not used.
    /// </summary>
    public IJqModuleLoader? ModuleLoader { get; set; }

    /// <summary>
    /// Returns the environment as <c>NAME=value</c> strings for <c>$ENV</c> and <c>env</c>, like
    /// <see cref="JqCompilerOptions.EnvironLoader"/>. The process environment is not visible by default.
    /// </summary>
    public Func<IEnumerable<string>>? EnvironLoader { get; set; }

    /// <summary>
    /// The largest number of steps the filter can take for one input value, like <see cref="JqCompilerOptions.MaxSteps"/>;
    /// <see langword="null"/> (the default) for no limit.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public long? MaxSteps
    {
        get => _maxSteps;
        set => _maxSteps = CustomFunctions.CheckMaxSteps(value);
    }

    /// <summary>
    /// The longest time one match of a regular expression can take, like <see cref="JqCompilerOptions.RegexMatchTimeout"/>;
    /// <see langword="null"/> (the default) for no limit.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive or is longer than about 24 days.</exception>
    public TimeSpan? RegexMatchTimeout
    {
        get => _regexMatchTimeout;
        set => _regexMatchTimeout = CustomFunctions.CheckTimeout(value);
    }

    internal Dictionary<string, Function>? CustomFuncs { get; private set; }

    /// <summary>
    /// Adds a function implemented in C# that the filter can call by name, like <see cref="JqCompilerOptions.AddFunction"/>.
    /// </summary>
    /// <param name="name">The name of the function in the filter. A builtin of the same name and arity takes precedence.</param>
    /// <param name="minArity">The smallest number of arguments, from 0 to 30.</param>
    /// <param name="maxArity">The largest number of arguments, from <paramref name="minArity"/> to 30.</param>
    /// <param name="function">Gets the input value and the values of the arguments and returns the output value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="function"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The arities do not satisfy 0 &lt;= <paramref name="minArity"/> &lt;= <paramref name="maxArity"/> &lt;= 30.</exception>
    /// <exception cref="ArgumentException">The name is not an identifier or is a keyword, or it was added with <see cref="AddIterFunction"/>.</exception>
    public void AddFunction(string name, int minArity, int maxArity, Func<object?, IReadOnlyList<object?>, object?> function)
    {
        CustomFuncs = CustomFunctions.Add(CustomFuncs, name, minArity, maxArity, function);
    }

    /// <summary>
    /// Adds a function implemented in C# that outputs any number of values, like <see cref="JqCompilerOptions.AddIterFunction"/>.
    /// </summary>
    /// <param name="name">The name of the function in the filter. A builtin of the same name and arity takes precedence.</param>
    /// <param name="minArity">The smallest number of arguments, from 0 to 30.</param>
    /// <param name="maxArity">The largest number of arguments, from <paramref name="minArity"/> to 30.</param>
    /// <param name="function">Gets the input value and the values of the arguments and returns the output values.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="function"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The arities do not satisfy 0 &lt;= <paramref name="minArity"/> &lt;= <paramref name="maxArity"/> &lt;= 30.</exception>
    /// <exception cref="ArgumentException">The name is not an identifier or is a keyword, or it was added with <see cref="AddFunction"/>.</exception>
    public void AddIterFunction(string name, int minArity, int maxArity, Func<object?, IReadOnlyList<object?>, IEnumerable<object?>> function)
    {
        CustomFuncs = CustomFunctions.AddIter(CustomFuncs, name, minArity, maxArity, function);
    }
}
