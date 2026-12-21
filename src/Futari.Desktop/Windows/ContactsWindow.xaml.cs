using System.Windows;
using Futari.Core.Contacts;
using Futari.Core.Crypto;
using Futari.Core.Direct;
using Futari.Core.Settings;

namespace Futari.Desktop;

public partial class ContactsWindow : Window
{
    private readonly ContactBook _contacts;
    private readonly Outbox _outbox;

    public ContactsWindow(ContactBook contacts, DeviceKeyStore keys, SettingsStore settings, Outbox outbox)
    {
        _contacts = contacts;
        _outbox = outbox;
        InitializeComponent();

        var current = settings.Load();
        OwnCodeBox.Text = ContactCode.Encode(keys.PublicKey, current.Mode == DeliveryMode.Direct ? current.OwnAddressForCode : null);
        OwnFingerprint.Text = $"Tu huella: {keys.Fingerprint}";
        OwnAddressWarning.Visibility = current.Mode == DeliveryMode.Direct && current.OwnAddressForCode is null
            ? Visibility.Visible
            : Visibility.Collapsed;
        Reload();
    }

    private void Reload(Guid? select = null)
    {
        ContactsList.ItemsSource = _contacts.List();
        if (select is { } id)
        {
            ContactsList.SelectedItem = ContactsList.Items.Cast<Contact>().FirstOrDefault(c => c.Id == id);
        }

        UpdateSelection();
    }

    private void CopyOwnCode_Click(object sender, RoutedEventArgs e) => Clipboard.SetText(OwnCodeBox.Text);

    private void CodeBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (ContactCode.TryDecode(CodeBox.Text, out var key, out var address))
        {
            var where = address is null ? "sin dirección de Tailscale" : $"dirección: {address}";
            CodePreview.Text = $"Huella: {Envelope.Fingerprint(key)} ({where}). Confírmala con la otra persona.";
        }
        else
        {
            CodePreview.Text = string.IsNullOrWhiteSpace(CodeBox.Text) ? string.Empty : "Código no válido.";
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var contact = _contacts.Add(NameBox.Text, CodeBox.Text);
            NameBox.Clear();
            CodeBox.Clear();
            Reload(contact.Id);
        }
        catch (ArgumentException ex)
        {
            Warn(ex.Message);
        }
    }

    private void ContactsList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        => UpdateSelection();

    private void UpdateSelection()
    {
        var contact = ContactsList.SelectedItem as Contact;
        SelectedPanel.IsEnabled = contact is not null;
        AddressBox.Text = contact?.Address ?? string.Empty;
    }

    private void SaveAddress_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsList.SelectedItem is not Contact contact)
        {
            return;
        }

        try
        {
            _contacts.SetAddress(contact.Id, AddressBox.Text);
            Reload(contact.Id);
        }
        catch (ArgumentException ex)
        {
            Warn(ex.Message);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ContactsList.SelectedItem is not Contact contact)
        {
            return;
        }

        var answer = MessageBox.Show(
            this,
            $"¿Quitar a {contact.Name}? Ya no podrás enviarle ni recibir nuevos archivos suyos, y se descarta lo que estaba en cola para esa persona. Lo que ya está en tu bóveda se queda.",
            "Futari",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (answer == MessageBoxResult.Yes)
        {
            _contacts.Remove(contact.Id);
            _outbox.Clear(contact.Id);
            Reload();
        }
    }

    private void Warn(string message) => MessageBox.Show(this, message, "Futari", MessageBoxButton.OK, MessageBoxImage.Warning);
}
