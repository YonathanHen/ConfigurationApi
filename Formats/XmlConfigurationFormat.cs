using System.Text;
using System.Xml;
using System.Xml.Linq;
using ConfigurationApi.Errors;
using ConfigurationApi.Models;

namespace ConfigurationApi.Formats;

public sealed class XmlConfigurationFormat : IConfigurationFormat
{
    private const string RootName = "configuration";

    public string Name => "xml";
    public string MediaType => "application/xml";
    public string FileExtension => ".xml";

    public ObjectNode Parse(string content)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            MaxCharactersInDocument = 2 * 1024 * 1024
        };

        try
        {
            using var textReader = new StringReader(content);
            using var reader = XmlReader.Create(textReader, settings);
            var root = XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root;

            if (root is null || root.Name != RootName)
            {
                throw ConfigurationException.Invalid($"The root XML element must be <{RootName}>.");
            }

            var type = GetTypeAttribute(root);
            if (type is not (null or "object"))
            {
                throw ConfigurationException.Invalid("The root XML element must represent an object.");
            }

            return ReadObject(root, 0);
        }
        catch (XmlException ex)
        {
            throw ConfigurationException.Invalid($"Invalid XML: {ex.Message}");
        }
    }

    public string Serialize(ObjectNode content)
    {
        var root = WriteElement(RootName, content);
        root.Attribute("type")?.Remove();

        var settings = new XmlWriterSettings
        {
            Indent = true,
            OmitXmlDeclaration = true,
            Encoding = new UTF8Encoding(false),
            NewLineHandling = NewLineHandling.Entitize
        };

        using var writer = new Utf8StringWriter();
        using (var xmlWriter = XmlWriter.Create(writer, settings))
        {
            root.Save(xmlWriter);
        }

        return writer.ToString();
    }

    private static ConfigNode Read(XElement element, int depth)
    {
        DocumentRules.ValidateDepth(depth);
        var type = GetTypeAttribute(element);

        if (type == "object" || (type is null && element.HasElements))
        {
            return ReadObject(element, depth);
        }

        if (type == "array")
        {
            EnsureNoMixedContent(element);
            return new ArrayNode(element.Elements().Select(item =>
            {
                if (item.Name != "item")
                {
                    throw ConfigurationException.Invalid(
                        $"Array '{element.Name}' must contain only <item> elements.");
                }

                return Read(item, depth + 1);
            }).ToList());
        }

        if (element.HasElements)
        {
            throw ConfigurationException.Invalid(
                $"Element '{element.Name}' of type '{type}' cannot contain child elements.");
        }

        var value = element.Value;
        switch (type)
        {
            case null:
            case "string":
                return new StringNode(value);
            case "number":
                var number = value.Trim();
                if (!DocumentRules.IsValidNumber(number))
                {
                    throw ConfigurationException.Invalid($"Element '{element.Name}' is not a valid number.");
                }
                return new NumberNode(number);
            case "boolean":
                return value.Trim() switch
                {
                    "true" => new BooleanNode(true),
                    "false" => new BooleanNode(false),
                    _ => throw ConfigurationException.Invalid(
                        $"Element '{element.Name}' must be 'true' or 'false'.")
                };
            case "null":
                if (value.Length != 0)
                {
                    throw ConfigurationException.Invalid($"Null element '{element.Name}' must be empty.");
                }
                return NullNode.Instance;
            default:
                throw ConfigurationException.Invalid($"Unsupported type '{type}' on element '{element.Name}'.");
        }
    }

    private static ObjectNode ReadObject(XElement element, int depth)
    {
        DocumentRules.ValidateDepth(depth);
        EnsureNoMixedContent(element);
        var properties = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);

        foreach (var child in element.Elements())
        {
            var key = child.Name.LocalName;
            DocumentRules.ValidateKey(key);
            if (!properties.TryAdd(key, Read(child, depth + 1)))
            {
                throw ConfigurationException.Invalid(
                    $"Duplicate key '{key}'. Use an element with type=\"array\" and <item> children for lists.");
            }
        }

        return new ObjectNode(properties);
    }

    private static string? GetTypeAttribute(XElement element)
    {
        if (element.Name.Namespace != XNamespace.None)
        {
            throw ConfigurationException.Invalid("XML namespaces are not supported.");
        }

        string? type = null;
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Name != "type")
            {
                throw ConfigurationException.Invalid(
                    $"Unsupported attribute '{attribute.Name}' on element '{element.Name}'. Only the 'type' attribute is supported.");
            }

            type = attribute.Value;
        }

        return type;
    }

    private static void EnsureNoMixedContent(XElement element)
    {
        foreach (var text in element.Nodes().OfType<XText>())
        {
            if (!string.IsNullOrWhiteSpace(text.Value))
            {
                throw ConfigurationException.Invalid(
                    $"Element '{element.Name}' cannot contain both text and child elements.");
            }
        }
    }

    private static XElement WriteElement(string name, ConfigNode node)
    {
        return node switch
        {
            ObjectNode obj => new XElement(
                name,
                obj.Properties.Count == 0 ? new XAttribute("type", "object") : null,
                obj.Properties.Select(property => WriteElement(property.Key, property.Value))),
            ArrayNode array => new XElement(
                name,
                new XAttribute("type", "array"),
                array.Items.Select(item => WriteElement("item", item))),
            StringNode text => new XElement(name, text.Value),
            NumberNode number => new XElement(name, new XAttribute("type", "number"), number.Value),
            BooleanNode boolean => new XElement(
                name,
                new XAttribute("type", "boolean"),
                boolean.Value ? "true" : "false"),
            NullNode => new XElement(name, new XAttribute("type", "null")),
            _ => throw new InvalidOperationException($"Unsupported configuration node: {node.GetType().Name}.")
        };
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
