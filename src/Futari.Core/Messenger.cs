using System.Security.Cryptography;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Relay;
using Futari.Core.Vault;

namespace Futari.Core;

/// <summary>Une bóveda, contactos y relay: enviar a un contacto y recibir lo pendiente.</summary>
public sealed class Messenger(DeviceKeyStore keys, IVault vault, ContactBook contacts, IRelayClient relay)
{
    public string OwnMailboxId { get; } = Mailbox.IdFor(keys.PublicKey);

    /// <summary>Cifra el archivo para el contacto y lo sube a su buzón. El archivo original no se toca.</summary>
    public async Task SendAsync(Contact to, EnvelopeMetadata metadata, byte[] media, CancellationToken ct = default)
    {
        var recipientKey = Base64Url.Decode(to.PublicKey);
        var envelope = Envelope.Seal(keys.PrivateKey, recipientKey, metadata, media);
        await relay.UploadAsync(Mailbox.IdFor(recipientKey), envelope, ct);
    }

    /// <summary>
    /// Descarga lo pendiente del buzón propio y lo guarda en la bóveda.
    /// Los sobres de remitentes desconocidos se dejan en el relay (por si agregas el contacto después);
    /// los dañados o que no son para esta PC se borran.
    /// </summary>
    public async Task<ReceiveResult> ReceiveAsync(CancellationToken ct = default)
    {
        var imported = new List<VaultItem>();
        var unknownSenders = new HashSet<string>();
        var rejected = 0;

        foreach (var blob in await relay.ListAsync(OwnMailboxId, ct))
        {
            var envelope = await relay.DownloadAsync(OwnMailboxId, blob.Id, ct);
            try
            {
                imported.Add(await vault.ImportEnvelopeAsync(envelope, contacts, ct));
            }
            catch (UnknownSenderException ex)
            {
                unknownSenders.Add(ex.SenderFingerprint);
                continue;
            }
            catch (Exception ex) when (ex is CryptographicException or InvalidDataException or System.Text.Json.JsonException)
            {
                rejected++;
            }

            await relay.DeleteAsync(OwnMailboxId, blob.Id, ct);
        }

        return new ReceiveResult(imported, unknownSenders.ToList(), rejected);
    }
}

public sealed record ReceiveResult(IReadOnlyList<VaultItem> Imported, IReadOnlyList<string> UnknownSenderFingerprints, int Rejected);
