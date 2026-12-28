using ConfigurationApi.Errors;
using ConfigurationApi.Formats;
using Microsoft.Net.Http.Headers;

namespace ConfigurationApi.Http;

public sealed class ContentNegotiator(ConfigurationFormats formats)
{
    public IConfigurationFormat GetRequestFormat(HttpRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ContentType))
        {
            throw Unsupported("Content-Type is required. Use application/json or application/xml.");
        }

        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType))
        {
            throw Unsupported("Content-Type is invalid.");
        }

        var format = formats.FindByMediaType(contentType.MediaType.Value ?? string.Empty)
            ?? throw Unsupported(
                $"Unsupported Content-Type. Supported types: {string.Join(", ", formats.All.Select(f => f.MediaType))}.");

        var charset = contentType.Charset.Value?.Trim('"');
        if (!string.IsNullOrEmpty(charset) && !string.Equals(charset, "utf-8", StringComparison.OrdinalIgnoreCase))
        {
            throw Unsupported("Only UTF-8 request bodies are supported.");
        }

        return format;
    }

    public IConfigurationFormat GetResponseFormat(HttpRequest request, IConfigurationFormat? preferred = null)
    {
        preferred ??= formats.Default;

        if (request.Query.TryGetValue("format", out var queryFormat))
        {
            if (queryFormat.Count != 1)
            {
                throw ConfigurationException.Invalid("The 'format' query parameter must be specified once.");
            }

            return formats.GetByName(queryFormat.ToString());
        }

        var accept = request.Headers.Accept;
        if (accept.Count == 0 || accept.All(string.IsNullOrWhiteSpace))
        {
            return preferred;
        }

        if (!MediaTypeHeaderValue.TryParseList(accept.Select(value => value ?? string.Empty).ToList(), out var ranges))
        {
            throw ConfigurationException.Invalid("The Accept header is invalid.");
        }

        IConfigurationFormat? best = null;
        double bestQuality = 0;

        // Prefer the stored format when the client gives multiple formats the same priority.
        var candidates = new[] { preferred }.Concat(formats.All.Where(format => format != preferred));

        foreach (var candidate in candidates)
        {
            var quality = GetQuality(candidate, ranges);
            if (quality > bestQuality)
            {
                best = candidate;
                bestQuality = quality;
            }
        }

        return best ?? throw new ConfigurationException(
            ErrorKind.NotAcceptable,
            $"The requested response format is not supported. Supported types: {string.Join(", ", formats.All.Select(f => f.MediaType))}.");
    }

    public IConfigurationFormat GetErrorFormat(HttpRequest request)
    {
        try
        {
            return GetResponseFormat(request);
        }
        catch (ConfigurationException)
        {
            // If the response format itself is invalid, still try to honor a valid Accept header.
            if (request.Query.ContainsKey("format"))
            {
                foreach (var format in formats.All)
                {
                    if (request.Headers.Accept.Any(value =>
                        value is not null && value.Contains(format.MediaType, StringComparison.OrdinalIgnoreCase)))
                    {
                        return format;
                    }
                }
            }

            return formats.Default;
        }
    }

    private static double GetQuality(IConfigurationFormat format, IList<MediaTypeHeaderValue> ranges)
    {
        var bestSpecificity = -1;
        double quality = 0;

        foreach (var range in ranges)
        {
            var rangeQuality = range.Quality ?? 1;
            if (rangeQuality < 0 || rangeQuality > 1)
            {
                throw ConfigurationException.Invalid("Accept quality values must be between 0 and 1.");
            }

            var specificity = GetSpecificity(format, range);
            if (specificity > bestSpecificity)
            {
                bestSpecificity = specificity;
                quality = rangeQuality;
            }
            else if (specificity >= 0 && specificity == bestSpecificity)
            {
                quality = Math.Max(quality, rangeQuality);
            }
        }

        return quality;
    }

    private static int GetSpecificity(IConfigurationFormat format, MediaTypeHeaderValue range)
    {
        var separator = format.MediaType.IndexOf('/');
        var type = format.MediaType[..separator];
        var subtype = format.MediaType[(separator + 1)..];

        var rangeType = range.Type.Value;
        var rangeSubtype = range.SubType.Value;

        if (rangeType == "*" && rangeSubtype == "*")
        {
            return 0;
        }

        if (!string.Equals(rangeType, type, StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        if (rangeSubtype == "*")
        {
            return 1;
        }

        return string.Equals(rangeSubtype, subtype, StringComparison.OrdinalIgnoreCase) ? 2 : -1;
    }

    private static ConfigurationException Unsupported(string message) =>
        new(ErrorKind.UnsupportedMediaType, message);
}
