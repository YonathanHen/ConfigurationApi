using System.Globalization;
using ConfigurationApi.Models;
using Microsoft.AspNetCore.WebUtilities;

namespace ConfigurationApi.Http;

public sealed class ErrorResponseWriter(ContentNegotiator negotiator)
{
    public async Task WriteAsync(HttpContext context, int statusCode, string detail)
    {
        var format = negotiator.GetErrorFormat(context.Request);
        var body = new ObjectNode(new Dictionary<string, ConfigNode>
        {
            ["status"] = new NumberNode(statusCode.ToString(CultureInfo.InvariantCulture)),
            ["title"] = new StringNode(ReasonPhrases.GetReasonPhrase(statusCode)),
            ["detail"] = new StringNode(detail)
        });

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = $"{format.MediaType}; charset=utf-8";
        await context.Response.WriteAsync(format.Serialize(body), context.RequestAborted);
    }
}
