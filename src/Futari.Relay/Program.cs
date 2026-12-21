using System.Security.Cryptography;
using System.Text;
using Futari.Relay;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RelayOptions>(builder.Configuration.GetSection(RelayOptions.Section));
builder.Services.AddSingleton<BlobStore>();
builder.Services.AddHostedService<ExpiredBlobCleaner>();

var maxBytes = builder.Configuration.GetValue($"{RelayOptions.Section}:MaxBlobSizeMb", 500) * 1024L * 1024L;
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxBytes);
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxBytes);

var app = builder.Build();

var options = app.Services.GetRequiredService<IOptions<RelayOptions>>().Value;
if (string.IsNullOrWhiteSpace(options.AccessKey) || options.AccessKey.Length < 24)
{
    throw new InvalidOperationException(
        "Configura Relay:AccessKey con al menos 24 caracteres (variable de entorno Relay__AccessKey).");
}

// El relay solo guarda sobres cifrados de forma temporal; nunca ve contenido en claro.
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

var mailboxes = app.MapGroup("/mailboxes/{mailboxId}")
    .AddEndpointFilter(async (context, next) =>
    {
        var http = context.HttpContext;
        var provided = http.Request.Headers[RelayHeaders.AccessKey].ToString();
        if (!FixedTimeEquals(provided, options.AccessKey))
        {
            return Results.Unauthorized();
        }

        var mailboxId = http.GetRouteValue("mailboxId") as string;
        if (!BlobStore.IsValidMailboxId(mailboxId))
        {
            return Results.BadRequest("Buzón inválido.");
        }

        return await next(context);
    });

mailboxes.MapPost("/blobs", async (string mailboxId, HttpRequest request, BlobStore store, CancellationToken ct) =>
{
    if (request.ContentLength is 0)
    {
        return Results.BadRequest("Cuerpo vacío.");
    }

    var blob = await store.SaveAsync(mailboxId, request.Body, ct);
    return Results.Created($"/mailboxes/{mailboxId}/blobs/{blob.Id:N}", blob);
});

mailboxes.MapGet("/blobs", (string mailboxId, BlobStore store) => Results.Ok(store.List(mailboxId)));

mailboxes.MapGet("/blobs/{blobId:guid}", (string mailboxId, Guid blobId, BlobStore store) =>
    store.Open(mailboxId, blobId) is { } stream
        ? Results.Stream(stream, "application/octet-stream")
        : Results.NotFound());

mailboxes.MapDelete("/blobs/{blobId:guid}", (string mailboxId, Guid blobId, BlobStore store) =>
    store.Delete(mailboxId, blobId) ? Results.NoContent() : Results.NotFound());

app.Run();

static bool FixedTimeEquals(string a, string b)
    => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(a)),
        SHA256.HashData(Encoding.UTF8.GetBytes(b)));

public partial class Program;
