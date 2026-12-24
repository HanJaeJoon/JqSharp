namespace JqSharp;

/// <summary>
/// The base class of every error JqSharp reports: parse errors, compile errors and runtime errors.
/// </summary>
/// <remarks>
/// The messages are the same as gojq's.
/// </remarks>
public class JqException : Exception
{
    private readonly string? _message;

    internal JqException()
    {
    }

    /// <summary>
    /// Creates an error with a message, for a function added with <see cref="JqCompilerOptions.AddFunction"/> to throw.
    /// <c>try ... catch</c> catches the message as a string.
    /// </summary>
    /// <param name="message">The error message.</param>
    public JqException(string message)
    {
        _message = message;
    }

    /// <summary>
    /// Creates an error with a message and the exception that caused it, as <see cref="JqException(string)"/> does.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The cause, which the query cannot see.</param>
    public JqException(string message, Exception? innerException) : base(message, innerException)
    {
        _message = message;
    }

    /// <inheritdoc/>
    public override string Message => _message ?? base.Message;
}

/// <summary>
/// Invalid JSON text given to <see cref="JqValue.FromJson"/> or as the input of a <see cref="JqFilter"/>.
/// </summary>
public sealed class JqJsonException : JqException
{
    internal JqJsonException(int offset, string reason) : base("invalid JSON at offset " + offset + ": " + reason)
    {
        Offset = offset;
    }

    /// <summary>
    /// The offset in the text, in UTF-16 code units (an index into the string), where decoding stopped.
    /// </summary>
    public int Offset { get; }
}

/// <summary>
/// A syntax error in a query.
/// </summary>
public sealed class JqParseException : JqException
{
    internal JqParseException(int offset, string token, string message)
        : base(message)
    {
        Offset = offset;
        Token = token;
    }

    /// <summary>
    /// The number of UTF-8 bytes of the query read when the error occurred.
    /// </summary>
    public int Offset { get; }

    /// <summary>
    /// The token that caused the error; empty when the error occurred after reading the whole query.
    /// </summary>
    public string Token { get; }
}

/// <summary>
/// An error raised with a value, like the <c>error</c> builtin; <c>try ... catch</c> catches the value itself.
/// </summary>
public class JqValueException : JqException
{
    /// <summary>
    /// Creates an error with a value, like <c>error(value)</c>, for a function added with
    /// <see cref="JqCompilerOptions.AddFunction"/> to throw.
    /// </summary>
    /// <param name="value">The error value; see <see cref="JqCode.Run(object?, object?[])"/> for the types.</param>
    /// <exception cref="ArgumentException">The value contains an unsupported type.</exception>
    public JqValueException(object? value)
        : this(JqValue.Normalize(value), 5)
    {
    }

    internal JqValueException(object? value, int exitCode)
    {
        Value = value;
        ExitCode = exitCode;
    }

    /// <summary>
    /// The error value.
    /// </summary>
    public object? Value { get; }

    /// <summary>
    /// The exit code the gojq command would use.
    /// </summary>
    public int ExitCode { get; }

    /// <inheritdoc/>
    public override string Message
    {
        get
        {
            if (Value is string s)
            {
                return "error: " + s;
            }
            string? json = null;
            try
            {
                json = Encoder.Marshal(Value);
            }
            catch (JqException)
            {
                // too deep to encode; preview it after the catch, where the stack is unwound
            }
            return "error: " + (json ?? Jq.Preview(Value));
        }
    }
}

/// <summary>
/// Raised by the <c>halt</c> and <c>halt_error</c> builtins to stop the program; it is not catchable by <c>try</c>.
/// </summary>
/// <remarks>
/// <c>halt</c> raises it with a <see langword="null"/> value, which means "stop without an error".
/// </remarks>
public sealed class JqHaltException : JqValueException
{
    internal JqHaltException(object? value, int exitCode)
        : base(value, exitCode)
    {
    }

    /// <inheritdoc/>
    public override string Message => "halt " + base.Message;
}

/// <summary>
/// A run stopped by a limit of the options: <see cref="JqCompilerOptions.MaxSteps"/> or
/// <see cref="JqCompilerOptions.RegexMatchTimeout"/>.
/// </summary>
/// <remarks>
/// It is not catchable by <c>try</c>, so a query cannot go on after it.
/// </remarks>
public sealed class JqLimitException : JqException
{
    internal JqLimitException(string message)
        : base(message)
    {
    }
}

internal sealed class ExpectedObjectError(object? v) : JqException
{
    public override string Message => "expected an object but got: " + Jq.TypeErrorPreview(v);
}

internal sealed class ExpectedArrayError(object? v) : JqException
{
    public override string Message => "expected an array but got: " + Jq.TypeErrorPreview(v);
}

internal sealed class IteratorError(object? v) : JqException
{
    public override string Message => "cannot iterate over: " + Jq.TypeErrorPreview(v);
}

internal sealed class ArrayIndexNegativeError(long v) : JqException
{
    public override string Message => "array index should not be negative: " + Jq.Preview(v);
}

internal sealed class ArrayIndexTooLargeError(object? v) : JqException
{
    public override string Message => "array index too large: " + Jq.Preview(v);
}

