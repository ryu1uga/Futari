namespace Futari.Core.Contacts;

/// <summary>Dirección de una PC: nombre de Tailscale (MagicDNS) o IP, con puerto opcional.</summary>
public readonly record struct PeerAddress(string Host, int Port)
{
    public const int DefaultPort = 47823;

    public override string ToString() => Port == DefaultPort ? Host : $"{Host}:{Port}";

    public static bool TryParse(string? text, out PeerAddress address)
    {
        address = default;
        var value = text?.Trim() ?? string.Empty;
        if (value.Length == 0 || value.Contains(' ') || value.Contains('/') || value.Contains('@'))
        {
            return false;
        }

        var host = value;
        var port = DefaultPort;

        // "host:puerto" (no IPv6 sin corchetes).
        var colon = value.LastIndexOf(':');
        if (colon > 0 && value.IndexOf(':') == colon)
        {
            if (!int.TryParse(value[(colon + 1)..], out port) || port is < 1 or > 65535)
            {
                return false;
            }

            host = value[..colon];
        }

        if (Uri.CheckHostName(host.Trim('[', ']')) == UriHostNameType.Unknown)
        {
            return false;
        }

        address = new PeerAddress(host, port);
        return true;
    }
}
