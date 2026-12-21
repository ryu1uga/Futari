using Futari.Core.Crypto;

namespace Futari.Core.Contacts;

/// <summary>Libreta de contactos, guardada cifrada en esta PC.</summary>
public sealed class ContactBook
{
    private readonly EncryptedJsonFile<List<Contact>> _file;
    private readonly string _ownPublicKey;
    private readonly object _lock = new();

    public ContactBook(string path, DeviceKeyStore keys)
    {
        _file = new EncryptedJsonFile<List<Contact>>(path, keys.StorageKey("futari/contacts-key/v1"), "futari/contacts/v1");
        _ownPublicKey = Base64Url.Encode(keys.PublicKey);
    }

    public IReadOnlyList<Contact> List()
    {
        lock (_lock)
        {
            return (_file.Read() ?? []).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    public Contact? FindByPublicKey(string publicKey)
        => List().FirstOrDefault(c => string.Equals(c.PublicKey, publicKey, StringComparison.Ordinal));

    /// <exception cref="ArgumentException">Si el código es inválido, es tu propia clave o el contacto ya existe.</exception>
    public Contact Add(string name, string contactCode)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Ponle un nombre al contacto.");
        }

        if (!ContactCode.TryDecode(contactCode, out var publicKeyBytes, out var address))
        {
            throw new ArgumentException("El código de contacto no es válido.");
        }

        var publicKey = Base64Url.Encode(publicKeyBytes);
        if (publicKey == _ownPublicKey)
        {
            throw new ArgumentException("Ese es tu propio código.");
        }

        lock (_lock)
        {
            var contacts = _file.Read() ?? [];
            if (contacts.Any(c => c.PublicKey == publicKey))
            {
                throw new ArgumentException("Ese contacto ya está en tu lista.");
            }

            var normalizedAddress = address is not null && PeerAddress.TryParse(address, out var parsed) ? parsed.ToString() : null;
            var contact = new Contact(Guid.NewGuid(), name.Trim(), publicKey, DateTimeOffset.UtcNow, normalizedAddress);
            contacts.Add(contact);
            _file.Write(contacts);
            return contact;
        }
    }

    public Contact? Find(Guid id) => List().FirstOrDefault(c => c.Id == id);

    /// <summary>Cambia la dirección en Tailscale de un contacto. Vacío la borra.</summary>
    /// <exception cref="ArgumentException">Si la dirección no es válida.</exception>
    public void SetAddress(Guid id, string? address)
    {
        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(address))
        {
            if (!PeerAddress.TryParse(address, out var parsed))
            {
                throw new ArgumentException("La dirección no es válida. Usa el nombre de la PC en Tailscale o su IP 100.x.y.z.");
            }

            normalized = parsed.ToString();
        }

        lock (_lock)
        {
            var contacts = _file.Read() ?? [];
            var index = contacts.FindIndex(c => c.Id == id);
            if (index >= 0)
            {
                contacts[index] = contacts[index] with { Address = normalized };
                _file.Write(contacts);
            }
        }
    }

    public void Remove(Guid id)
    {
        lock (_lock)
        {
            var contacts = _file.Read() ?? [];
            if (contacts.RemoveAll(c => c.Id == id) > 0)
            {
                _file.Write(contacts);
            }
        }
    }
}