internal sealed class RepeatStringTooLargeError(string s, double n) : JqException
{
    public override string Message => "repeat string result too large: " + Jq.Preview(s) + " * " + Jq.Preview(n);
}

internal sealed class ObjectKeyNotStringError(object? v) : JqException
{
    public override string Message => "expected a string for object key but got: " + Jq.TypeErrorPreview(v);
}

internal sealed class ArrayIndexNotNumberError(object? v) : JqException
{
    public override string Message => "expected a number for indexing an array but got: " + Jq.TypeErrorPreview(v);
}

internal sealed class StringIndexNotNumberError(object? v) : JqException
{
    public override string Message => "expected a number for indexing a string but got: " + Jq.TypeErrorPreview(v);
}

internal sealed class ExpectedStartEndError(object? v) : JqException
{
    public override string Message => "expected \"start\" and \"end\" for slicing but got: " + Jq.TypeErrorPreview(v);
}

internal sealed class LengthMismatchError() : JqException("length mismatch");

internal sealed class InputNotAllowedError() : JqException("input(s)/0 is not allowed");

internal sealed class FuncNotFoundError(FuncCall f) : JqException("function not defined: " + f.Name + "/" + f.ArgCount)
{
    public FuncCall Func => f;
}

internal sealed class Func0TypeError(string name, object? v) : JqException
{
    public override string Message => name + " cannot be applied to: " + Jq.TypeErrorPreview(v);
}

internal sealed class Func1TypeError(string name, object? v, object? w) : JqException
{
    public override string Message => name + "(" + Jq.Preview(w) + ") cannot be applied to: " + Jq.TypeErrorPreview(v);
}

internal sealed class Func2TypeError(string name, object? v, object? w, object? x) : JqException
{
    public override string Message => name + "(" + Jq.Preview(w) + "; " + Jq.Preview(x) + ") cannot be applied to: " + Jq.TypeErrorPreview(v);
}

internal sealed class Func0WrapError(string name, object? v, Exception err) : JqException
{
    public override string Message => name + " cannot be applied to " + Jq.Preview(v) + ": " + err.Message;
}

internal sealed class Func1WrapError(string name, object? v, object? w, Exception err) : JqException
{
    public override string Message => name + "(" + Jq.Preview(w) + ") cannot be applied to " + Jq.Preview(v) + ": " + err.Message;
}

internal sealed class Func2WrapError(string name, object? v, object? w, object? x, Exception err) : JqException
{
    public override string Message => name + "(" + Jq.Preview(w) + "; " + Jq.Preview(x) + ") cannot be applied to " + Jq.Preview(v) + ": " + err.Message;
}

internal sealed class FlattenDepthError(double v) : JqException
{
    public override string Message => "flatten depth should not be negative: " + Jq.Preview(v);
}

internal sealed class TimeArrayError() : JqException("expected an array of 8 numbers");

internal sealed class TimeEpochError() : JqException("number of seconds is out of range");

internal sealed class TimeNumberError() : JqException("number is out of range");

internal sealed class UnaryTypeError(string name, object? v) : JqException
{
    public override string Message => "cannot " + name + ": " + Jq.TypeErrorPreview(v);
}

internal sealed class BinopTypeError(string name, object? l, object? r) : JqException
{
    public override string Message => "cannot " + name + ": " + Jq.TypeErrorPreview(l) + " and " + Jq.TypeErrorPreview(r);
}

internal sealed class ZeroDivisionError(object? l, object? r) : JqException
{
    public override string Message => "cannot divide " + Jq.TypeErrorPreview(l) + " by: " + Jq.TypeErrorPreview(r);
}

internal sealed class ZeroModuloError(object? l, object? r) : JqException
{
    public override string Message => "cannot modulo " + Jq.TypeErrorPreview(l) + " by: " + Jq.TypeErrorPreview(r);
}

internal sealed class FormatNotFoundError(string n) : JqException("format not defined: " + n);

internal sealed class FormatRowError(string typ, object? v) : JqException
{
    public override string Message => "@" + typ + " cannot format an array including: " + Jq.TypeErrorPreview(v);
}

internal sealed class TooManyVariableValuesError() : JqException("too many variable values provided");

internal sealed class ExpectedVariableError(string n) : JqException("variable defined but not bound: " + n);

internal sealed class VariableNotFoundError(string n) : JqException("variable not defined: " + n);

internal sealed class VariableNameError(string n) : JqException("invalid variable name: " + n);

internal sealed class BreakError(string n, object? v) : JqException("label not defined: " + n)
{
    public object? Value => v;
}

internal sealed class TryEndError(JqException err) : JqException
{
    public JqException Err => err;

    public override string Message => err.Message;
}

internal sealed class InvalidPathError(object? v) : JqException
{
    public override string Message => "invalid path against: " + Jq.TypeErrorPreview(v);
}

internal sealed class InvalidPathIterError(object? v) : JqException
{
    public override string Message => "invalid path on iterating against: " + Jq.TypeErrorPreview(v);
}

internal sealed class QueryParseError(string fname, JqException err) : JqException("invalid query: " + fname + ": " + err.Message);

internal sealed class JsonParseError(string fname, Exception err) : JqException("invalid json: " + fname + ": " + err.Message);

// Plain errors gojq creates with errors.New or fmt.Errorf.
internal sealed class SimpleError(string message) : JqException(message);
