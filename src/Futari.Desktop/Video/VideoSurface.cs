using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Futari.Desktop.Video;

/// <summary>
/// Ventana hija donde dibuja VLC. Al ser hija de la ventana principal, hereda su bloqueo de capturas.
/// Se dibuja siempre por encima del contenido WPF: para taparla hay que ocultarla.
/// </summary>
public sealed partial class VideoSurface : HwndHost
{
    private const int WsChild = 0x40000000;
    private const int WsVisible = 0x10000000;
    private const int WsClipChildren = 0x02000000;
    private const int SsBlackRect = 0x00000004;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        var handle = CreateWindowEx(
            0, "static", string.Empty, WsChild | WsVisible | WsClipChildren | SsBlackRect,
            0, 0, 1, 1, hwndParent.Handle, 0, 0, 0);
        return handle == 0
            ? throw new InvalidOperationException($"No se pudo crear la superficie de video (error {Marshal.GetLastPInvokeError()}).")
            : new HandleRef(this, handle);
    }

    protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(
        int exStyle, string className, string windowName, int style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);
}
