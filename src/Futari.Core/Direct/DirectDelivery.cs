using System.Security.Cryptography;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Vault;

namespace Futari.Core.Direct;

/// <summary>
/// Entrega directa entre PCs por Tailscale. Enviar = cifrar, poner en la cola y tratar de entregar ya;
/// si la otra PC no está en línea, el sobre espera en la cola y se reintenta después.
/// </summary>
public sealed class DirectDelivery(DeviceKeyStore keys, IVault vault, ContactBook contacts, Outbox outbox, IDirectClient client)
{
    private readonly SemaphoreSlim _flushLock = new(1, 1);

    public async Task<FlushResult> SendAsync(Contact to, EnvelopeMetadata metadata, byte[] media, CancellationToken ct = default)
    {
        var envelope = Envelope.Seal(keys.PrivateKey, Base64Url.Decode(to.PublicKey), metadata, media);
        var messageId = Envelope.MessageId(envelope);

        // La copia va primero: en cuanto está en la cola, otro reintento podría entregarlo.
        await vault.AddSentAsync(to.PublicKey, metadata, media, messageId, ct);
        try
        {
            outbox.Enqueue(to.Id, envelope, messageId);
        }
        catch
        {
            await vault.RemoveSentAsync(messageId, CancellationToken.None);
            throw;
        }

        return await FlushAsync(ct);
    }

    /// <summary>
    /// Borra algo que enviaste, para los dos. Tu copia se borra cuando el otro dispositivo confirma.
    /// Se pide aunque el envío siga en la cola: pudo haber llegado sin que recibiéramos la confirmación.
    /// </summary>
    public async Task<FlushResult> DeleteForBothAsync(Contact to, string messageId, CancellationToken ct = default)
    {
        await _flushLock.WaitAsync(ct);
        try
        {
            outbox.EnqueueDelete(to.Id, DeleteRequest.Seal(keys, Base64Url.Decode(to.PublicKey), messageId), messageId);
            await vault.SetSentStatusAsync(messageId, SentStatus.DeletePending, ct);
        }
        finally
        {
            _flushLock.Release();
        }

        return await FlushAsync(ct);
    }

    /// <summary>Intenta entregar todo lo que está en la cola.</summary>
    public async Task<FlushResult> FlushAsync(CancellationToken ct = default)
    {
        await _flushLock.WaitAsync(ct);
        try
        {
            var delivered = 0;
            var deleted = 0;
            var refused = new List<string>();
            var offline = new List<string>();

            foreach (var contact in contacts.List())
            {
                var pending = outbox.Pending(contact.Id);
                if (pending.Count == 0)
                {
                    continue;
                }

                if (contact.Address is null || !PeerAddress.TryParse(contact.Address, out var address))
                {
                    offline.Add($"{contact.Name} (sin dirección)");
                    continue;
                }

                foreach (var file in pending)
                {
                    var status = await client.DeliverAsync(address, await File.ReadAllBytesAsync(file, ct), ct);
                    if (status is null or DeliveryStatus.ServerError)
                    {
                        offline.Add(contact.Name);
                        break; // No está en línea: el resto de su cola espera.
                    }

                    var accepted = status == DeliveryStatus.Accepted;
                    var (messageId, isDelete) = Outbox.Describe(file);
                    if (messageId is not null && isDelete && accepted)
                    {
                        await vault.RemoveSentAsync(messageId, ct);
                    }
                    else if (messageId is not null)
                    {
                        var state = isDelete ? SentStatus.DeleteRefused : accepted ? SentStatus.Delivered : SentStatus.Refused;
                        await vault.SetSentStatusAsync(messageId, state, ct);
                    }

                    outbox.Remove(file);
                    if (!accepted)
                    {
                        refused.Add($"{contact.Name}: {Describe(status.Value, isDelete)}");
                    }
                    else if (isDelete)
                    {
                        deleted++;
                    }
                    else
                    {
                        delivered++;
                    }
                }
            }

            return new FlushResult(delivered, outbox.CountAll(), offline, refused, deleted);
        }
        finally
        {
            _flushLock.Release();
        }
    }

    /// <summary>Procesa un sobre recibido por el <see cref="InboxServer"/>.</summary>
    public async Task<(DeliveryStatus Status, ImportOutcome? Outcome)> ReceiveAsync(byte[] envelope, CancellationToken ct = default)
    {
        try
        {
            return (DeliveryStatus.Accepted, await vault.ImportEnvelopeAsync(envelope, contacts, ct));
        }
        catch (UnknownSenderException)
        {
            return (DeliveryStatus.UnknownSender, null);
        }
        catch (Exception ex) when (ex is CryptographicException or InvalidDataException or System.Text.Json.JsonException)
        {
            return (DeliveryStatus.Rejected, null);
        }
    }

    private static string Describe(DeliveryStatus status, bool isDelete) => status switch
    {
        DeliveryStatus.Rejected when isDelete => "no pudo borrarlo: necesita la versión nueva de Futari",
        DeliveryStatus.UnknownSender => "no te tiene en sus contactos",
        DeliveryStatus.Rejected => "rechazó el archivo (¿cambió de dispositivo o reinstaló la app?)",
        DeliveryStatus.TooLarge => "el archivo es demasiado grande para su dispositivo",
        _ => status.ToString(),
    };
}

/// <param name="Delivered">Sobres entregados en este intento.</param>
/// <param name="StillPending">Sobres que siguen en la cola.</param>
/// <param name="Offline">Contactos que no respondieron (se reintentará).</param>
/// <param name="Refused">Sobres que el otro dispositivo rechazó y se descartaron.</param>
/// <param name="Deleted">Envíos tuyos que el otro dispositivo confirmó haber borrado.</param>
public sealed record FlushResult(int Delivered, int StillPending, IReadOnlyList<string> Offline, IReadOnlyList<string> Refused, int Deleted = 0);
