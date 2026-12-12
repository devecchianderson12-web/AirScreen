using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DualScreen.Core;
using DualScreen.Display;
using DualScreen.Net;
using DualScreen.Receiver;
using DualScreen.Update;
using QRCoder;

namespace DualScreen.UI;

public partial class MainWindow : Window
{
    private readonly AppController _app = AppController.Instance;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _loading = true;
    private string? _qrPayload;
    private readonly ReceiverController _rx = ReceiverController.Instance;
    private string _savedSignature = "";
    private string _seenSignature = "";

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Backdrop.Apply(this);
        Loaded += (_, _) =>
        {
            SectionShare.IsExpanded = SettingsStore.Current.HomeShareExpanded;
            SectionView.IsExpanded = SettingsStore.Current.HomeViewExpanded;
            if (SectionView.IsExpanded) _rx.Beacons.Start(); // tile status "en tu red"
            LoadSettingsIntoControls();
            _loading = false;
            RefreshAll();
        };
        SectionShare.Expanded += (_, _) => SaveSections();
        SectionShare.Collapsed += (_, _) => SaveSections();
        SectionView.Expanded += (_, _) => { SaveSections(); _rx.Beacons.Start(); RefreshViewTiles(force: true); };
        SectionView.Collapsed += (_, _) => SaveSections();
        DualScreen.Remote.RelayPresence.Changed += () => Dispatcher.BeginInvoke(() => RefreshViewTiles());
        // Touch scrolling past the end must not shake the whole window.
        ManipulationBoundaryFeedback += (_, e) => e.Handled = true;
        StateChanged += (_, _) => MaxButton.Content = WindowState == WindowState.Maximized ? "" : "";
        _app.StateChanged += OnAppChanged;
        _app.Updates.Changed += OnAppChanged;
        _rx.Changed += OnAppChanged;
        ReceiverStore.Changed += OnAppChanged;
        _timer.Tick += (_, _) => RefreshLive();
        _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _app.StateChanged -= OnAppChanged;
            _app.Updates.Changed -= OnAppChanged;
            _rx.Changed -= OnAppChanged;
            ReceiverStore.Changed -= OnAppChanged;
        };
    }

    private void OnAppChanged() => Dispatcher.BeginInvoke(RefreshAll);

    // ------------------------------------------------------------------ navigation

    public void Navigate(string page)
    {
        var target = page switch
        {
            "display" => NavDisplay,
            "performance" => NavPerformance,
            "connection" => NavConnection,
            "receive" => NavConnection,
            "updates" => NavUpdates,
            "settings" => NavSettings,
            _ => NavHome,
        };
        target.IsChecked = true;
        if (page == "receive")
            // "Usar este equipo como monitor" lives at the end of Conexión.
            Dispatcher.BeginInvoke(() => PageReceive.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void SaveSections()
    {
        if (_loading) return;
        SettingsStore.Update(s =>
        {
            s.HomeShareExpanded = SectionShare.IsExpanded;
            s.HomeViewExpanded = SectionView.IsExpanded;
        });
    }

    /// <summary>The "use as monitor" controls are on screen (end of Conexión).</summary>
    private bool ReceiveVisible => PageConnection.Visibility == Visibility.Visible;
    private bool ViewVisible => PageHome.Visibility == Visibility.Visible && SectionView.IsExpanded;

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (Pages == null) return;
        StackPanel show = sender == NavDisplay ? PageDisplay
            : sender == NavPerformance ? PagePerformance
            : sender == NavConnection ? PageConnection
            : sender == NavUpdates ? PageUpdates
            : sender == NavSettings ? PageSettings : PageHome;
        foreach (UIElement p in Pages.Children) p.Visibility = p == show ? Visibility.Visible : Visibility.Collapsed;
        if (show == PageConnection && _app.Pairing.CurrentCode == null) _app.Pairing.NewCode();
        if ((show == PageHome && SectionView.IsExpanded) || show == PageConnection) _rx.Beacons.Start(); // listening starts only when these features are shown
        ContentScroll.ScrollToTop();
        // Windows 11-style entrance: slide up + fade.
        show.Opacity = 0;
        var tt = new TranslateTransform(0, 18);
        show.RenderTransform = tt;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        show.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        RefreshAll();
    }

    // ------------------------------------------------------------------ refresh

    private void RefreshAll()
    {
        RefreshHome();
        RefreshViewTiles();
        RefreshCastTargets();
        RefreshDisplayOptions();
        RefreshConnection();
        RefreshUpdates();
        RefreshSettingsStatus();
        RefreshReceive();
    }

    private void RefreshLive()
    {
        RefreshHome();
        if (PageConnection.Visibility == Visibility.Visible) RefreshPairingCountdown();
        if (ReceiveVisible) { RefreshSeenHosts(); RefreshReceiveStatus(); }
        if (ViewVisible) RefreshViewTiles();
    }

    // ------------------------------------------------------------------ use this PC as a monitor

    private IntPtr CurrentMonitor() => MonitorFromWindow(new WindowInteropHelper(this).Handle, 2);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    private void RefreshReceive()
    {
        RefreshReceiveStatus();
        RefreshSeenHosts();
        var hosts = ReceiverStore.Hosts;
        string sig = string.Join("|", hosts.Select(h => $"{h.HostId}:{h.DisplayName}:{h.NoKeyboard}:{h.LastUsedUtc.Ticks}")) + "|" + _rx.Busy
                     + "|" + _app.CastingTo + "|" + string.Join(",", _app.CastTargets.Select(t => t.Name));
        if (sig == _savedSignature) return;
        _savedSignature = sig;
        SavedHostList.Children.Clear();
        NoSavedHosts.Visibility = hosts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var h in hosts)
        {
            var card = new Border { Style = (Style)FindResource("Card") };
            var dock = new DockPanel();
            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var nk = new CheckBox { Style = (Style)FindResource("ToggleSwitch"), IsChecked = h.NoKeyboard, VerticalAlignment = VerticalAlignment.Center,
                                    ToolTip = "No molestar: el teclado queda desactivado. Para salir, mantené presionada 3 s la esquina superior izquierda." };
            string id = h.HostId;
            nk.Click += (_, _) => ReceiverStore.Update(id, x => x.NoKeyboard = nk.IsChecked == true);
            actions.Children.Add(new TextBlock { Text = "No molestar", Style = (Style)FindResource("CaptionText"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            actions.Children.Add(nk);
            var start = new Button { Style = (Style)FindResource("AccentButton"), Margin = new Thickness(16, 0, 8, 0), IsEnabled = !_rx.Busy };
            var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = "\uE768", Style = (Style)FindResource("Icon"), Foreground = Brushes.White, FontSize = 14, Margin = new Thickness(0, 0, 8, 0) });
            sp.Children.Add(new TextBlock { Text = "Iniciar", Foreground = Brushes.White });
            start.Content = sp;
            start.Click += async (_, _) => await StartReceiving(h);
            actions.Children.Add(start);
            // Same computer linked the other way too: this PC can push its screen to it ("Transmitir").
            var castTarget = _app.CastTargets.FirstOrDefault(t => string.Equals(t.Name, h.Name, StringComparison.OrdinalIgnoreCase));
            if (castTarget != null)
            {
                bool asking = _app.CastingTo == castTarget.DeviceId;
                var cast = new Button { Margin = new Thickness(0, 0, 8, 0), Content = asking ? "Cancelar" : "Transmitir",
                                        ToolTip = $"Mostrar la pantalla de este PC en {h.Name} sin tocarla" };
                var ct = castTarget;
                cast.Click += (_, _) => { if (_app.CastingTo == ct.DeviceId) _app.CancelCast(); else _app.CastTo(ct); _savedSignature = ""; RefreshAll(); };
                actions.Children.Add(cast);
            }
            var forget = new Button { Content = "Olvidar" };
            forget.Click += (_, _) =>
            {
                if (MessageBox.Show(this, $"¿Olvidar «{h.Name}»? Para volver a usarlo vas a necesitar un código nuevo.", "DualScreen",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    ReceiverStore.Remove(id);
            };
            actions.Children.Add(forget);
            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);
            var left = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            left.Children.Add(new TextBlock { Text = "\uE7F4", Style = (Style)FindResource("Icon"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = h.DisplayName, FontWeight = FontWeights.SemiBold });
            info.Children.Add(new TextBlock
            {
                Text = (h.LastUsedUtc > DateTime.MinValue ? $"Último uso {h.LastUsedUtc.ToLocalTime():g}" : "Vinculado") + " · un clic en Iniciar",
                Style = (Style)FindResource("CaptionText"),
            });
            left.Children.Add(info);
            dock.Children.Add(left);
            card.Child = dock;
            SavedHostList.Children.Add(card);
        }
    }

    private void RefreshSeenHosts()
    {
        var seen = _rx.Beacons.Hosts;
        string sig = string.Join("|", seen.Select(h => h.HostId + h.Name + h.Address + (ReceiverStore.Find(h.HostId) != null))) + "|" + _rx.Busy;
        if (sig != _seenSignature)
        {
            _seenSignature = sig;
            BuildSeenList(seen);
            string? selected = (SeenHostBox.SelectedItem as ComboBoxItem)?.Tag as string;
            SeenHostBox.Items.Clear();
            foreach (var h in seen)
                SeenHostBox.Items.Add(new ComboBoxItem { Content = $"{h.Name}  ·  {h.Address}", Tag = h.HostId });
            SeenHostBox.SelectedItem = SeenHostBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected)
                                       ?? SeenHostBox.Items.OfType<ComboBoxItem>().FirstOrDefault();
        }
        SeenHint.Text = _rx.Beacons.Error != null
            ? _rx.Beacons.Error
            : seen.Count == 0
                ? "Buscando equipos con DualScreen en esta red… (abrí DualScreen en la otra PC; si Windows pregunta, permití el acceso a redes privadas)."
                : "Hacé clic en un equipo o en Conectar.";
        PairButton.IsEnabled = !_rx.Busy;
    }

    /// <summary>Every DualScreen PC on this network: name, IP below, one click to connect (no code).</summary>
    private void BuildSeenList(IReadOnlyList<SeenHost> seen)
    {
        SeenList.Children.Clear();
        foreach (var h in seen)
        {
            bool saved = ReceiverStore.Find(h.HostId) != null;
            var card = new Border { Style = (Style)FindResource("Card"), Cursor = System.Windows.Input.Cursors.Hand };
            var dock = new DockPanel();
            var connect = new Button { Style = (Style)FindResource("AccentButton"), IsEnabled = !_rx.Busy, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = "\uE71B", Style = (Style)FindResource("Icon"), Foreground = Brushes.White, FontSize = 14, Margin = new Thickness(0, 0, 8, 0) });
            sp.Children.Add(new TextBlock { Text = saved ? "Iniciar" : "Conectar", Foreground = Brushes.White });
            connect.Content = sp;
            connect.Click += async (_, e) => { e.Handled = true; await ConnectSeen(h); };
            DockPanel.SetDock(connect, Dock.Right);
            dock.Children.Add(connect);
            var left = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            left.Children.Add(new TextBlock { Text = "\uE7F4", Style = (Style)FindResource("Icon"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = h.Name, FontWeight = FontWeights.SemiBold });
            info.Children.Add(new TextBlock { Text = h.Address + (saved ? " · vinculado" : ""), Style = (Style)FindResource("CaptionText") });
            left.Children.Add(info);
            dock.Children.Add(left);
            card.Child = dock;
            card.MouseLeftButtonUp += async (_, _) => { if (!_rx.Busy) await ConnectSeen(h); };
            SeenList.Children.Add(card);
        }
    }

    private async Task ConnectSeen(SeenHost h)
    {
        await _rx.ConnectAsync(h, PairNoKeyboard.IsChecked == true, CurrentMonitor());
        RefreshAll();
    }

    private void MirrorMonitor_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || MirrorMonitorBox.SelectedItem is not ComboBoxItem it) return;
        string id = (string)it.Tag;
        if (id == SettingsStore.Current.MirrorMonitor) return;
        SettingsStore.Update(s => s.MirrorMonitor = id);
        if (SettingsStore.Current.Mode == DisplayMode.Mirror) _ = _app.RestartStreamingAsync();
    }

    private void ReceiverAudio_Click(object sender, RoutedEventArgs e)
    {
        bool on = ReceiverAudioToggle.IsChecked == true;
        SettingsStore.Update(s => s.ReceiverAudio = on);
        _rx.Session?.SendHostSettings(new HostSettingsMsg { Audio = on });
    }

    private void StartMinimized_Click(object sender, RoutedEventArgs e) =>
        SettingsStore.Update(s => s.StartMinimized = StartMinimizedToggle.IsChecked == true);

    private void RefreshReceiveStatus()
    {
        var st = _rx.State;
        bool show = st != ReceiverState.Idle;
        ReceiveStatusCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        ReceiveStatus.Text = _rx.StatusText;
        ReceiveDot.Fill = st switch
        {
            ReceiverState.Streaming => (Brush)FindResource("SuccessBrush"),
            ReceiverState.Error => (Brush)FindResource("ErrorBrush"),
            _ => (Brush)FindResource("WarningBrush"),
        };
        var s = _rx.Session;
        var cfg = s?.Config;
        ReceiveDetail.Text = s != null && cfg != null
            ? $"{cfg.Width} × {cfg.Height} @ {cfg.Fps} Hz · {(cfg.Mime == "video/hevc" ? "HEVC" : "H.264")} · {s.Fps:0} fps · " +
              $"{s.RecvKbps / 1000:0.0} Mbps · latencia {(s.LatencyMs > 0 ? s.LatencyMs.ToString("0") + " ms" : "—")} · decodifica en {s.DecodeMs:0.0} ms · RTT {(double.IsNaN(s.RttMs) ? "—" : s.RttMs.ToString("0") + " ms")} · {s.Transport} · {s.DecoderName}"
            : "";
        ReceiveError.Text = _rx.LastError ?? "";
        ReceiveError.Visibility = string.IsNullOrEmpty(_rx.LastError) ? Visibility.Collapsed : Visibility.Visible;
        ReceiveStopButton.Content = st == ReceiverState.Error ? "Cerrar" : "Detener";
    }

    // ------------------------------------------------------------------ Inicio: view and control another PC

    private string _viewSignature = "";

    /// <summary>Linked PCs as horizontal tiles (like the Android list): name, on/off and where, one click to view.</summary>
    private void RefreshViewTiles(bool force = false)
    {
        var hosts = ReceiverStore.Hosts;
        DualScreen.Remote.RelayPresence.Refresh(hosts.Where(h => !string.IsNullOrEmpty(h.Token)).Select(h => (h.HostId, h.Token)), force);
        string Status(SavedHost h, out Brush dot)
        {
            if (_rx.Beacons.Find(h.HostId) != null) { dot = (Brush)FindResource("SuccessBrush"); return "Encendida · en tu red"; }
            switch (DualScreen.Remote.RelayPresence.Of(h.HostId))
            {
                case true: dot = (Brush)FindResource("SuccessBrush"); return "Encendida · por Internet";
                case false: dot = (Brush)FindResource("TextTertiaryBrush"); return "Apagada o con DualScreen cerrado";
                default: dot = (Brush)FindResource("TextTertiaryBrush"); return "Buscando…";
            }
        }
        string sig = string.Join("|", hosts.Select(h => $"{h.HostId}:{h.DisplayName}:{Status(h, out _)}:{h.NoKeyboard}")) + "|" + _rx.Busy + "|" + _rx.ActiveHostId
                     + "|" + string.Join(",", _app.CastTargets.Select(t => t.Name)) + "|" + _app.CastingTo;
        if (!force && sig == _viewSignature) return;
        _viewSignature = sig;

        // Code pairing: hosts seen on this network.
        string? selected = (ViewHostBox.SelectedItem as ComboBoxItem)?.Tag as string;
        ViewHostBox.Items.Clear();
        foreach (var sh in _rx.Beacons.Hosts)
            ViewHostBox.Items.Add(new ComboBoxItem { Content = $"{sh.Name}  ·  {sh.Address}", Tag = sh.HostId });
        ViewHostBox.SelectedItem = ViewHostBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected)
                                   ?? ViewHostBox.Items.OfType<ComboBoxItem>().FirstOrDefault();
        ViewPairButton.IsEnabled = !_rx.Busy;

        ViewTiles.Children.Clear();
        NoViewTiles.Visibility = hosts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var h in hosts)
        {
            string status = Status(h, out Brush dot);
            bool active = _rx.Busy && _rx.ActiveHostId == h.HostId;
            var tile = new Border
            {
                Style = (Style)FindResource("Card"), Width = 260, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(14, 12, 8, 12),
                Cursor = _rx.Busy ? null : System.Windows.Input.Cursors.Hand,
                BorderBrush = active ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("SubtleStrokeBrush"),
                ToolTip = $"Ver y controlar {h.DisplayName}",
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var iconBox = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Background = (Brush)FindResource("ControlBrush"), Margin = new Thickness(0, 0, 12, 0) };
            iconBox.Child = new TextBlock { Text = "", Style = (Style)FindResource("Icon"), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center };
            grid.Children.Add(iconBox);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = h.DisplayName, FontWeight = FontWeights.SemiBold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis });
            var line = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
            line.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = dot, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(new TextBlock { Text = active ? "Conectando o en uso" : status, Style = (Style)FindResource("CaptionText"), TextTrimming = TextTrimming.CharacterEllipsis });
            info.Children.Add(line);
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            var more = new Button { Content = "", FontFamily = (FontFamily)FindResource("IconFont"), Padding = new Thickness(8, 4, 8, 4),
                                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Más opciones" };
            var menu = new ContextMenu();
            string id = h.HostId;
            var asMonitor = new MenuItem { Header = "Usar como monitor (modo de esa PC)", Tag = "", IsEnabled = !_rx.Busy };
            asMonitor.Click += async (_, _) => await StartReceiving(h);
            menu.Items.Add(asMonitor);
            var castTarget = _app.CastTargets.FirstOrDefault(t => string.Equals(t.Name, h.Name, StringComparison.OrdinalIgnoreCase));
            if (castTarget != null)
            {
                bool asking = _app.CastingTo == castTarget.DeviceId;
                var cast = new MenuItem { Header = asking ? "Cancelar transmisión" : "Transmitir esta pantalla allá", Tag = "" };
                cast.Click += (_, _) => { if (_app.CastingTo == castTarget.DeviceId) _app.CancelCast(); else _app.CastTo(castTarget); RefreshViewTiles(force: true); };
                menu.Items.Add(cast);
            }
            var noKb = new MenuItem { Header = h.NoKeyboard ? "No molestar: activado" : "No molestar: desactivado", Tag = "" };
            noKb.Click += (_, _) => ReceiverStore.Update(id, x => x.NoKeyboard = !x.NoKeyboard);
            menu.Items.Add(noKb);
            var rename = new MenuItem { Header = "Renombrar", Tag = "" };
            rename.Click += (_, _) =>
            {
                string? n = PromptText("Renombrar equipo", $"Nombre para mostrar de «{h.Name}» (solo acá; el nombre real no cambia). Dejalo vacío para volver al original.", h.Alias);
                if (n != null) { ReceiverStore.Update(id, x => x.Alias = n.Trim()); RefreshViewTiles(force: true); }
            };
            menu.Items.Add(rename);
            menu.Items.Add(new Separator());
            var forget = new MenuItem { Header = "Olvidar", Tag = "" };
            forget.Click += (_, _) =>
            {
                if (MessageBox.Show(this, $"¿Olvidar «{h.Name}»? Para volver a usarlo vas a necesitar un código nuevo.", "DualScreen",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    ReceiverStore.Remove(id);
            };
            menu.Items.Add(forget);
            more.ContextMenu = menu;
            more.Click += (_, e) => { e.Handled = true; menu.PlacementTarget = more; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true; };
            Grid.SetColumn(more, 2);
            grid.Children.Add(more);

            tile.Child = grid;
            tile.MouseLeftButtonUp += async (_, e) =>
            {
                if (e.OriginalSource is DependencyObject d && IsInside(d, more)) return;
                if (_rx.Busy) return;
                await _rx.ViewAsync(h, CurrentMonitor());
                RefreshAll();
            };
            ViewTiles.Children.Add(tile);
        }
    }

    private static bool IsInside(DependencyObject d, DependencyObject container)
    {
        for (var x = d; x != null; x = VisualTreeHelper.GetParent(x)) if (x == container) return true;
        return false;
    }

    /// <summary>Small modal text prompt (WPF has no InputBox). Returns the entered text, or null on Cancel.</summary>
    private string? PromptText(string title, string message, string current)
    {
        var dlg = new Window
        {
            Title = title, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.Height, Width = 440, ResizeMode = ResizeMode.NoResize,
            Background = (System.Windows.Media.Brush)FindResource("WindowBrush"), ShowInTaskbar = false,
        };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = message, Style = (Style)FindResource("CaptionText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var box = new TextBox { Text = current, MaxLength = 48 };
        panel.Children.Add(box);
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var ok = new Button { Content = "Guardar", Style = (Style)FindResource("AccentButton"), MinWidth = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancelar", MinWidth = 90, IsCancel = true };
        bool accepted = false;
        ok.Click += (_, _) => { accepted = true; dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        dlg.Content = panel;
        box.Loaded += (_, _) => { box.SelectAll(); box.Focus(); };
        dlg.ShowDialog();
        return accepted ? box.Text : null;
    }

    private async void ViewPair_Click(object sender, RoutedEventArgs e)
    {
        string code = new string(ViewCodeBox.Text.Where(char.IsDigit).ToArray());
        var id = (ViewHostBox.SelectedItem as ComboBoxItem)?.Tag as string;
        var host = id != null ? _rx.Beacons.Find(id) : null;
        if (host == null)
        {
            MessageBox.Show(this, "Elegí el equipo. Si no aparece, abrí DualScreen en él y verificá que estén en la misma red (solo hace falta la primera vez).",
                "DualScreen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (code.Length != 6)
        {
            MessageBox.Show(this, "Escribí el código de 6 dígitos que muestra el otro equipo en Conexión.", "DualScreen",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        ViewPairButton.IsEnabled = false;
        bool ok = await _rx.PairAndViewAsync(host, code, CurrentMonitor());
        if (ok) ViewCodeBox.Text = "";
        RefreshAll();
    }

    private async Task StartReceiving(SavedHost h)
    {
        await _rx.StartAsync(h, CurrentMonitor());
        RefreshAll();
    }

    private async void Pair_Click(object sender, RoutedEventArgs e)
    {
        string code = new string(PairCodeBox.Text.Where(char.IsDigit).ToArray());
        var id = (SeenHostBox.SelectedItem as ComboBoxItem)?.Tag as string;
        var host = id != null ? _rx.Beacons.Find(id) : null;
        if (host == null)
        {
            MessageBox.Show(this, "Elegí el equipo que va a transmitir. Si no aparece, abrí DualScreen en él y verificá que estén en la misma red.",
                "DualScreen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (code.Length != 6)
        {
            MessageBox.Show(this, "Escribí el código de 6 dígitos que muestra el otro equipo en Conexión.", "DualScreen",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        PairButton.IsEnabled = false;
        bool ok = await _rx.PairAndStartAsync(host, code, PairNoKeyboard.IsChecked == true, CurrentMonitor());
        if (ok) PairCodeBox.Text = "";
        RefreshAll();
    }

    private void ReceiveStop_Click(object sender, RoutedEventArgs e)
    {
        _rx.Stop();
        RefreshAll();
    }

    private void RemoteInput_Click(object sender, RoutedEventArgs e) =>
        SettingsStore.Update(s => s.AllowRemoteInput = RemoteInputToggle.IsChecked == true);

    private void RefreshHome()
    {
        var st = _app.State;
        var s = _app.Session;
        StatusText.Text = _app.StatusText;
        StatusDot.Fill = st switch
        {
            LinkState.Streaming => (Brush)FindResource("SuccessBrush"),
            LinkState.Negotiating => (Brush)FindResource("WarningBrush"),
            LinkState.Error => (Brush)FindResource("ErrorBrush"),
            _ => (Brush)FindResource("TextTertiaryBrush"),
        };
        DeviceText.Text = s != null
            ? $"{s.Hello.DeviceName} · {s.Hello.Model}"
            : "Abre DualScreen en tu Android y pulsa Conectar, o escanea el código QR.";
        ErrorText.Text = _app.LastError ?? "";
        ErrorText.Visibility = string.IsNullOrEmpty(_app.LastError) ? Visibility.Collapsed : Visibility.Visible;

        bool connected = s != null && !s.IsClosed;
        ConnectLabel.Text = connected ? "Desconectar" : "Conectar";
        ConnectIcon.Text = connected ? "" : "";

        var cfg = _app.CurrentConfig;
        var stats = _app.Stats;
        if (cfg != null && connected)
        {
            StatResolution.Text = $"{cfg.Width} × {cfg.Height}";
            int fps = stats?.TargetFps > 0 ? stats.TargetFps : cfg.Fps;
            StatRefresh.Text = fps < cfg.Fps ? $"{fps} Hz (limitado de {cfg.Fps})" : $"{cfg.Fps} Hz";
            StatQuality.Text = SettingsStore.Current.Quality switch
            {
                QualityPreset.Maximum => "Máxima", QualityPreset.High => "Alta", QualityPreset.Balanced => "Equilibrada",
                QualityPreset.Saver => "Ahorro", _ => stats?.Congested == true ? "Auto (reduciendo)" : "Auto",
            };
            double rtt = s!.RttMs;
            var cst = s.LastStats;
            double latency = (double.IsNaN(rtt) ? 0 : rtt / 2) + (stats?.EncodeMs ?? 0) + (cst?.DecodeMs ?? 0) + s.QueueDelayMs;
            // Receivers that sync clocks report the real capture-to-display time; otherwise an estimate.
            StatLatency.Text = cst?.LatencyMs > 0 ? $"{cst.LatencyMs:0} ms (medida)" : double.IsNaN(rtt) ? "midiendo…" : $"≈ {latency:0} ms";
            StatBitrate.Text = stats != null ? $"{stats.SentKbps / 1000:0.0} Mbps" : "—";
            string codec = cfg.Mime switch { "video/hevc" => "HEVC", "video/av01" => "AV1", _ => "H.264" };
            StatEncoder.Text = $"{codec} · {stats?.Encoder}";
            TransportText.Text = $"Conexión: {s.Transport} · RTT {(double.IsNaN(rtt) ? "—" : rtt.ToString("0") + " ms")} · " +
                                 $"teléfono: {cst?.Fps ?? 0:0} fps, decodifica en {cst?.DecodeMs ?? 0:0.0} ms · objetivo {(stats?.TargetKbps ?? 0) / 1000.0:0.0} Mbps";
        }
        else
        {
            StatResolution.Text = StatRefresh.Text = StatQuality.Text = StatLatency.Text = StatBitrate.Text = StatEncoder.Text = "—";
            TransportText.Text = "";
        }
    }

    private string _castSignature = "";

    /// <summary>Linked receiver PCs with a "Transmitir" button (cast without touching them).</summary>
    private void RefreshCastTargets()
    {
        var targets = _app.CastTargets.ToList();
        var s = _app.Session;
        string sig = string.Join("|", targets.Select(t => t.DeviceId + t.Name)) + "|" + _app.CastingTo + "|" + s?.Hello.DeviceId + (s?.IsClosed ?? true);
        if (sig == _castSignature) return;
        _castSignature = sig;
        CastList.Children.Clear();
        NoCastTargets.Visibility = targets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var d in targets)
        {
            bool showing = s != null && !s.IsClosed && s.Hello.DeviceId == d.DeviceId;
            bool asking = _app.CastingTo == d.DeviceId;
            var card = new Border { Style = (Style)FindResource("Card") };
            var dock = new DockPanel();
            var btn = new Button { Style = (Style)FindResource(showing || asking ? "BaseButton" : "AccentButton"), VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = showing ? "\uE71A" : asking ? "\uE711" : "\uEC15", Style = (Style)FindResource("Icon"), FontSize = 14, Margin = new Thickness(0, 0, 8, 0), Foreground = Brushes.White });
            sp.Children.Add(new TextBlock { Text = showing ? "Detener" : asking ? "Cancelar" : "Transmitir", Foreground = Brushes.White });
            btn.Content = sp;
            var dev = d;
            btn.Click += (_, _) =>
            {
                if (showing) _app.Disconnect();
                else if (asking) _app.CancelCast();
                else _app.CastTo(dev);
                _castSignature = "";
                RefreshAll();
            };
            DockPanel.SetDock(btn, Dock.Right);
            dock.Children.Add(btn);
            var left = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            left.Children.Add(new TextBlock { Text = "\uE7F8", Style = (Style)FindResource("Icon"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = d.Name, FontWeight = FontWeights.SemiBold });
            info.Children.Add(new TextBlock
            {
                Text = showing ? "Mostrando esta pantalla" : asking ? "Esperando que responda…" : $"Visto {d.LastSeenUtc.ToLocalTime():g}",
                Style = (Style)FindResource("CaptionText"),
            });
            left.Children.Add(info);
            dock.Children.Add(left);
            card.Child = dock;
            CastList.Children.Add(card);
        }
    }

    private void AcceptCasts_Click(object sender, RoutedEventArgs e)
    {
        SettingsStore.Update(s => s.AcceptCasts = AcceptCastsToggle.IsChecked == true);
        _rx.EnableCastListening();
    }

    private void RefreshDisplayOptions()
    {
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            var s = SettingsStore.Current;
            var caps = _app.Caps;
            ResolutionBox.Items.Clear();
            ResolutionBox.Items.Add(new ComboBoxItem { Content = "Automática (nativa del teléfono)", Tag = "auto" });
            var resolutions = caps?.Resolutions ?? Negotiator.StandardResolutions;
            foreach (var r in resolutions)
                ResolutionBox.Items.Add(new ComboBoxItem { Content = $"{r.W} × {r.H}", Tag = $"{r.W}x{r.H}" });
            ResolutionBox.SelectedItem = ResolutionBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == s.Resolution)
                                         ?? ResolutionBox.Items[0];
            ResolutionHint.Text = caps == null
                ? "Conecta el teléfono para ver solo las resoluciones que realmente soporta."
                : "Solo se muestran las resoluciones que tu teléfono puede decodificar.";

            RefreshBox.Items.Clear();
            RefreshBox.Items.Add(new ComboBoxItem { Content = "Máxima disponible", Tag = 0 });
            int[] rates;
            if (caps != null)
            {
                (int, int) key = Negotiator.TryParse(s.Resolution, out var rr) && caps.FpsByResolution.ContainsKey(rr) ? rr
                    : caps.Resolutions.FirstOrDefault();
                rates = caps.FpsByResolution.TryGetValue(key, out var l) ? l.ToArray() : new[] { 60 };
            }
            else rates = new[] { 30, 60, 90, 120, 144 };
            foreach (int r in rates) RefreshBox.Items.Add(new ComboBoxItem { Content = $"{r} Hz", Tag = r });
            RefreshBox.SelectedItem = RefreshBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == s.RefreshRate) ?? RefreshBox.Items[0];

            CodecHint.Text = caps == null ? "Se elige según el hardware de ambos dispositivos."
                : "Disponibles en ambos: " + string.Join(", ", caps.Codecs.Select(c => c switch { "video/hevc" => "HEVC", "video/av01" => "AV1", _ => "H.264" }));
            bool driver = _app.DriverInstalled;
            MirrorMonitorCard.Visibility = s.Mode == DisplayMode.Mirror ? Visibility.Visible : Visibility.Collapsed;
            var monitors = DisplayManager.ListMonitors();
            MirrorMonitorBox.Items.Clear();
            MirrorMonitorBox.Items.Add(new ComboBoxItem { Content = "Monitor principal", Tag = "" });
            foreach (var m in monitors)
                MirrorMonitorBox.Items.Add(new ComboBoxItem { Content = $"{m.Name} · {m.Width} × {m.Height}", Tag = m.Id });
            MirrorMonitorBox.SelectedItem = MirrorMonitorBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == s.MirrorMonitor)
                                            ?? MirrorMonitorBox.Items[0];
            var dst = DriverInstaller.GetStatus();
            DriverWarning.Visibility = s.Mode == DisplayMode.Extended && dst != Display.DriverStatus.Ok ? Visibility.Visible : Visibility.Collapsed;
            DriverWarningText.Text = dst switch
            {
                Display.DriverStatus.Outdated or Display.DriverStatus.Failed => "El controlador de pantalla virtual está desactualizado o detenido: actualizalo para usar la pantalla extendida (un aviso de administrador).",
                Display.DriverStatus.AccessDenied => "El controlador necesita una reparación para usar la pantalla extendida (un aviso de administrador).",
                _ => "El modo extendido necesita el controlador de pantalla virtual (requiere permisos de administrador una sola vez).",
            };
            DriverWarningButton.Content = dst switch
            {
                Display.DriverStatus.Outdated or Display.DriverStatus.Failed => "Actualizar controlador",
                Display.DriverStatus.AccessDenied => "Reparar controlador",
                _ => "Instalar controlador",
            };
        }
        finally { _loading = wasLoading; }
    }

    private void RefreshConnection()
    {
        RefreshPairingCountdown();
        var s = SettingsStore.Current;
        LanStatus.Text = _app.Lan.IsRunning ? "Escuchando" : "Desactivada";
        LanAddresses.Text = string.Join("  ", PairingService.LocalAddresses().Select(a => a.ToString())) + $"  ·  TCP {_app.Lan.Port}";
        RemoteStatus.Text = s.RemoteEnabled ? _app.Remote.Status : "Desactivada";
        string fp = _app.Identity.Fingerprint;
        Fingerprint.Text = string.Join(":", Enumerable.Range(0, 8).Select(i => fp.Substring(i * 2, 2))).ToUpperInvariant() + "…";

        DeviceList.Children.Clear();
        var devices = _app.Pairing.Devices;
        NoDevices.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var d in devices.OrderByDescending(d => d.LastSeenUtc))
        {
            var card = new Border { Style = (Style)FindResource("Card") };
            var dock = new DockPanel();
            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string devId = d.DeviceId, devName = d.Name, devAlias = d.Alias;
            var rename = new Button { Content = "Renombrar", Margin = new Thickness(0, 0, 8, 0) };
            rename.Click += (_, _) =>
            {
                string? n = PromptText("Renombrar dispositivo", $"Nombre para mostrar de «{devName}» (solo acá; el nombre real no cambia). Dejalo vacío para volver al original.", devAlias);
                if (n != null) _app.Pairing.Rename(devId, n);
            };
            actions.Children.Add(rename);
            var revoke = new Button { Content = "Revocar" };
            revoke.Click += (_, _) =>
            {
                if (MessageBox.Show(this, $"¿Revocar el acceso de «{devName}»? Tendrá que emparejarse de nuevo.", "DualScreen",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                if (_app.Session?.Hello.DeviceId == devId) _app.Disconnect();
                _app.Pairing.Revoke(devId);
            };
            actions.Children.Add(revoke);
            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);
            var info = new StackPanel();
            var icon = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            icon.Children.Add(new TextBlock { Text = "", Style = (Style)FindResource("Icon"), Margin = new Thickness(0, 0, 12, 0) });
            info.Children.Add(new TextBlock { Text = d.DisplayName });
            info.Children.Add(new TextBlock
            {
                Text = $"{d.Model} · emparejado {d.PairedUtc.ToLocalTime():d} · visto {d.LastSeenUtc.ToLocalTime():g}",
                Style = (Style)FindResource("CaptionText"),
            });
            icon.Children.Add(info);
            dock.Children.Add(icon);
            card.Child = dock;
            DeviceList.Children.Add(card);
        }
    }

    private void RefreshPairingCountdown()
    {
        string? code = _app.Pairing.CurrentCode;
        if (code == null)
        {
            PairCode.Text = "— — —";
            PairExpiry.Text = "Código caducado. Genera uno nuevo.";
            QrImage.Source = null;
            _qrPayload = null;
            return;
        }
        PairCode.Text = $"{code[..3]} {code[3..]}";
        var left = _app.Pairing.CodeExpiresUtc - DateTime.UtcNow;
        PairExpiry.Text = $"Caduca en {(int)left.TotalMinutes}:{left.Seconds:00} · un solo uso";
        string url = SettingsStore.Current.RemoteEnabled ? SettingsStore.Current.EffectiveSignalingUrl : "";
        string payload = _app.Pairing.BuildQrPayload(_app.Lan.Port, url);
        if (payload != _qrPayload)
        {
            _qrPayload = payload;
            QrImage.Source = MakeQr(payload);
        }
    }

    private static BitmapImage MakeQr(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        byte[] png = new PngByteQRCode(data).GetGraphic(8);
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = new MemoryStream(png);
        img.EndInit();
        img.Freeze();
        return img;
    }

    private void RefreshUpdates()
    {
        var u = _app.Updates;
        var latest = u.Latest;
        bool available = u.State is UpdateState.Available or UpdateState.ReadyToInstall or UpdateState.Downloading
                         || (u.State == UpdateState.Error && latest != null && latest.Version > AppInfo.Version);
        UpdateBadge.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        UpdateTitle.Text = available ? $"Nueva versión disponible: {latest!.Version}" : "DualScreen está actualizado";
        UpdateVersions.Text = $"Versión actual: {AppInfo.VersionString}" + (latest != null ? $" · Última publicada: {latest.Version}" : "");
        UpdateStatus.Text = u.State switch
        {
            UpdateState.Checking => "Buscando actualizaciones…",
            UpdateState.Downloading => $"Descargando… {u.DownloadProgress:P0}",
            UpdateState.ReadyToInstall => "Descarga verificada (SHA-256 y firma). Reiniciando para instalar…",
            UpdateState.Error => u.Error ?? "Error",
            UpdateState.UpToDate => u.LastCheckUtc is { } t ? $"Última comprobación: {t.ToLocalTime():g}" : "",
            _ => UpdateService.HasPublicKey ? "" : "Compilación de desarrollo: sin clave de verificación de actualizaciones.",
        };
        UpdateProgress.Visibility = u.State == UpdateState.Downloading ? Visibility.Visible : Visibility.Collapsed;
        UpdateProgress.Value = u.DownloadProgress;
        UpdateNowButton.Visibility = PostponeButton.Visibility = available && u.State != UpdateState.Downloading ? Visibility.Visible : Visibility.Collapsed;
        CheckButton.IsEnabled = u.State is not (UpdateState.Checking or UpdateState.Downloading);
        ReleaseNotes.Text = string.IsNullOrWhiteSpace(latest?.Notes) ? "—" : latest!.Notes;
        UpdateSourceText.Text = $"Fuente: github.com/{AppInfo.Repo.Owner}/{AppInfo.Repo.Repo} (GitHub Releases)";
    }

    private void RefreshSettingsStatus()
    {
        bool hidden = ((App)Application.Current).IsHidden;
        HideAppButton.Content = hidden ? "Está oculta" : "Ocultar aplicación";
        HideAppButton.IsEnabled = !hidden;
        bool svc = Core.BackgroundService.IsInstalled();
        ServiceButton.Content = svc ? "Desactivar servicio" : "Activar servicio";
        var st = DriverInstaller.GetStatus();
        bool installed = st != Display.DriverStatus.NotInstalled;
        bool ok = st == Display.DriverStatus.Ok;
        DriverStatus.Text = st switch
        {
            Display.DriverStatus.Ok => "Controlador instalado y en funcionamiento",
            Display.DriverStatus.Outdated => "Hay una versión nueva del controlador",
            Display.DriverStatus.Failed => "El controlador está detenido",
            Display.DriverStatus.AccessDenied => "El controlador necesita una reparación",
            _ => "Controlador no instalado",
        };
        DriverDetail.Text = st switch
        {
            Display.DriverStatus.Outdated => $"Instalado {DriverInstaller.InstalledVersion()}, incluido en esta versión {DriverInstaller.EmbeddedVersion}. «Actualizar» lo reemplaza (un aviso de administrador).",
            Display.DriverStatus.Failed => "Windows lo detuvo (por ejemplo tras un error de una versión anterior). «Actualizar» instala el incluido y lo reinicia.",
            Display.DriverStatus.AccessDenied => "Está instalado pero DualScreen no tiene permiso para usarlo. «Reparar» lo corrige (un aviso de administrador).",
            _ => "",
        };
        if (DriverDetail.Text.Length == 0) DriverDetail.Text = installed
            ? "Windows puede crear el monitor virtual DualScreen (Configuración → Sistema → Pantalla)."
            : DriverInstaller.HasEmbeddedPackage
                ? "Necesario para el modo extendido. Se pedirá permiso de administrador una sola vez y se instalará también el certificado del controlador DualScreen."
                : "Esta compilación no incluye el paquete del controlador (consulta docs/DRIVER.md).";
        DriverInstallButton.Visibility = Visibility.Visible;
        // Keep it accent-colored only when action is needed; a working driver shows a quiet "Reinstalar".
        DriverInstallButton.Style = ok ? (Style)FindResource(typeof(Button)) : (Style)FindResource("AccentButton");
        DriverInstallButton.Content = st switch
        {
            Display.DriverStatus.AccessDenied => "Reparar",
            Display.DriverStatus.Failed => "Reparar",
            Display.DriverStatus.Ok => "Reinstalar",
            _ => "Instalar",
        };
        DriverUninstallButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        DataPath.Text = AppPaths.DataDir;
        AboutText.Text = $"DualScreen {AppInfo.VersionString} · Protocolo v{AppInfo.ProtocolVersion} · ID del PC {_app.Identity.HostId}";
    }

    private void LoadSettingsIntoControls()
    {
        var s = SettingsStore.Current;
        ModeExtended.IsChecked = s.Mode == DisplayMode.Extended;
        ModeMirror.IsChecked = s.Mode == DisplayMode.Mirror;
        OrientationBox.SelectedIndex = (int)s.Orientation;
        QualityBox.SelectedIndex = (int)s.Quality;
        PerformanceBox.SelectedIndex = (int)s.Performance;
        CodecBox.SelectedIndex = (int)s.Codec;
        BitrateSlider.Value = s.MaxBitrateMbps;
        BitrateValue.Text = s.MaxBitrateMbps == 0 ? "Auto" : $"{s.MaxBitrateMbps} Mbps";
        StartupToggle.IsChecked = StartupRegistration.IsEnabled();
        NotifyToggle.IsChecked = s.ShowNotifications;
        AutoUpdateToggle.IsChecked = s.AutoCheckUpdates;
        HostNameBox.Text = s.HostName;
        LanToggle.IsChecked = s.LanEnabled;
        AnnounceToggle.IsChecked = s.AnnounceOnLan;
        LanNoCodeToggle.IsChecked = s.LanNoCode;
        StartMinimizedToggle.IsChecked = s.StartMinimized;
        ReceiverAudioToggle.IsChecked = s.ReceiverAudio;
        AcceptCastsToggle.IsChecked = s.AcceptCasts;
        RemoteInputToggle.IsChecked = s.AllowRemoteInput;
        PortBox.Text = s.LanPort.ToString();
        RemoteToggle.IsChecked = s.RemoteEnabled;
        SignalingBox.Text = s.SignalingUrl;
        StunBox.Text = s.StunUrls;
        TurnBox.Text = s.TurnUrl;
        TurnUserBox.Text = s.TurnUser;
        TurnPassBox.Password = s.GetTurnPassword() ?? "";
    }

    // ------------------------------------------------------------------ handlers

    private void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Session != null && !_app.Session.IsClosed) _app.Disconnect();
        else Navigate("connection");
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SettingsStore.Update(s => s.Mode = ModeMirror.IsChecked == true ? DisplayMode.Mirror : DisplayMode.Extended);
        RefreshDisplayOptions();
        _ = _app.RestartStreamingAsync();
    }

    private void DisplaySetting_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        SettingsStore.Update(s =>
        {
            if (ResolutionBox.SelectedItem is ComboBoxItem r) s.Resolution = (string)r.Tag;
            if (RefreshBox.SelectedItem is ComboBoxItem f) s.RefreshRate = (int)f.Tag;
            if (OrientationBox.SelectedIndex >= 0) s.Orientation = (Core.Orientation)OrientationBox.SelectedIndex;
            if (QualityBox.SelectedIndex >= 0) s.Quality = (QualityPreset)QualityBox.SelectedIndex;
            if (PerformanceBox.SelectedIndex >= 0) s.Performance = (PerformancePreset)PerformanceBox.SelectedIndex;
            if (CodecBox.SelectedIndex >= 0) s.Codec = (CodecPreference)CodecBox.SelectedIndex;
        });
        if (sender == ResolutionBox) RefreshDisplayOptions();
        bool replug = sender == ResolutionBox || sender == RefreshBox || sender == OrientationBox;
        _ = _app.RestartStreamingAsync(replug);
    }

    private void Bitrate_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BitrateValue == null) return;
        int v = (int)BitrateSlider.Value;
        BitrateValue.Text = v == 0 ? "Auto" : $"{v} Mbps";
        if (_loading) return;
        SettingsStore.Update(s => s.MaxBitrateMbps = v);
    }

    private void NewCode_Click(object sender, RoutedEventArgs e)
    {
        _app.Pairing.NewCode();
        RefreshConnection();
    }

    private async void InstallDriver_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = await Task.Run(() => DriverInstaller.RunElevated("install"));
        MessageBox.Show(this, string.IsNullOrWhiteSpace(msg) ? (ok ? "Controlador instalado." : "La instalación falló.") : msg,
            "DualScreen", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        RefreshAll();
    }

    private async void UninstallDriver_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "¿Desinstalar el controlador de pantalla virtual? El modo extendido dejará de estar disponible.",
                "DualScreen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _app.Disconnect();
        var (ok, msg) = await Task.Run(() => DriverInstaller.RunElevated("uninstall"));
        MessageBox.Show(this, msg, "DualScreen", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        RefreshAll();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await _app.Updates.CheckAsync(userInitiated: true);

    private async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        UpdateNowButton.IsEnabled = false;
        try
        {
            string? file = _app.Updates.VerifiedFile ?? await _app.Updates.DownloadAndVerifyAsync();
            if (file != null && _app.Updates.LaunchUpdater(file))
                ((App)Application.Current).ExitApplication();
        }
        finally { UpdateNowButton.IsEnabled = true; }
    }

    private void Postpone_Click(object sender, RoutedEventArgs e)
    {
        _app.Updates.Postpone(TimeSpan.FromDays(1));
        UpdateStatus.Text = "Te lo recordaremos mañana.";
    }

    private void AutoUpdate_Click(object sender, RoutedEventArgs e) =>
        SettingsStore.Update(s => s.AutoCheckUpdates = AutoUpdateToggle.IsChecked == true);

    private void Startup_Click(object sender, RoutedEventArgs e) => StartupRegistration.Set(StartupToggle.IsChecked == true);

    private void Notify_Click(object sender, RoutedEventArgs e) =>
        SettingsStore.Update(s => s.ShowNotifications = NotifyToggle.IsChecked == true);

    private void HideApp_Click(object sender, RoutedEventArgs e)
    {
        const string msg =
            "DualScreen va a seguir funcionando pero sin icono ni ventana, invisible en la barra de tareas y en Alt+Tab.\n\n" +
            "Para volver a verla:\n" +
            "• Ejecutá DualScreen.exe otra vez (no abre otra copia: muestra la que ya está).\n" +
            "• O presioná Ctrl + Alt + Shift + D.\n\n" +
            "Para dejar de ocultarla de forma permanente, mostrala con cualquiera de esos métodos y desactivá «Ocultar aplicación» en Configuración.\n\n¿Ocultar ahora?";
        var r = MessageBox.Show(this, msg, "Ocultar DualScreen", MessageBoxButton.OKCancel, MessageBoxImage.Information);
        if (r != MessageBoxResult.OK) return;
        ((App)Application.Current).SetHidden(true);
    }

    private async void Service_Click(object sender, RoutedEventArgs e)
    {
        bool installed = Core.BackgroundService.IsInstalled();
        ServiceButton.IsEnabled = false;
        var (ok, msg) = await Task.Run(() => Core.BackgroundService.RunElevated(installed ? "uninstall" : "install"));
        ServiceButton.IsEnabled = true;
        if (!string.IsNullOrWhiteSpace(msg))
            MessageBox.Show(this, msg, "DualScreen", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        RefreshSettingsStatus();
    }

    private void HostName_LostFocus(object sender, RoutedEventArgs e)
    {
        string name = HostNameBox.Text.Trim();
        if (name.Length is > 0 and <= 64) SettingsStore.Update(s => s.HostName = name);
    }

    private void Network_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SettingsStore.Update(s =>
        {
            s.LanEnabled = LanToggle.IsChecked == true;
            s.AnnounceOnLan = AnnounceToggle.IsChecked == true;
            s.LanNoCode = LanNoCodeToggle.IsChecked == true;
            if (int.TryParse(PortBox.Text, out int port) && port is > 1024 and < 65536) s.LanPort = port;
            s.RemoteEnabled = RemoteToggle.IsChecked == true;
            s.SignalingUrl = SignalingBox.Text.Trim();
            s.StunUrls = StunBox.Text.Trim();
            s.TurnUrl = TurnBox.Text.Trim();
            s.TurnUser = TurnUserBox.Text.Trim();
            s.SetTurnPassword(TurnPassBox.Password);
        });
        _app.ApplyNetworkSettings();
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true });

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

/// <summary>Mica backdrop, dark title bar and rounded corners through DWM (Windows 11; graceful on Windows 10).</summary>
internal static class Backdrop
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMWA_BORDER_COLOR = 34;

    public static void Apply(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        int dark = 1, round = 2, none = 1, border = 0x00422E2A; // COLORREF 0x00BBGGRR = #2A2E42
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
        // Solid deep-navy surface (the theme's WindowBrush) instead of the translucent Mica material.
        if (Environment.OSVersion.Version.Build >= 22621)
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref none, sizeof(int));
    }
}

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(AppInfo.ProductName) is string v && v.Contains(AppPaths.ExePath, StringComparison.OrdinalIgnoreCase);
    }

    public static void Set(bool enabled)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) k.SetValue(AppInfo.ProductName, $"\"{AppPaths.ExePath}\" --background");
        else k.DeleteValue(AppInfo.ProductName, false);
    }
}
