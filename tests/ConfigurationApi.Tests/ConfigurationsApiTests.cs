using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ConfigurationApi.Tests;

public sealed class ConfigurationsApiTests : IDisposable
{
    private const string Json = "application/json";
    private const string Xml = "application/xml";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "configuration-api-tests", Guid.NewGuid().ToString("N"));
    private WebApplicationFactory<Program> _factory;
    private HttpClient _client;

    public ConfigurationsApiTests()
    {
        _factory = CreateFactory();
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task CrudLifecyclePersistsAndDeletesFiles()
    {
        var created = await Send(HttpMethod.Post, "/api/configurations?name=radar", """{"timeout":30}""", Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);
        Assert.True(File.Exists(Path.Combine(_directory, "radar.json")));

        var read = await _client.GetAsync(created.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(30, JsonNode.Parse(await read.Content.ReadAsStringAsync())!["timeout"]!.GetValue<int>());

        var updated = await Send(HttpMethod.Put, "/api/configurations/radar",
            "<configuration><timeout type=\"number\">60</timeout></configuration>", Xml);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.False(File.Exists(Path.Combine(_directory, "radar.json")));
        Assert.True(File.Exists(Path.Combine(_directory, "radar.xml")));

        var list = await Send(HttpMethod.Get, "/api/configurations", accept: Xml);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var listXml = XElement.Parse(await list.Content.ReadAsStringAsync());
        Assert.Equal("radar", listXml.Descendants("name").Single().Value);

        var deleted = await _client.DeleteAsync("/api/configurations/radar");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(Directory.GetFiles(_directory));

        var missing = await _client.GetAsync("/api/configurations/radar");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task ConversionPreservesAllValueTypes()
    {
        const string original = """
            {
              "name": "Radar",
              "numericText": "0012",
              "timeout": 30.5,
              "enabled": true,
              "optional": null,
              "hosts": ["a", "b", {"port": 80}],
              "emptyList": [],
              "emptyObject": {},
              "emptyText": ""
            }
            """;

        var created = await Send(HttpMethod.Post, "/api/configurations?name=radar", original, Json, Xml);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(Xml, created.Content.Headers.ContentType?.MediaType);
        var xml = await created.Content.ReadAsStringAsync();

        var converted = await Send(HttpMethod.Post, "/api/configurations?name=copy", xml, Xml, Json);
        Assert.Equal(HttpStatusCode.Created, converted.StatusCode);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse(original),
            JsonNode.Parse(await converted.Content.ReadAsStringAsync())));

        var query = await _client.GetAsync("/api/configurations/radar?format=xml");
        Assert.Equal(Xml, query.Content.Headers.ContentType?.MediaType);

        var stored = await _client.GetAsync("/api/configurations/copy");
        Assert.Equal(Xml, stored.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PlainXmlIsAccepted()
    {
        await Send(HttpMethod.Post, "/api/configurations?name=plain",
            "<configuration><database><host>localhost</host></database></configuration>", Xml);

        var response = await Send(HttpMethod.Get, "/api/configurations/plain", accept: Json);
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("localhost", json!["database"]!["host"]!.GetValue<string>());
    }

    [Fact]
    public async Task DataSurvivesApplicationRestart()
    {
        await Send(HttpMethod.Post, "/api/configurations?name=persistent", """{"value":1}""", Json);

        _client.Dispose();
        await _factory.DisposeAsync();
        _factory = CreateFactory();
        _client = _factory.CreateClient();

        var response = await _client.GetAsync("/api/configurations/persistent");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/configurations?name=bad", "{", Json, 400)]
    [InlineData("POST", "/api/configurations?name=bad", "", Json, 400)]
    [InlineData("POST", "/api/configurations?name=bad", "[1,2]", Json, 400)]
    [InlineData("POST", "/api/configurations?name=bad", "{\"a\":1,\"a\":2}", Json, 400)]
    [InlineData("POST", "/api/configurations?name=bad", "{\"bad key\":1}", Json, 400)]
    [InlineData("POST", "/api/configurations?name=bad", "<configuration>", Xml, 400)]
    [InlineData("POST", "/api/configurations?name=bad", "<!DOCTYPE configuration [<!ENTITY x \"y\">]><configuration><a>&x;</a></configuration>", Xml, 400)]
    [InlineData("POST", "/api/configurations", "{}", Json, 400)]
    [InlineData("POST", "/api/configurations?name=..%2Fescape", "{}", Json, 400)]
    [InlineData("POST", "/api/configurations?name=con", "{}", Json, 400)]
    [InlineData("POST", "/api/configurations?name=bad", "hello", "text/plain", 415)]
    [InlineData("POST", "/api/configurations?name=bad", "{}", null, 415)]
    [InlineData("PUT", "/api/configurations/missing", "{}", Json, 404)]
    [InlineData("DELETE", "/api/configurations/missing", null, null, 404)]
    [InlineData("GET", "/api/configurations?format=yaml", null, null, 400)]
    [InlineData("GET", "/unknown", null, null, 404)]
    [InlineData("PATCH", "/api/configurations", null, null, 405)]
    public async Task InvalidRequestsReturnAppropriateErrors(
        string method, string path, string? body, string? contentType, int expectedStatus)
    {
        var response = await Send(new HttpMethod(method), path, body, contentType);
        Assert.Equal(expectedStatus, (int)response.StatusCode);

        var error = JsonNode.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedStatus, error!["status"]!.GetValue<int>());
    }

    [Fact]
    public async Task DuplicateCreationReturnsConflictAndKeepsOriginal()
    {
        await Send(HttpMethod.Post, "/api/configurations?name=radar", """{"value":1}""", Json);
        var duplicate = await Send(HttpMethod.Post, "/api/configurations?name=radar",
            "<configuration><value>2</value></configuration>", Xml, Xml);

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(Xml, duplicate.Content.Headers.ContentType?.MediaType);

        var read = await _client.GetStringAsync("/api/configurations/radar");
        Assert.Equal(1, JsonNode.Parse(read)!["value"]!.GetValue<int>());
    }

    [Fact]
    public async Task UnsupportedAcceptDoesNotCreateConfiguration()
    {
        var response = await Send(HttpMethod.Post, "/api/configurations?name=radar", "{}", Json, "text/html");
        Assert.Equal(HttpStatusCode.NotAcceptable, response.StatusCode);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task AcceptHeaderRespectsQualityValues()
    {
        await Send(HttpMethod.Post, "/api/configurations?name=radar", "{}", Json);

        var response = await Send(HttpMethod.Get, "/api/configurations/radar",
            accept: "application/json;q=0.2, application/xml;q=0.8");
        Assert.Equal(Xml, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task OversizedRequestIsRejected()
    {
        var body = "{\"value\":\"" + new string('a', 1024 * 1024) + "\"}";
        var response = await Send(HttpMethod.Post, "/api/configurations?name=large", body, Json);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task ConcurrentCreationAllowsOnlyOneWinner()
    {
        var requests = Enumerable.Range(0, 10).Select(_ =>
            Send(HttpMethod.Post, "/api/configurations?name=shared", "{}", Json));

        var responses = await Task.WhenAll(requests);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(9, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
    }

    private async Task<HttpResponseMessage> Send(
        HttpMethod method, string path, string? body = null, string? contentType = null, string? accept = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
            if (contentType is not null)
            {
                request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            }
        }

        if (accept is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept", accept);
        }

        return await _client.SendAsync(request);
    }

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Storage:Directory", _directory);
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
        });

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
