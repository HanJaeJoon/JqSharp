namespace JqSharp;

internal enum Opcode
{
    Nop,
    Push,
    Pop,
    Dup,
    Const,
    Load,
    Store,
    Object,
    Append,
    Fork,
    ForkTryBegin,
    ForkTryEnd,
    ForkAlt,
    ForkLabel,
    Backtrack,
    Jump,
    JumpIfNot,
    Index,
    IndexArray,
    Call,
    CallRec,
    PushPc,
    CallPc,
    Scope,
    Ret,
    Iter,
    ExpBegin,
    ExpEnd,
    PathBegin,
    PathEnd,
}

// One instruction. V holds the operand: a constant value, a jump target (int), a variable (VarRef),
// a scope (ScopeRef), or the function to call (int pc or CallFunc).
internal sealed class Code(Opcode op, object? v = null)
{
    public Opcode Op = op;
    public object? V = v;

    public override string ToString() => Op + " " + V;
}

// A variable slot: the scope id and the index in the scope.
internal readonly struct VarRef(int scope, int index) : IEquatable<VarRef>
{
    public readonly int Scope = scope;
    public readonly int Index = index;

    public bool Equals(VarRef other) => Scope == other.Scope && Index == other.Index;

    public override bool Equals(object? obj) => obj is VarRef v && Equals(v);

    public override int GetHashCode() => (Scope * 397) ^ Index;
}

// The operand of a scope instruction: scope id, number of variables and number of arguments.
internal readonly struct ScopeRef(int id, int variables, int args)
{
    public readonly int Id = id;
    public readonly int Variables = variables;
    public readonly int Args = args;
}

// A call of a native function: the callback, its argument count and its name.
internal sealed class CallFunc(Func<object?, object?[], object?>? callback, int argCount, string name)
{
    public Func<object?, object?[], object?>? Callback { get; } = callback;

    // Called instead of Callback, with the token of the run, by the functions that can take long.
    public Func<object?, object?[], CancellationToken, object?>? TokenCallback { get; init; }

    public int ArgCount { get; } = argCount;

    public string Name { get; } = name;
}

// A closure passed as a function argument: its pc and the scope it was created in.
internal readonly struct Closure(int pc, int scopeIndex)
{
    public readonly int Pc = pc;
    public readonly int ScopeIndex = scopeIndex;
}

/// <summary>
/// A compiled jq query, created by <see cref="JqQuery.Compile"/>.
/// </summary>
/// <remarks>
/// Running a compiled query is thread-safe, so one instance can be reused for many inputs.
/// </remarks>
public sealed class JqCode
{
    private readonly IReadOnlyList<string> _variables;
    private readonly Code[] _codes;
    private readonly long _maxSteps;

    internal JqCode(IReadOnlyList<string> variables, Code[] codes, long maxSteps)
    {
        _variables = variables;
        _codes = codes;
        _maxSteps = maxSteps;
    }

    internal Code[] Codes => _codes;

    /// <summary>
    /// Runs the query against an input value.
    /// </summary>
    /// <param name="input">
    /// The input value: <see langword="null"/>, <see cref="bool"/>, a number (<see cref="long"/>, <see cref="double"/>,
    /// <see cref="System.Numerics.BigInteger"/>, <see cref="JsonNumber"/>, or another primitive numeric type, which is converted),
    /// <see cref="string"/>, <c>List&lt;object?&gt;</c> for arrays, or <c>Dictionary&lt;string, object?&gt;</c> for objects.
    /// On .NET 8 and later also a System.Text.Json <c>JsonElement</c>, <c>JsonDocument</c> or <c>JsonNode</c>, which is converted.
    /// </param>
    /// <param name="values">The values of the variables declared in <see cref="JqCompilerOptions.Variables"/>, in the same order.</param>
    /// <returns>
    /// The output values, produced lazily. Enumeration throws a <see cref="JqException"/> when the query fails;
    /// <see cref="JqHaltException"/> means the query called <c>halt</c> or <c>halt_error</c>.
    /// A <see cref="JqLimitException"/> means it exceeded <see cref="JqCompilerOptions.MaxSteps"/> or
    /// <see cref="JqCompilerOptions.RegexMatchTimeout"/>.
    /// Each enumeration runs the query again from the start.
    /// </returns>
    /// <remarks>
    /// The outputs can share arrays and objects with the input, the variable values and the constants of the query,
    /// so treat them as read-only: copy a value before changing it, or later runs can see the change.
    /// </remarks>
    /// <exception cref="ArgumentException">The input or a variable value contains an unsupported type.</exception>
    /// <exception cref="JqException">The input or a variable value is nested too deeply ("exceeded max depth").</exception>
    public IEnumerable<object?> Run(object? input, params object?[] values)
    {
        return Run(input, CancellationToken.None, values);
    }

    /// <summary>
    /// Runs the query against an input value, stopping when <paramref name="cancellationToken"/> is canceled
    /// (gojq's <c>RunWithContext</c>).
    /// </summary>
    /// <param name="input">The input value; see <see cref="Run(object?, object?[])"/>.</param>
    /// <param name="cancellationToken">
    /// Checked before every instruction of the interpreter, so a query that never yields (like <c>def f: 1 + f; f</c>)
    /// stops too. Work inside a single builtin, such as sorting a large array, is not interrupted, except for a
    /// regular expression: its match stops after about as long as it has already run, or after
    /// <see cref="JqCompilerOptions.RegexMatchTimeout"/> when that is set.
    /// </param>
    /// <param name="values">The values of the variables declared in <see cref="JqCompilerOptions.Variables"/>, in the same order.</param>
    /// <returns>
    /// The output values, produced lazily, as for <see cref="Run(object?, object?[])"/>. Enumeration throws an
    /// <see cref="OperationCanceledException"/> once the token is canceled.
    /// </returns>
    /// <exception cref="ArgumentException">The input or a variable value contains an unsupported type.</exception>
    /// <exception cref="JqException">The input or a variable value is nested too deeply ("exceeded max depth").</exception>
    public IEnumerable<object?> Run(object? input, CancellationToken cancellationToken, params object?[] values)
    {
        values ??= Array.Empty<object?>();
        if (values.Length > _variables.Count)
        {
            return Fail(new TooManyVariableValuesError());
        }
        if (values.Length < _variables.Count)
        {
            return Fail(new ExpectedVariableError(_variables[values.Length]));
        }
        object?[] vars = new object?[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            vars[i] = JqValue.Normalize(values[i]);
        }
        return Iterate(_codes, JqValue.Normalize(input), vars, cancellationToken, null, _maxSteps);
    }

    // Runs with values that are already normalized (one for each variable) and the inputs of this run for input/0.
    internal IEnumerable<object?> RunWithInputs(object? input, object?[] vars, IEnumerator<object?> inputs, CancellationToken cancellationToken)
    {
        return Iterate(_codes, input, vars, cancellationToken, inputs, _maxSteps);
    }

    private static IEnumerable<object?> Fail(JqException err)
    {
        throw err;
#pragma warning disable CS0162 // makes this an iterator, so the error surfaces on enumeration like gojq's error iterator
        yield break;
#pragma warning restore CS0162
    }

    // Creates the Env on each enumeration, so that enumerating the results again reruns the query.
    private static IEnumerable<object?> Iterate(Code[] codes, object? input, object?[] vars, CancellationToken cancellationToken, IEnumerator<object?>? inputs, long maxSteps)
    {
        Env env = new(codes, input, vars, cancellationToken, inputs, maxSteps);
        while (env.Next(out object? v))
        {
            if (v is JqException err)
            {
                throw err;
            }
            yield return v;
        }
    }
}
