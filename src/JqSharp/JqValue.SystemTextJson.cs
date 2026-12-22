#if NET8_0_OR_GREATER
using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JqSharp;

public static partial class JqValue
{
    // JqSharp has its own depth guard, so lift the limit of System.Text.Json (64 by default).
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = int.MaxValue };

    // JsonNode.WriteTo recurses without a stack check, so keep a limit there: the default one of Utf8JsonWriter.
    private const int MaxWriteDepth = 1000;

    /// <summary>
    /// Converts a <see cref="JsonElement"/> to a JqSharp value, with the same result as <see cref="FromJson"/> on its text:
    /// numbers become <see cref="JsonNumber"/> values that keep their literal text.
    /// </summary>
    /// <param name="element">The element. The result does not depend on its document.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The element is <c>default(JsonElement)</c>, which has no value.</exception>
    /// <exception cref="JqException">The element is nested too deeply.</exception>
    public static object? FromJsonElement(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Undefined)
        {
            throw new ArgumentException("the JsonElement is undefined", nameof(element));
        }
        try
        {
            return FromJson(element.GetRawText());
        }
        catch (JqException)
        {
            // The raw text keeps the comments and trailing commas JsonDocumentOptions can allow; writing it drops them.
            return FromJson(Write(element.WriteTo));
        }
    }

    /// <summary>
    /// Converts a <see cref="JsonNode"/> to a JqSharp value, with the same result as <see cref="FromJson"/> on its text:
    /// numbers become <see cref="JsonNumber"/> values that keep their literal text.
    /// </summary>
    /// <param name="node">The node; <see langword="null"/> is the JSON <c>null</c>. The result does not share anything with it.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The node contains a number JSON cannot represent, like <see cref="double.NaN"/>.</exception>
    /// <exception cref="JqException">The node is nested deeper than 1000 levels, or than the stack allows.</exception>
    public static object? FromJsonNode(JsonNode? node)
    {
        return node is null ? null : FromJson(Write(w => node.WriteTo(w)));
    }

    /// <summary>
    /// Converts a JqSharp value to a <see cref="JsonElement"/>, with the content of <see cref="ToJson"/>.
    /// </summary>
    /// <param name="value">The value to convert, like for <see cref="ToJson"/>.</param>
    /// <returns>An element that owns its data, so there is no document to dispose.</returns>
    /// <remarks>
    /// As in jq, NaN becomes <c>null</c> and infinities become the largest finite numbers. Integers of any size are
    /// JSON numbers: for one outside the range of <see cref="long"/>, <see cref="JsonElement.GetInt64"/> fails, but
    /// <see cref="JsonElement.GetDecimal"/> (up to its own range) and
    /// <c>BigInteger.Parse(element.GetRawText())</c> work.
    /// </remarks>
    /// <exception cref="ArgumentException">The value contains an unsupported type.</exception>
    /// <exception cref="JqException">The value is nested too deeply ("exceeded max depth").</exception>
    public static JsonElement ToJsonElement(object? value)
    {
        using JsonDocument document = JsonDocument.Parse(ToJson(value), DocumentOptions);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Converts a JqSharp value to a <see cref="JsonNode"/>, with the content of <see cref="ToJson"/>.
    /// </summary>
    /// <param name="value">The value to convert, like for <see cref="ToJson"/>.</param>
    /// <returns>A new node, or <see langword="null"/> for the JSON <c>null</c>.</returns>
    /// <remarks>Numbers are converted as in <see cref="ToJsonElement"/>.</remarks>
    /// <exception cref="ArgumentException">The value contains an unsupported type.</exception>
    /// <exception cref="JqException">The value is nested too deeply ("exceeded max depth").</exception>
    public static JsonNode? ToJsonNode(object? value)
    {
        return JsonNode.Parse(ToJson(value), documentOptions: DocumentOptions);
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { MaxDepth = MaxWriteDepth }))
        {
            try
            {
                write(writer);
            }
            catch (InvalidOperationException) when (writer.CurrentDepth >= MaxWriteDepth)
            {
                throw new SimpleError("exceeded max depth");
            }
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
#endif
