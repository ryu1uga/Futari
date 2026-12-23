using Android.Content;
using Android.Content.PM;
using Android.Views;
using Futari.Core.Settings;
using Futari.Core.Vault;

namespace Futari.Droid;

[Activity(Label = "@string/app_name", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTop)]
public sealed class MainActivity : SecureActivity
{
    private readonly List<VaultItem> _items = [];
    private const string SentTabKey = "sent-tab";
    private ItemAdapter? _adapter;
    private bool _showSent;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.main);
        if (!OpenVault())
        {
            return;
        }

        _showSent = savedInstanceState?.GetBoolean(SentTabKey) ?? false;
        Find<Button>(Resource.Id.tab_received).Click += (_, _) => ShowFolder(sent: false);
        Find<Button>(Resource.Id.tab_sent).Click += (_, _) => ShowFolder(sent: true);

        _adapter = new ItemAdapter(this, _items, Host);
        var list = Find<ListView>(Resource.Id.items);
        list.Adapter = _adapter;
        list.ItemClick += (_, e) =>
            StartActivity(new Intent(this, typeof(ViewerActivity)).PutExtra(ViewerActivity.ItemId, _items[e.Position].Id.ToString()));

        Find<Button>(Resource.Id.send).Click += (_, _) => OpenSend();
        Find<Button>(Resource.Id.sync).Click += async (_, _) => await Task.Run(() => Host.SyncAsync(silent: false));
        Find<Button>(Resource.Id.contacts).Click += (_, _) => StartActivity(new Intent(this, typeof(ContactsActivity)));
        Find<Button>(Resource.Id.settings).Click += (_, _) => StartActivity(new Intent(this, typeof(SettingsActivity)));

        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && savedInstanceState is null
            && CheckSelfPermission("android.permission.POST_NOTIFICATIONS") != Permission.Granted)
        {
            RequestPermissions(["android.permission.POST_NOTIFICATIONS"], 0);
        }

        Host.Start();
        ReceiverService.Update(this);
    }

    protected override void OnStart()
    {
        base.OnStart();
        if (_adapter is null)
        {
            return;
        }

        Notifications.ClearReceived(this);
        Host.Changed += OnHostChanged;
        OnHostChanged();
    }

    protected override void OnStop()
    {
        if (_adapter is not null)
        {
            Host.Changed -= OnHostChanged;
        }

        base.OnStop();
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutBoolean(SentTabKey, _showSent);
        base.OnSaveInstanceState(outState);
    }

    private void ShowFolder(bool sent)
    {
        _showSent = sent;
        OnHostChanged();
    }

    private void OnHostChanged() => RunOnUiThread(async () => await RefreshAsync());

    private async Task RefreshAsync()
    {
        try
        {
            var items = await Task.Run(() => Host.Vault.ListAsync());
            _items.Clear();
            _items.AddRange(items.Where(i => i.IsSent == _showSent));
            var received = Find<Button>(Resource.Id.tab_received);
            var sent = Find<Button>(Resource.Id.tab_sent);
            received.Text = $"Recibidos ({items.Count(i => !i.IsSent)})";
            sent.Text = $"Enviados ({items.Count(i => i.IsSent)})";
            received.Selected = !_showSent;
            sent.Selected = _showSent;
            Find<TextView>(Resource.Id.empty).Text = _showSent ? "Aquí verás lo que envíes desde ahora" : "Todavía no has recibido nada";
            _adapter!.NotifyDataSetChanged();
            Find<TextView>(Resource.Id.empty).Visibility = _items.Count == 0 ? ViewStates.Visible : ViewStates.Gone;

            var protection = Host.Keys.Protector.IsHardwareBacked ? "chip de seguridad" : "software";
            var mode = Host.Settings.Load().Mode == DeliveryMode.Direct
                ? $"Directo por Tailscale, {Host.InboxState}. En cola: {Host.Outbox.CountAll()}"
                : "Por relay";
            Find<TextView>(Resource.Id.status).Text = $"{mode}. Clave protegida por {protection}.";
            Find<TextView>(Resource.Id.activity).Text = Host.LastMessage;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Security.Cryptography.CryptographicException)
        {
            Find<TextView>(Resource.Id.activity).Text = $"No se pudo leer la bóveda: {ex.Message}";
        }
    }

    private void OpenSend()
    {
        var settings = Host.Settings.Load();
        if (settings.Mode == DeliveryMode.Relay && !settings.IsRelayConfigured)
        {
            Tell("Primero configura el relay en Ajustes.");
        }
        else if (Host.Contacts.List().Count == 0)
        {
            Tell("Primero agrega a la persona en Contactos.");
        }
        else
        {
            StartActivity(new Intent(this, typeof(SendActivity)));
        }
    }

    private sealed class ItemAdapter(Activity activity, List<VaultItem> items, FutariHost host) : BaseAdapter<VaultItem>
    {
        public override int Count => items.Count;

        public override VaultItem this[int position] => items[position];

        public override long GetItemId(int position) => position;

        public override View GetView(int position, View? convertView, ViewGroup? parent)
        {
            var view = convertView ?? activity.LayoutInflater.Inflate(Resource.Layout.row, parent, false)!;
            var item = items[position];
            view.FindViewById<TextView>(Resource.Id.row_title)!.Text =
                host.Describe(item);
            var date = item.SentAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            view.FindViewById<TextView>(Resource.Id.row_subtitle)!.Text =
                string.IsNullOrWhiteSpace(item.Caption) ? date : $"{date}  {item.Caption}";
            return view;
        }
    }
}
