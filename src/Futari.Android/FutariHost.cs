using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using Android.Content;
using Futari.Core;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Direct;
using Futari.Core.Relay;
using Futari.Core.Settings;
using Futari.Core.Vault;

namespace Futari.Droid;

/// <summary>
/// Lo que vive mientras exista el proceso: claves, bóveda, buzón de entrada y reintentos.
/// Lo comparten las pantallas y el servicio en segundo plano.
/// </summary>
public sealed class FutariHost
{
    /// <summary>En un celular todo el archivo se cifra en memoria (hasta cuatro copias a la vez).</summary>
    public const long MaxMediaBytes = 100L * 1024 * 1024;

    private const string PreferencesName = "futari";
    private const string BackgroundKey = "receive-in-background";

    private static readonly Lock InstanceLock = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static FutariHost? _instance;

    private readonly Context _context;
    private readonly DirectDelivery _direct;
    private readonly SemaphoreSlim _applyLock = new(1, 1);
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private InboxServer? _server;
    private int _started;

    private FutariHost(Context context)
    {
        _context = context;

        // NoBackupFilesDir: privado de la app y excluido de las copias de seguridad.
        var root = Path.Combine(context.NoBackupFilesDir!.AbsolutePath, "futari");
        Keys = DeviceKeyStore.LoadOrCreate(Path.Combine(root, "device.json"), new KeystoreKeyProtector());
        Vault = new FileVault(Path.Combine(root, "vault"), Keys);
        Contacts = new ContactBook(Path.Combine(root, "contacts.bin"), Keys);
        Settings = new SettingsStore(Path.Combine(root, "settings.bin"), Keys);
        Outbox = new Outbox(Path.Combine(root, "outbox"));
        _direct = new DirectDelivery(Keys, Vault, Contacts, Outbox, new DirectClient());
    }

    public DeviceKeyStore Keys { get; }

    public IVault Vault { get; }

    public ContactBook Contacts { get; }

    public SettingsStore Settings { get; }

    public Outbox Outbox { get; }

    /// <summary>Último aviso para mostrar en la pantalla principal.</summary>
    public string LastMessage { get; private set; } = string.Empty;

    public string InboxState { get; private set; } = string.Empty;

    /// <summary>Cambió la bóveda, la cola o un aviso. Puede llegar desde cualquier hilo.</summary>
    public event Action? Changed;

    /// <exception cref="CryptographicException">Si la bóveda no se puede abrir en este celular.</exception>
    public static FutariHost Get(Context context)
    {
        lock (InstanceLock)
        {
            return _instance ??= new FutariHost(context.ApplicationContext!);
        }
    }

    // ---------- Segundo plano ----------

    public static bool ReceivesInBackground(Context context)
        => context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!.GetBoolean(BackgroundKey, true);

    public static void SetReceivesInBackground(Context context, bool value)
        => context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!.Edit()!.PutBoolean(BackgroundKey, value)!.Apply();

    // ---------- Arranque ----------

