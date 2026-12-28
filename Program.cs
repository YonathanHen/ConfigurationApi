using ConfigurationApi.Formats;
using ConfigurationApi.Http;
using ConfigurationApi.Services;
using ConfigurationApi.Storage;
using Microsoft.AspNetCore.WebUtilities;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = RequestBodyReader.MaxBytes;
});

builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));

builder.Services.AddSingleton<IConfigurationFormat, JsonConfigurationFormat>();
builder.Services.AddSingleton<IConfigurationFormat, XmlConfigurationFormat>();
builder.Services.AddSingleton<ConfigurationFormats>();
builder.Services.AddSingleton<IConfigurationRepository, FileConfigurationRepository>();
builder.Services.AddScoped<IConfigurationService, ConfigurationService>();
builder.Services.AddSingleton<ContentNegotiator>();
builder.Services.AddSingleton<ErrorResponseWriter>();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers();

var app = builder.Build();

// Initialize storage at startup so configuration errors fail immediately.
_ = app.Services.GetRequiredService<IConfigurationRepository>();

app.UseExceptionHandler();
app.UseStatusCodePages(async statusContext =>
{
    var context = statusContext.HttpContext;
    var writer = context.RequestServices.GetRequiredService<ErrorResponseWriter>();
    var status = context.Response.StatusCode;
    await writer.WriteAsync(context, status, ReasonPhrases.GetReasonPhrase(status));
});

app.MapControllers();

app.Run();

public partial class Program;
