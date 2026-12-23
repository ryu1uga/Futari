using Android.Content;
using Android.Text;
using Android.Views;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Settings;

namespace Futari.Droid;

[Activity(Label = "Contactos")]
public sealed class ContactsActivity : SecureActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.contacts);
        if (!OpenVault())
        {
            return;
        }

        var settings = Host.Settings.Load();
        var direct = settings.Mode == DeliveryMode.Direct;
        var ownCode = ContactCode.Encode(Host.Keys.PublicKey, direct ? settings.OwnAddressForCode : null);
        Find<TextView>(Resource.Id.own_code).Text = ownCode;
        Find<TextView>(Resource.Id.own_fingerprint).Text = $"Tu huella: {Host.Keys.Fingerprint}";
        Find<TextView>(Resource.Id.own_warning).Visibility =
            direct && settings.OwnAddressForCode is null ? ViewStates.Visible : ViewStates.Gone;

        Find<Button>(Resource.Id.copy).Click += (_, _) =>
        {
            ((Android.Content.ClipboardManager)GetSystemService(ClipboardService)!).PrimaryClip = ClipData.NewPlainText("Código de Futari", ownCode);
            Toast.MakeText(this, "Código copiado", ToastLength.Short)!.Show();
        };
        Find<Button>(Resource.Id.share).Click += (_, _) =>
            StartActivity(Intent.CreateChooser(
                new Intent(Intent.ActionSend).SetType("text/plain")!.PutExtra(Intent.ExtraText, ownCode),
                "Compartir código"));

        Find<EditText>(Resource.Id.code).TextChanged += (_, _) => PreviewCode();
        Find<Button>(Resource.Id.add).Click += (_, _) => AddContact();
        Reload();
    }

    private void PreviewCode()
    {
        var text = Find<EditText>(Resource.Id.code).Text;
        Find<TextView>(Resource.Id.code_preview).Text =
            string.IsNullOrWhiteSpace(text) ? string.Empty
            : !ContactCode.TryDecode(text, out var key, out var address) ? "Código no válido."
            : $"Huella: {Envelope.Fingerprint(key)}, {(address is null ? "sin dirección de Tailscale" : $"dirección {address}")}. Confírmala con la otra persona.";
    }

    private void AddContact()
    {
        var name = Find<EditText>(Resource.Id.name);
        var code = Find<EditText>(Resource.Id.code);
        try
        {
            Host.Contacts.Add(name.Text ?? string.Empty, code.Text ?? string.Empty);
            name.Text = string.Empty;
            code.Text = string.Empty;
            Reload();
        }
        catch (ArgumentException ex)
        {
            Tell(ex.Message);
        }
    }

    private void Reload()
    {
        var list = Find<LinearLayout>(Resource.Id.contacts_list);
        list.RemoveAllViews();
        var contacts = Host.Contacts.List();
        Find<TextView>(Resource.Id.contacts_hint).Text =
            contacts.Count == 0 ? "Todavía no tienes contactos." : "Toca un contacto para cambiar su dirección o quitarlo.";

        foreach (var contact in contacts)
        {
            var row = LayoutInflater.Inflate(Resource.Layout.row, list, false)!;
            row.FindViewById<TextView>(Resource.Id.row_title)!.Text = contact.Name;
            row.FindViewById<TextView>(Resource.Id.row_subtitle)!.Text = $"Huella {contact.Fingerprint}\n{contact.AddressText}";
            row.Click += (_, _) => Edit(contact);
            list.AddView(row);
        }
    }

    private void Edit(Contact contact)
    {
        var input = new EditText(this)
        {
            Text = contact.Address ?? string.Empty,
            Hint = "Dirección en Tailscale",
            InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions,
        };
        new AlertDialog.Builder(this)
            .SetTitle(contact.Name)!
            .SetMessage("Dirección en Tailscale de su dispositivo:")!
            .SetView(input)!
            .SetPositiveButton("Guardar", (_, _) => SaveAddress(contact, input.Text))!
            .SetNeutralButton("Quitar contacto", (_, _) => Remove(contact))!
            .SetNegativeButton("Cancelar", (_, _) => { })!
            .Show();
    }

    private void SaveAddress(Contact contact, string? address)
    {
        try
        {
            Host.Contacts.SetAddress(contact.Id, address);
            Reload();
        }
        catch (ArgumentException ex)
        {
            Tell(ex.Message);
        }
    }

    private void Remove(Contact contact)
        => Confirm(
            $"¿Quitar a {contact.Name}? Se descarta lo que estaba en cola para esa persona. Lo que ya está en tu bóveda se queda.",
            "Quitar",
            () =>
            {
                Host.Contacts.Remove(contact.Id);
                Host.Outbox.Clear(contact.Id);
                Reload();
            });
}
