namespace ConfigurationApi.Errors;

public enum ErrorKind
{
    Validation,
    NotFound,
    Conflict,
    UnsupportedMediaType,
    NotAcceptable,
    PayloadTooLarge
}

public sealed class ConfigurationException(ErrorKind kind, string message) : Exception(message)
{
    public ErrorKind Kind { get; } = kind;

    public static ConfigurationException Invalid(string message) =>
        new(ErrorKind.Validation, message);
}
