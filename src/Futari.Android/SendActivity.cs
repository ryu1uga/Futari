using System.Net.Http;
using System.Security.Cryptography;
using Android.Content;
using Android.Content.PM;
using Futari.Core;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Relay;

namespace Futari.Droid;

[Activity(Label = "Enviar", ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode)]
public sealed class SendActivity : SecureActivity
{
    private const int PickFiles = 1;

    private readonly List<PickedFile> _files = [];
    private IReadOnlyList<Contact> _contacts = [];
    private bool _sending;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.send);
        if (!OpenVault())
        {
            return;
        }

        _contacts = Host.Contacts.List();
        var names = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerItem, _contacts.Select(c => c.Name).ToList());
        names.SetDropDownViewResource(Android.Resource.Layout.SimpleSpinnerDropDownItem);
        Find<Spinner>(Resource.Id.recipient).Adapter = names;

        Find<Button>(Resource.Id.choose).Click += (_, _) => ChooseFiles();
        var send = Find<Button>(Resource.Id.send);
        send.Enabled = false;
        send.Click += async (_, _) => await SendAsync();
    }

    private void ChooseFiles()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        intent.PutExtra(Intent.ExtraMimeTypes, new[] { "image/*", "video/*" });
        intent.PutExtra(Intent.ExtraAllowMultiple, true);
        StartActivityForResult(intent, PickFiles);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PickFiles || resultCode != Result.Ok || data is null)
        {
            return;
        }

        var uris = new List<Android.Net.Uri>();
        if (data.ClipData is { } clip)
        {
            for (var i = 0; i < clip.ItemCount; i++)
            {
                if (clip.GetItemAt(i)?.Uri is { } uri)
                {
                    uris.Add(uri);
                }
            }
        }
        else if (data.Data is { } single)
        {
            uris.Add(single);
        }

        _files.Clear();
        var skipped = new List<string>();
        foreach (var uri in uris)
        {
            var (name, size) = Describe(uri);
            var mime = ContentResolver!.GetType(uri);
            if (!MediaTypes.TryFromMime(mime, out var kind))
            {
                skipped.Add($"{name}: tipo no soportado");
            }
            else if (size > FutariHost.MaxMediaBytes)
            {
                skipped.Add($"{name}: pesa más de 100 MB");
            }
            else
            {
                _files.Add(new PickedFile(uri, name, kind, mime!));
            }
        }

        var text = _files.Count == 0 ? "Ningún archivo elegido" : string.Join('\n', _files.Select(f => f.Name));
        Find<TextView>(Resource.Id.files).Text = skipped.Count == 0 ? text : $"{text}\n\nSe omitieron:\n{string.Join('\n', skipped)}";
        Find<Button>(Resource.Id.send).Enabled = _files.Count > 0;
    }

    private (string Name, long Size) Describe(Android.Net.Uri uri)
    {
        using var cursor = ContentResolver!.Query(uri, ["_display_name", "_size"], null, null, null);
        return cursor is not null && cursor.MoveToFirst()
            ? (cursor.GetString(0) ?? "archivo", cursor.IsNull(1) ? 0 : cursor.GetLong(1))
            : ("archivo", 0);
    }

    private async Task SendAsync()
    {
        var position = Find<Spinner>(Resource.Id.recipient).SelectedItemPosition;
        if (_sending || position < 0 || position >= _contacts.Count)
        {
            return;
        }

        _sending = true;
        SetInputsEnabled(false);
        var progress = Find<TextView>(Resource.Id.progress);
        var to = _contacts[position];
        var captionText = Find<EditText>(Resource.Id.caption).Text;
        var caption = string.IsNullOrWhiteSpace(captionText) ? null : captionText.Trim();
        var spoiler = Find<CheckBox>(Resource.Id.spoiler).Checked;
        var results = new List<string>();
        var failed = new List<PickedFile>();

        foreach (var (file, number) in _files.Select((f, i) => (f, i + 1)))
        {
            progress.Text = $"Cifrando y enviando {number} de {_files.Count}";
            try
            {
                // Fuera del hilo de la pantalla: cifrar y subir puede tardar.
                results.Add(await Task.Run(() => SendOneAsync(to, file, caption, spoiler)));
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or RelayException or OperationCanceledException
                or CryptographicException or UnauthorizedAccessException or Java.Lang.Exception)
            {
                failed.Add(file);
                results.Add($"{file.Name}: {ex.Message}");
            }
        }

        _sending = false;
        if (failed.Count == 0)
        {
            Toast.MakeText(this, string.Join('\n', results.Distinct()), ToastLength.Long)!.Show();
            Finish();
            return;
        }

        // Solo quedan los que fallaron, para que reintentar no repita los demás.
        _files.Clear();
        _files.AddRange(failed);
        Find<TextView>(Resource.Id.files).Text = string.Join('\n', _files.Select(f => f.Name));
        progress.Text = string.Join('\n', results.Distinct());
        SetInputsEnabled(true);
    }

    private async Task<string> SendOneAsync(Contact to, PickedFile file, string? caption, bool spoiler)
    {
        byte[] media;
        await using (var input = ContentResolver!.OpenInputStream(file.Uri) ?? throw new IOException("no se pudo abrir"))
        {
            media = await ReadAsync(input);
        }

        try
        {
            return await Host.SendAsync(to, new EnvelopeMetadata(file.Kind, file.Mime, DateTimeOffset.UtcNow, caption, spoiler), media);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(media);
        }
    }

    /// <summary>Lee con tope: hay proveedores que no informan el tamaño real.</summary>
    private static async Task<byte[]> ReadAsync(Stream input)
    {
        using var output = new MemoryStream();
        var buffer = new byte[128 * 1024];
        int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            if (output.Length + read > FutariHost.MaxMediaBytes)
            {
                throw new IOException("pesa más de 100 MB");
            }

            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    private void SetInputsEnabled(bool enabled)
    {
        Find<Button>(Resource.Id.send).Enabled = enabled;
        Find<Button>(Resource.Id.choose).Enabled = enabled;
        Find<Spinner>(Resource.Id.recipient).Enabled = enabled;
        Find<EditText>(Resource.Id.caption).Enabled = enabled;
        Find<CheckBox>(Resource.Id.spoiler).Enabled = enabled;
    }

    private sealed record PickedFile(Android.Net.Uri Uri, string Name, string Kind, string Mime);
}
