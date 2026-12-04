using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Market.Core.Models;

/// <summary>
/// Reads strategy parameters that may be JSON numbers or strings.
/// Times and other non-numeric values are stored as strings, while numeric
/// values keep their original textual representation.
/// </summary>
public sealed class AlgoParamsConverter : JsonConverter<Dictionary<string, string>>
{
    public override Dictionary<string, string> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected a JSON object for algorithm parameters.");
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return result;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Expected a JSON property name in algorithm parameters.");
            }

            var key = reader.GetString()
                ?? throw new JsonException("Algorithm parameter name cannot be null.");

            reader.Read();
            result[key] = ReadValue(ref reader);
        }

        throw new JsonException("Unexpected end of algorithm parameters JSON.");
    }

    public override void Write(
        Utf8JsonWriter writer,
        Dictionary<string, string> value,
        JsonSerializerOptions options)
    {
        writer.WriteStartObject();

        foreach (var (key, item) in value)
        {
            if (double.TryParse(item, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                && double.IsFinite(number))
            {
                writer.WriteNumber(key, number);
            }
            else
            {
                writer.WriteString(key, item);
            }
        }

        writer.WriteEndObject();
    }

    private static string ReadValue(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String => reader.GetString() ?? string.Empty,
        JsonTokenType.Number => Encoding.UTF8.GetString(reader.ValueSpan),
        JsonTokenType.True => bool.TrueString,
        JsonTokenType.False => bool.FalseString,
        JsonTokenType.Null => string.Empty,
        _ => throw new JsonException($"Unsupported algorithm parameter value: {reader.TokenType}."),
    };
}
