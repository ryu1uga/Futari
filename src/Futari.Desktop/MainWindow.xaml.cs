using System.Windows;
using System.Windows.Interop;
using Futari.Desktop.Interop;

namespace Futari.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            // Excluye la ventana de capturas, grabaciones y compartir pantalla.
            var hwnd = new WindowInteropHelper(this).Handle;
            CaptureProtection.ExcludeFromCapture(hwnd);
        };
    }
}
