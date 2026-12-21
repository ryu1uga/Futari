namespace Futari.Core.Tests;

public class ContactBookTests
{
    [Fact]
    public void Add_find_and_remove()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);

        var contact = me.Contacts.Add("  Ella  ", her.Keys.ContactCode);

        Assert.Equal("Ella", contact.Name);
        Assert.Equal(her.Keys.Fingerprint, contact.Fingerprint);
        Assert.NotNull(me.Contacts.FindByPublicKey(her.Keys.PublicKeyBase64Url));

        me.Contacts.Remove(contact.Id);

        Assert.Empty(me.Contacts.List());
    }

    [Fact]
    public void Rejects_invalid_own_and_duplicate_codes()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);
        me.Contacts.Add("Ella", her.Keys.ContactCode);

        Assert.Throws<ArgumentException>(() => me.Contacts.Add("X", "futari:no-es-una-clave"));
        Assert.Throws<ArgumentException>(() => me.Contacts.Add("Yo", me.Keys.ContactCode));
        Assert.Throws<ArgumentException>(() => me.Contacts.Add("Otra vez", her.Keys.ContactCode));
        Assert.Throws<ArgumentException>(() => me.Contacts.Add(" ", her.Keys.ContactCode));
    }

    [Fact]
    public void Contacts_file_is_encrypted()
    {
        using var dir = new TempDir();
        using var me = new TestDevice(Path.Combine(dir.Path, "me"), 1);
        using var her = new TestDevice(Path.Combine(dir.Path, "her"), 2);
        me.Contacts.Add("NombreSecreto", her.Keys.ContactCode);

        var raw = File.ReadAllText(Path.Combine(me.Root, "contacts.bin"));

        Assert.DoesNotContain("NombreSecreto", raw);
    }
}
