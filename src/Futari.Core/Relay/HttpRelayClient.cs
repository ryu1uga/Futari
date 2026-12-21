using System.Net.Http.Headers;
using System.Net.Http.Json;
using Futari.Core.Crypto;

namespace Futari.Core.Relay;

/// <summary>Cliente HTTP del relay. No modifica el HttpClient recibido, así que se puede compartir.</summary>
public sealed class HttpRelayClient(HttpClient http, string relayUrl, string accessKey) : IRelayClient
{
    public const string AccessKeyHeader = "X-Futari-Key";

    private readonly Uri _baseUri = new(relayUrl.TrimEnd('/') + "/");

    public async Task UploadAsync(string mailboxId, byte[] envelope, CancellationToken ct = default)
    {
        using var content = new ByteArrayContent(envelope);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await SendAsync(HttpMethod.Post, $"mailboxes/{mailboxId}/blobs", content, ct);
    }

    public async Task<IReadOnlyList<PendingBlob>> ListAsync(string mailboxId, CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Get, $"mailboxes/{mailboxId}/blobs", null, ct);
        return await response.Content.ReadFromJsonAsync<List<PendingBlob>>(Envelope.JsonOptions, ct) ?? [];
    }

    public async Task<byte[]> DownloadAsync(string mailboxId, Guid blobId, CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Get, $"mailboxes/{mailboxId}/blobs/{blobId:N}", null, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task DeleteAsync(string mailboxId, Guid blobId, CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"mailboxes/{mailboxId}/blobs/{blobId:N}", null, ct);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(_baseUri, path)) { Content = content };
        request.Headers.Add(AccessKeyHeader, accessKey);

        var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        var status = (int)response.StatusCode;
        response.Dispose();
        throw new RelayException(status, body);
    }
}

public sealed class RelayException(int statusCode, string body)
    : Exception(statusCode switch
    {
        401 => "El relay rechazó la clave de acceso.",
        413 => "El archivo es demasiado grande para el relay.",
        _ => $"El relay respondió {statusCode}. {body}".Trim(),
    })
{
    public int StatusCode { get; } = statusCode;
}
