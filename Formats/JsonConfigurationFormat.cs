using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ConfigurationApi.Errors;
using ConfigurationApi.Models;

namespace ConfigurationApi.Formats;

public sealed class JsonConfigurationFormat : IConfigurationFormat
{
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        MaxDepth = DocumentRules.MaxDepth + 2
    };

    private static readonly JsonWriterOptions WriteOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string Name => "json";
    public string MediaType => "application/json";
    public string FileExtension => ".json";

    public ObjectNode Parse(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content, ReadOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw ConfigurationException.Invalid("The root of a JSON configuration must be an object.");
            }

            return ReadObject(document.RootElement, 0);
        }
        catch (JsonException ex)
        {
            throw ConfigurationException.Invalid($"Invalid JSON: {ex.Message}");
        }
        catch (InvalidOperationException)
        {
            throw ConfigurationException.Invalid("Invalid JSON: the document contains an invalid string.");
        }
    }

    public string Serialize(ObjectNode content)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriteOptions))
        {
            Write(writer, content);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static ObjectNode ReadObject(JsonElement element, int depth)
    {
        DocumentRules.ValidateDepth(depth);
        var properties = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);

        foreach (var property in element.EnumerateObject())
        {
            DocumentRules.ValidateKey(property.Name);
            if (!properties.TryAdd(property.Name, Read(property.Value, depth + 1)))
            {
                throw ConfigurationException.Invalid($"Duplicate key '{property.Name}'.");
            }
        }

        return new ObjectNode(properties);
    }

    private static ConfigNode Read(JsonElement element, int depth)
    {
        DocumentRules.ValidateDepth(depth);

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                return ReadObject(element, depth);
            case JsonValueKind.Array:
                return new ArrayNode(element.EnumerateArray().Select(item => Read(item, depth + 1)).ToList());
            case JsonValueKind.String:
                var value = element.GetString()!;
                DocumentRules.ValidateText(value);
                return new StringNode(value);
            case JsonValueKind.Number:
                return new NumberNode(element.GetRawText());
            case JsonValueKind.True:
                return new BooleanNode(true);
            case JsonValueKind.False:
                return new BooleanNode(false);
            case JsonValueKind.Null:
                return NullNode.Instance;
            default:
                throw ConfigurationException.Invalid("Unsupported JSON value.");
        }
    }

    private static void Write(Utf8JsonWriter writer, ConfigNode node)
    {
        switch (node)
        {
            case ObjectNode obj:
                writer.WriteStartObject();
                foreach (var (key, value) in obj.Properties)
                {
                    writer.WritePropertyName(key);
                    Write(writer, value);
                }
                writer.WriteEndObject();
                break;
            case ArrayNode array:
                writer.WriteStartArray();
                foreach (var item in array.Items)
                {
                    Write(writer, item);
                }
                writer.WriteEndArray();
                break;
            case StringNode text:
                writer.WriteStringValue(text.Value);
                break;
            case NumberNode number:
                writer.WriteRawValue(number.Value);
                break;
            case BooleanNode boolean:
                writer.WriteBooleanValue(boolean.Value);
                break;
            case NullNode:
                writer.WriteNullValue();
                break;
            default:
                throw new InvalidOperationException($"Unsupported configuration node: {node.GetType().Name}.");
        }
    }
}