    /// <summary>Abre el buzón y empieza a reintentar cada minuto. Llamarlo otra vez no hace nada.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            await ApplySettingsAsync();
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            while (await timer.WaitForNextTickAsync())
            {
                await SyncAsync(silent: true);
            }
        });
    }

    /// <summary>Abre o cierra el buzón según el modo elegido en Ajustes.</summary>
    public async Task ApplySettingsAsync()
    {
        await _applyLock.WaitAsync();
        try
        {
            if (_server is not null)
            {
                await _server.DisposeAsync();
                _server = null;
            }

            InboxState = string.Empty;
            var settings = Settings.Load();
            if (settings.Mode == DeliveryMode.Direct)
            {
                try
                {
                    var server = new InboxServer(settings.ListenPort, OnEnvelopeReceivedAsync, MaxMediaBytes + (1024 * 1024));
                    server.Problem += message => Say($"Problema al recibir: {message}");
                    server.Start();
                    _server = server;
                    InboxState = $"escuchando en el puerto {settings.ListenPort}";
                }
                catch (SocketException)
                {
                    InboxState = $"no se pudo abrir el puerto {settings.ListenPort}; cámbialo en Ajustes";
                }
            }
        }
        catch (Exception ex)
        {
            Say($"No se pudieron aplicar los ajustes: {ex.Message}");
        }
        finally
        {
            _applyLock.Release();
        }

        Changed?.Invoke();
        await SyncAsync(silent: true);
    }

    private async Task<DeliveryStatus> OnEnvelopeReceivedAsync(byte[] envelope, CancellationToken ct)
    {
        var (status, outcome) = await _direct.ReceiveAsync(envelope, ct);
        if (outcome is { IsNew: true, Item: { } item })
        {
            Announce([item]);
        }
        else if (outcome is { DeletedBySender: true })
        {
            Say($"{NameOf(outcome.SenderKey)} borró algo que te había enviado");
        }
        else if (status == DeliveryStatus.UnknownSender)
        {
            Say("Alguien que no está en tus contactos intentó enviarte algo (rechazado)");
        }

        return status;
    }

    // ---------- Enviar ----------

    /// <summary>Cifra y envía. Devuelve el texto que resume cómo fue.</summary>
    /// <exception cref="RelayException">Si el relay rechaza el envío.</exception>
    public async Task<string> SendAsync(Contact to, EnvelopeMetadata metadata, byte[] media, CancellationToken ct = default)
    {
        var settings = Settings.Load();
        string message;
        if (settings.Mode == DeliveryMode.Relay)
        {
            await CreateRelay(settings).SendAsync(to, metadata, media, ct);
            message = $"Enviado a {to.Name}";
        }
        else
        {
            var result = await _direct.SendAsync(to, metadata, media, ct);
            message = result.Refused.Count > 0 ? $"Rechazado. {string.Join(". ", result.Refused)}"
                : Outbox.Pending(to.Id).Count > 0 ? $"{to.Name} no está en línea. Queda en cola y se enviará solo."
                : $"Enviado a {to.Name}";
        }

        Say(message);
        return message;
    }

    /// <summary>Borra algo que enviaste, para los dos. Devuelve el texto que resume cómo fue.</summary>
    /// <exception cref="RelayException">Si el relay no acepta el pedido.</exception>
    public async Task<string> DeleteForBothAsync(Contact to, string messageId, CancellationToken ct = default)
    {
        var settings = Settings.Load();
        string message;
        if (settings.Mode == DeliveryMode.Relay)
        {
            if (!settings.IsRelayConfigured)
            {
                throw new IOException("Primero configura el relay en Ajustes.");
            }

            await CreateRelay(settings).DeleteForBothAsync(to, messageId, ct);
            message = $"Se borró tu copia. La de {to.Name} se borrará cuando se conecte.";
        }
        else
        {
            var result = await _direct.DeleteForBothAsync(to, messageId, ct);
            var left = (await Vault.ListAsync(ct)).FirstOrDefault(i => i.IsSent && i.MessageId == messageId);
            message = left?.Sent switch
            {
                null => $"Borrado para los dos ({to.Name} lo confirmó)",
                SentStatus.DeletePending => $"{to.Name} no está en línea. Se borrará cuando se conecte.",
                _ => $"No se pudo borrar. {string.Join(". ", result.Refused)}",
            };
        }

        Say(message);
        return message;
    }

    // ---------- Sincronizar ----------

    /// <summary>Directo: reintenta la cola de salida. Relay: descarga lo pendiente.</summary>
    public async Task SyncAsync(bool silent)
    {
        if (!await _syncLock.WaitAsync(0))
        {
            return; // Ya hay una sincronización en curso.
        }

        try
        {
            var settings = Settings.Load();
            if (settings.Mode == DeliveryMode.Relay)
            {
                await SyncRelayAsync(settings, silent);
                return;
            }

            var result = await _direct.FlushAsync();
            if (result.Refused.Count > 0)
            {
                Say($"Rechazado. {string.Join(". ", result.Refused)}");
            }
            else if (result.Deleted > 0)
            {
                Say($"Se borraron para los dos {result.Deleted} archivo(s)");
            }
            else if (result.Delivered > 0)
            {
                Say($"Se entregaron {result.Delivered} archivo(s) pendientes");
            }
            else if (!silent)
            {
                Say(result.StillPending > 0
                    ? $"{result.StillPending} en cola. Sin conexión con: {string.Join(", ", result.Offline.Distinct())}"
                    : "No hay nada pendiente por enviar");
            }
        }
        catch (Exception ex)
        {
            // Corre en segundo plano: un fallo se muestra, pero no debe cerrar la app.
            Say($"No se pudo sincronizar: {ex.Message}");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task SyncRelayAsync(FutariSettings settings, bool silent)
    {
        if (!settings.IsRelayConfigured)
        {
            if (!silent)
            {
                Say("Primero configura el relay en Ajustes");
            }

            return;
        }

        var result = await CreateRelay(settings).ReceiveAsync();
        if (result.Imported.Count > 0)
        {
            Announce(result.Imported);
        }
        else if (result.DeletedBy.Count > 0)
        {
            Say($"{string.Join(", ", result.DeletedBy.Distinct().Select(NameOf))} borró algo que te había enviado");
        }
        else if (!silent)
        {
            Say(result.UnknownSenderFingerprints.Count > 0
                ? $"Hay archivos de alguien que no está en tus contactos: {string.Join(", ", result.UnknownSenderFingerprints)}"
                : "No hay nada nuevo");
        }
    }

    private Messenger CreateRelay(FutariSettings settings)
        => new(Keys, Vault, Contacts, new HttpRelayClient(Http, settings.RelayUrl, settings.AccessKey));

    // ---------- Avisos ----------

    public string NameOf(string publicKey) => Contacts.FindByPublicKey(publicKey)?.Name ?? "contacto eliminado";

    /// <summary>"Foto de Ella" o "Video para Ella, entregado".</summary>
    public string Describe(VaultItem item)
    {
        var kind = (item.Kind == MediaKind.Video ? "Video" : "Foto") + (item.Spoiler ? " (spoiler)" : string.Empty);
        var contact = Contacts.FindByPublicKey(item.PeerKey);
        return item.Sent is { } status
            ? $"{kind} para {NameOf(item.PeerKey)}, {status.Describe(contact is not null)}"
            : $"{kind} de {NameOf(item.PeerKey)}";
    }

    private void Announce(IReadOnlyList<VaultItem> items)
    {
        Say(items.Count == 1
            ? $"Recibiste {(items[0].Kind == MediaKind.Video ? "un video" : "una foto")} de {NameOf(items[0].PeerKey)}"
            : $"Recibiste {items.Count} archivos");

        if (!SecureActivity.IsAnyVisible)
        {
            Notifications.ShowReceived(_context);
        }
    }

    private void Say(string message)
    {
        LastMessage = message;
        Changed?.Invoke();
    }
}
