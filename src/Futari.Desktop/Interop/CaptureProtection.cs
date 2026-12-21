using System.Runtime.InteropServices;

namespace Futari.Desktop.Interop;

internal static partial class CaptureProtection
{
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);

    /// <summary>Requiere Windows 10 2004 o superior.</summary>
    public static bool ExcludeFromCapture(nint hwnd) => SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
}
