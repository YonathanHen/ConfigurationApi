namespace ConfigurationApi.Models;

// A format-independent representation of a configuration document.
public abstract record ConfigNode;

public sealed record ObjectNode(IReadOnlyDictionary<string, ConfigNode> Properties) : ConfigNode;

public sealed record ArrayNode(IReadOnlyList<ConfigNode> Items) : ConfigNode;

public sealed record StringNode(string Value) : ConfigNode;

public sealed record NumberNode(string Value) : ConfigNode;

public sealed record BooleanNode(bool Value) : ConfigNode;

public sealed record NullNode : ConfigNode
{
    public static readonly NullNode Instance = new();
}
