using ConfigurationApi.Errors;
using ConfigurationApi.Formats;
using ConfigurationApi.Http;
using ConfigurationApi.Models;
using ConfigurationApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace ConfigurationApi.Controllers;

[ApiController]
[Route("api/configurations")]
public sealed class ConfigurationsController(
    IConfigurationService service,
    ContentNegotiator negotiator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var format = negotiator.GetResponseFormat(Request);
        var configurations = await service.ListAsync(cancellationToken);

        var items = configurations.Select(configuration => (ConfigNode)new ObjectNode(
            new Dictionary<string, ConfigNode>
            {
                ["name"] = new StringNode(configuration.Name),
                ["format"] = new StringNode(configuration.Format)
            })).ToList();

        var result = new ObjectNode(new Dictionary<string, ConfigNode>
        {
            ["configurations"] = new ArrayNode(items)
        });

        return FormatResponse(result, format, StatusCodes.Status200OK);
    }

    [HttpGet("{name}")]
    public async Task<IActionResult> Get(string name, CancellationToken cancellationToken)
    {
        var document = await service.GetAsync(name, cancellationToken);
        var format = negotiator.GetResponseFormat(Request, document.Format);
        return FormatResponse(document.Content, format, StatusCodes.Status200OK);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromQuery] string? name, CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("name", out var names) && names.Count != 1)
        {
            throw ConfigurationException.Invalid("The 'name' query parameter must be specified once.");
        }

        var inputFormat = negotiator.GetRequestFormat(Request);
        var outputFormat = negotiator.GetResponseFormat(Request, inputFormat);
        var body = await RequestBodyReader.ReadAsync(Request, cancellationToken);

        var document = await service.CreateAsync(name, inputFormat, body, cancellationToken);

        Response.Headers.Location = Url.ActionLink(nameof(Get), values: new { name = document.Name });
        return FormatResponse(document.Content, outputFormat, StatusCodes.Status201Created);
    }

    [HttpPut("{name}")]
    public async Task<IActionResult> Update(string name, CancellationToken cancellationToken)
    {
        var inputFormat = negotiator.GetRequestFormat(Request);
        var outputFormat = negotiator.GetResponseFormat(Request, inputFormat);
        var body = await RequestBodyReader.ReadAsync(Request, cancellationToken);

        var document = await service.UpdateAsync(name, inputFormat, body, cancellationToken);
        return FormatResponse(document.Content, outputFormat, StatusCodes.Status200OK);
    }

    [HttpDelete("{name}")]
    public async Task<IActionResult> Delete(string name, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(name, cancellationToken);
        return NoContent();
    }

    private ContentResult FormatResponse(ObjectNode content, IConfigurationFormat format, int statusCode)
    {
        Response.Headers.Vary = "Accept";
        return new ContentResult
        {
            StatusCode = statusCode,
            Content = format.Serialize(content),
            ContentType = $"{format.MediaType}; charset=utf-8"
        };
    }
}
