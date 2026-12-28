using System.Text;
using ConfigurationApi.Errors;

namespace ConfigurationApi.Http;

public static class RequestBodyReader
{
    public const int MaxBytes = 1024 * 1024;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static async Task<string> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaxBytes)
        {
            throw TooLarge();
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int count;

        while ((count = await request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaxBytes)
            {
                throw TooLarge();
            }

            buffer.Write(chunk, 0, count);
        }

        try
        {
            var content = Utf8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            return content.StartsWith('\uFEFF') ? content[1..] : content;
        }
        catch (DecoderFallbackException)
        {
            throw ConfigurationException.Invalid("The request body is not valid UTF-8.");
        }
    }

    private static ConfigurationException TooLarge() =>
        new(ErrorKind.PayloadTooLarge, "The request body must not exceed 1 MB.");
}
