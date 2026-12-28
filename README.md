# Configuration API

A self-hosted ASP.NET Core REST API for managing JSON and XML configuration files. Configurations are persisted to the local filesystem.

## Build and run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet restore
dotnet build
dotnet run --project ConfigurationApi.csproj
```

The API listens on `http://localhost:5181` using the built-in Kestrel server.

Run the tests:

```bash
dotnet test ConfigurationApi.sln
```

To publish and run the application independently of the project files:

```bash
dotnet publish ConfigurationApi.csproj -c Release -o publish
cd publish
dotnet ConfigurationApi.dll
```

## API

| Method | Path | Description | Success |
|---|---|---|---|
| `POST` | `/api/configurations?name={name}` | Create a configuration | `201 Created` with a `Location` header |
| `GET` | `/api/configurations` | List configuration names and stored formats | `200 OK` |
| `GET` | `/api/configurations/{name}` | Read a configuration | `200 OK` |
| `PUT` | `/api/configurations/{name}` | Replace an existing configuration | `200 OK` |
| `DELETE` | `/api/configurations/{name}` | Delete a configuration | `204 No Content` |

The request and response bodies contain the configuration document itself.

Names must be 1–64 characters: lowercase letters, digits, `_`, and `-`, starting with a letter or a digit. Reserved system file names such as `con` are rejected. Each name identifies one configuration, regardless of its format.

## Selecting a format

- **`Content-Type`** specifies the format of a submitted document. The file is saved in this format. Use `application/json` or `application/xml`.
- **`Accept`** specifies the format of the response, including quality priorities such as `application/xml;q=0.9`.
- **`?format=json`** or **`?format=xml`** is an alternative way to select the response format. It takes precedence over `Accept`.
- If the client does not specify a response format, a single configuration is returned in its stored format. The list endpoint defaults to JSON.

Reading a configuration in another format converts only the response and does not change the stored file. Updating a configuration with a different `Content-Type` changes its stored format.

## Examples

The following examples use Bash. In Windows PowerShell, use `curl.exe` instead of `curl`, or use the PowerShell examples below.

```bash
# Create a JSON configuration
curl -i -X POST "http://localhost:5181/api/configurations?name=radar" \
  -H "Content-Type: application/json" \
  -d '{"appName":"Radar","timeout":30,"enabled":true}'

# Read it as XML
curl "http://localhost:5181/api/configurations/radar" \
  -H "Accept: application/xml"

# Create an XML configuration
curl -i -X POST "http://localhost:5181/api/configurations?name=camera" \
  -H "Content-Type: application/xml" \
  -d '<configuration><host>localhost</host><port type="number">8080</port></configuration>'

# List all configurations
curl "http://localhost:5181/api/configurations"

# Replace an existing configuration
curl -X PUT "http://localhost:5181/api/configurations/radar" \
  -H "Content-Type: application/json" \
  -d '{"appName":"Radar","timeout":60}'

# Delete a configuration
curl -i -X DELETE "http://localhost:5181/api/configurations/radar"
```

PowerShell:

```powershell
Invoke-RestMethod -Method Post -Uri "http://localhost:5181/api/configurations?name=radar" `
  -ContentType "application/json" -Body '{"appName":"Radar","timeout":30}'

Invoke-RestMethod -Uri "http://localhost:5181/api/configurations/radar?format=xml"
```

## Document format

A JSON configuration must have an object at its root. An XML configuration must have a `<configuration>` root element.

```json
{
  "appName": "Radar",
  "timeout": 30,
  "enabled": true,
  "hosts": ["server-a", "server-b"],
  "optional": null
}
```

The equivalent XML is:

```xml
<configuration>
  <appName>Radar</appName>
  <timeout type="number">30</timeout>
  <enabled type="boolean">true</enabled>
  <hosts type="array">
    <item>server-a</item>
    <item>server-b</item>
  </hosts>
  <optional type="null" />
</configuration>
```

XML values without a `type` attribute are treated as strings, or as objects if they contain child elements. The optional `type` attribute preserves data types when converting between formats. Supported types are `string`, `number`, `boolean`, `null`, `object`, and `array`.

To allow conversion in both directions, both formats share these rules:

- Keys start with an English letter or `_` and contain only English letters, digits, `_`, `.`, or `-`.
- Duplicate keys are rejected.
- XML namespaces and attributes other than `type` are not supported.
- XML DTDs are disabled.
- Maximum nesting depth is 32 levels.
- Maximum request size is 1 MB. Requests must use UTF-8.

## Errors

Errors contain `status`, `title`, and `detail`, returned as JSON or XML according to the requested response format. If that format cannot be determined, errors are returned as JSON. XML errors use the same `<configuration>` root element as other XML responses.

| Status | Meaning |
|---|---|
| `400 Bad Request` | Empty body, malformed document, invalid name, or invalid parameter |
| `404 Not Found` | The configuration or route does not exist |
| `405 Method Not Allowed` | The route does not support the HTTP method |
| `406 Not Acceptable` | The client requests an unsupported response format |
| `409 Conflict` | A configuration with the same name already exists |
| `413 Payload Too Large` | The request exceeds 1 MB |
| `415 Unsupported Media Type` | Missing or unsupported request content type or charset |
| `500 Internal Server Error` | Unexpected server or storage error; internal details are logged on the server |

## Storage

By default, files are saved in the `data` directory under the application's content root, for example `data/radar.json` and `data/camera.xml`. Files remain available after a restart.

Change `Storage:Directory` in `appsettings.json`, or override it when starting:

```bash
dotnet run --project ConfigurationApi.csproj -- --Storage:Directory=/path/to/configurations
```

## Design decisions

```text
Controllers/   HTTP requests, response status codes, and routing
Http/          Content negotiation, request body reading, and error responses
Services/      Validation and create/read/update/delete rules
Formats/       Parsing and serializing JSON and XML
Storage/       Reading and writing files
Models/        Format-independent configuration tree
```

- **Separation of responsibilities:** controllers handle HTTP, the service handles application rules, and the repository is the only component that accesses files.
- **Dependency inversion:** the controller and service depend on interfaces, which are connected through ASP.NET Core dependency injection.
- **Extensibility:** to add another format, implement `IConfigurationFormat` and register it in `Program.cs`.
- **Persistence:** each configuration is stored as a readable file in the format submitted by the client. Documents are saved in a normalized, indented form.
- **Concurrency and safe writes:** operations are serialized within the application process. Files are written to a temporary file and then moved into place, so a failed write does not leave a partially written file.
- **Update behavior:** `PUT` only replaces an existing configuration and returns `404` if it does not exist. Creating a configuration is done with `POST`.
- **Scope:** the application is intended to run as a single local instance. It does not include authentication or coordination between multiple server processes.
