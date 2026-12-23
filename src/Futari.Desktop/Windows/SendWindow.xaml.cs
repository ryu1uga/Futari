using System.IO;
using System.Windows;
using Futari.Core;
using Futari.Core.Contacts;
using Microsoft.Win32;

namespace Futari.Desktop;

public partial class SendWindow : Window
{
    public SendWindow(IReadOnlyList<Contact> contacts)
    {
        InitializeComponent();
        RecipientBox.ItemsSource = contacts;
        RecipientBox.SelectedIndex = 0;
    }

    public Contact? Recipient => RecipientBox.SelectedItem as Contact;

    public IReadOnlyList<string> Files { get; private set; } = [];

    public string? Caption => string.IsNullOrWhiteSpace(CaptionBox.Text) ? null : CaptionBox.Text.Trim();

    public bool Spoiler => SpoilerBox.IsChecked == true;

    private void ChooseFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Elegir fotos y videos",
            Filter = MediaTypes.OpenFileFilter,
            Multiselect = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var supported = dialog.FileNames.Where(f => MediaTypes.TryDetect(f, out _, out _)).ToList();
        var skipped = dialog.FileNames.Length - supported.Count;

        Files = supported;
        FilesList.ItemsSource = supported.Select(f => Path.GetFileName(f)).ToList();
        FilesSummary.Text = skipped > 0
            ? $"{supported.Count} archivo(s). Se omitieron {skipped} de tipo no soportado."
            : $"{supported.Count} archivo(s)";
        SendButton.IsEnabled = supported.Count > 0;
    }

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        if (Recipient is null || Files.Count == 0)
        {
            return;
        }

        DialogResult = true;
    }
}
