using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SmogShield_Pakistan.DSA.Stack;
using SmogShield_Pakistan.Services;

namespace SmogShield_Pakistan.Views
{
    public partial class SettingsView : UserControl
    {

        private int _draftLimit;

        // Stack (LIFO): every edit of the draft limit is pushed, Ctrl+Z pops the previous value back.
        private readonly ArrayStack<int> _draftHistory = new();
        private bool _undoing;

        // The alert-limit box can be typed in either unit (µg/m³ or AQI); the stored
        // draft limit is always PM2.5 in µg/m³ - the same value every flag uses.
        private bool _limitInAqi;

        private sealed class FlagCity
        {
            public string Name = "";
            public double Pm25;
        }

        private readonly FlagCity[] FlagCities =
        {
            new() { Name = "Lahore", Pm25 = 0 },
            new() { Name = "Karachi", Pm25 = 0 },
            new() { Name = "Islamabad", Pm25 = 0 },
        };

        public SettingsView()
        {
            InitializeComponent();
            TxtLimit.PreviewKeyDown += TxtLimit_PreviewKeyDown;
            Services.WorldClock.Ticked += () => DateText.Text = Services.WorldClock.LongText();
            DateText.Text = Services.WorldClock.LongText();
            IsVisibleChanged += async (_, _) =>
            {
                if (!IsVisible) return;
                await LoadDataAsync();
            };
        }

        private void BtnDsaLab_Click(object sender, MouseButtonEventArgs e)
        {
            var lab = new DsaLabWindow { Owner = Window.GetWindow(this) };
            lab.Show();
        }

        private void TxtLimit_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Z || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            if (_draftHistory.IsEmpty) return;

            int previous = _draftHistory.Pop();
            _undoing = true;
            try
            {
                TxtLimit.Text = LimitInputText(previous);
                TxtLimit.CaretIndex = TxtLimit.Text.Length;
            }
            finally
            {
                _undoing = false;
            }

            _draftLimit = previous;
            RefreshPreview();
            e.Handled = true;
        }

        private MainWindow? Mw => Window.GetWindow(this) as MainWindow;

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is not MainWindow mw) return;
            if (e.ClickCount == 2)
                mw.WindowState = mw.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else
            { try { mw.DragMove(); } catch { } }
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw) mw.WindowState = WindowState.Minimized;
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
            {
                mw.WindowState = mw.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                UpdateMaxIcon();
            }
        }

        private void UpdateMaxIcon()
        {
            if (MaxPath == null || Window.GetWindow(this) is not Window win) return;
            var key = win.WindowState == WindowState.Maximized ? "Icon.WindowRestore" : "Icon.WindowMaximize";
            if (TryFindResource(key) is Geometry geo)
                MaxPath.Data = geo;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw) mw.Close();
        }

        private void NavDashboard_Click(object sender, MouseButtonEventArgs e) => Mw?.ShowDashboard();
        private void NavRanking_Click(object sender, MouseButtonEventArgs e) => Mw?.ShowRanking();
        private void NavSearch_Click(object sender, MouseButtonEventArgs e) => Mw?.ShowSearch();
        private void NavCompare_Click(object sender, MouseButtonEventArgs e) => Mw?.ShowCompare();

        private void WorkspaceTitle_Click(object sender, MouseButtonEventArgs e)
        {
            var popup = new Popup();
            popup.PlacementTarget = WorkspaceTitle;
            popup.Width = 200;
            popup.IsOpen = true;

            var panel = new StackPanel();

            Border AddItem(string title, Action action)
            {
                var item = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 7, 10, 7),
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                item.MouseLeftButtonDown += (_, _) => { popup.IsOpen = false; action(); };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = title, FontSize = 12, Foreground = (Brush)FindResource("MainText") });
                item.Child = sp;
                panel.Children.Add(item);
                return item;
            }

            AddItem("Dashboard", () => { if (Window.GetWindow(this) is MainWindow mw) mw.ShowDashboard(); });
            AddItem("Ranking", () => { if (Window.GetWindow(this) is MainWindow mw) mw.ShowRanking(); });
            AddItem("Search", () => { if (Window.GetWindow(this) is MainWindow mw) mw.ShowSearch(); });
            AddItem("Compare", () => { if (Window.GetWindow(this) is MainWindow mw) mw.ShowCompare(); });
            AddItem("Settings", () => { if (Window.GetWindow(this) is MainWindow mw) mw.ShowSettings(); });

            var content = new Border
            {
                Background = Brushes.White,
                BorderBrush = (Brush)FindResource("BorderGray"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6),
                Child = panel
            };
            popup.Child = content;
        }

        private void UserDetails_Click(object sender, MouseButtonEventArgs e)
        {
            var popup = new Popup();
            popup.PlacementTarget = UserDetailsBox;
            popup.Width = 220;
            popup.IsOpen = true;

            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = "Name", FontSize = 10, Foreground = (Brush)FindResource("LightGrayText") });
            panel.Children.Add(new TextBlock { Text = AppSettings.VisitorName, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("MainText") });
            panel.Children.Add(new TextBlock { Text = "Email", FontSize = 10, Foreground = (Brush)FindResource("LightGrayText") });
            panel.Children.Add(new TextBlock { Text = AppSettings.VisitorEmail, FontSize = 12, Foreground = (Brush)FindResource("MainText") });
            panel.Children.Add(new TextBlock { Text = "Purpose", FontSize = 10, Foreground = (Brush)FindResource("LightGrayText") });
            panel.Children.Add(new TextBlock { Text = AppSettings.VisitorPurpose, FontSize = 12, Foreground = (Brush)FindResource("MainText") });

            var closeBorder = new Border
            {
                Width = 22,
                Height = 22,
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 8, 0, 0)
            };
            closeBorder.MouseLeftButtonDown += (_, _) => popup.IsOpen = false;
            closeBorder.Child = new TextBlock { Text = "✕", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(closeBorder);

            var content = new Border
            {
                Background = Brushes.White,
                BorderBrush = (Brush)FindResource("BorderGray"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Child = panel
            };
            popup.Child = content;
        }
        private void BtnEndSession_Click(object sender, MouseButtonEventArgs e) => Mw?.ShowLanding();

        private async void SettingsView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDataAsync();
        }

        private async System.Threading.Tasks.Task LoadDataAsync()
        {
            ApplySession();
            _draftLimit = AppSettings.Threshold;
            _limitInAqi = AppSettings.Unit == DisplayUnit.Aqi;
            TxtLimitUnit.Text = _limitInAqi ? "AQI" : "µg/m³";
            SetLimitInput(_draftLimit);
            SetUnit(AppSettings.Unit == DisplayUnit.UgM3);
            UpdateSourceBadge();

            try
            {
                var readings = await Services.HawanamaService.GetReadingsAsync();

                // Same shared city summary as Landing/Dashboard/Ranking/Compare, so the
                // threshold preview flags the exact value those screens display.
                var summaries = Services.CitySummaryBuilder.Build(readings);
                foreach (var fc in FlagCities)
                {
                    var summary = Services.CitySummaryBuilder.Find(summaries, fc.Name);
                    fc.Pm25 = summary is { HasFreshData: true } ? summary.Pm25 : 0;
                }
            }
            catch (Exception ex)
            {
                Services.AppLog.Warn("Settings: threshold preview readings could not be loaded", ex);
                DataNoticeText.Text = "Could not load preview readings · see " + Services.AppLog.LogFile;
            }

            UpdateSourceBadge();
            DataNoticeText.Text = Services.HawanamaService.SourceKind == Services.HawanamaService.DataSourceKind.Live
                ? "Live Hawanama data · Last sync " + Services.HawanamaService.LastFetchPktText + " · " + Services.HawanamaService.SourceAttribution
                : "Hawanama offline · " + Services.HawanamaService.SourceLabel.Trim().ToLowerInvariant();
            RefreshPreview();
        }

        private void ApplySession()
        {
            string name = AppSettings.VisitorName;
            VisitorNameBig.Text = name;
            VisitorNameText.Text = name;
            VisitorInitials.Text = AppSettings.Initials;
            ProfileInitials.Text = AppSettings.Initials;
            VisitorRoleText.Text = AppSettings.RoleText;
            ProfileRoleText.Text = AppSettings.RoleText + " · Logged-in session";
        }

        private void UpdateSourceBadge()
        {
            SourceBadgeText.Text = Services.HawanamaService.IsSyncing
                ? "  SYNCING LIVE DATA…"
                : Services.HawanamaService.SourceLabel;
            SourceBadgeText.Foreground = Services.HawanamaService.SourceKind == Services.HawanamaService.DataSourceKind.Live
                ? new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F))
                : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
        }

        public void RefreshPreview()
        {
            int saved = AppSettings.Threshold;
            bool ug = AppSettings.Unit == DisplayUnit.UgM3;
            TxtSavedLimit.Text = $"Current saved limit: {LimitStr(saved)}";
            string history = _draftHistory.Count > 0 && _draftHistory.Peek() != _draftLimit
                ? $" · was {LimitStr(_draftHistory.Peek())}"
                : "";
            TxtDraftLimit.Text = $"Draft limit: {LimitStr(_draftLimit)}{history}";
            TxtPreviewSub.Text = $"Effect of your draft limit on current readings. These flags use PM2.5 > {_draftLimit} µg/m³ (≈ {Services.HawanamaService.Pm25ToAqi(_draftLimit)} AQI)";
            TxtLahoreVal.Text = PreviewVal(FlagCities[0].Pm25, ug);
            TxtKarachiVal.Text = PreviewVal(FlagCities[1].Pm25, ug);
            TxtIslamabadVal.Text = PreviewVal(FlagCities[2].Pm25, ug);
            int changes = _draftLimit == saved ? 0 : 1;
            TxtChangeNote.Text = changes == 0
                ? "No unsaved changes"
                : $"{changes} threshold change · Not saved yet";
            TxtUnsavedBadge.Text = changes == 0 ? "SAVED STATE" : "UNSAVED EXAMPLE";

            int flaggedNow = 0, flaggedBefore = 0;
            int lahoreFlag = -1, karachiFlag = -1, islamabadFlag = -1;

            foreach (var c in FlagCities)
            {
                if (c.Pm25 <= 0) continue;

                bool now = c.Pm25 > _draftLimit;
                bool before = c.Pm25 > saved;
                if (now) flaggedNow++;
                if (before) flaggedBefore++;
                if (c.Name == "Lahore") lahoreFlag = now ? 1 : 0;
                if (c.Name == "Karachi") karachiFlag = now ? 1 : 0;
                if (c.Name == "Islamabad") islamabadFlag = now ? 1 : 0;
            }

            ApplyBadge(BadgeLahore, TxtLahoreBadge, lahoreFlag);
            ApplyBadge(BadgeKarachi, TxtKarachiBadge, karachiFlag);
            ApplyBadge(BadgeIslamabad, TxtIslamabadBadge, islamabadFlag);

            var karachi = FlagCities[1];
            bool karachiClears = karachi.Pm25 > 0 && karachi.Pm25 > saved && karachi.Pm25 <= _draftLimit;
            TxtKarachiNote.Text = karachiClears ? "Flag clears" : "";

            TxtFlaggedCount.Text = flaggedBefore == flaggedNow
                ? $"  Flagged cities: {flaggedNow} in this preview"
                : $"  Flagged cities: {flaggedBefore} → {flaggedNow} in this preview";
        }

        private static string PreviewVal(double pm25, bool ug) =>
            pm25 <= 0 ? "—" :
            ug ? pm25.ToString("0.0") + " µg/m³" : Services.HawanamaService.Pm25ToAqi(pm25).ToString("0") + " AQI";

        private void ApplyBadge(Border badge, TextBlock text, int state)
        {
            if (state < 0)
            {
                badge.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
                text.Text = "NO DATA YET";
                text.Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            }
            else if (state == 1)
            {
                badge.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xE2, 0xE2));
                text.Text = "ABOVE THRESHOLD";
                text.Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));
            }
            else
            {
                badge.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
                text.Text = "BELOW THRESHOLD";
                text.Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            }
        }

        private void TxtLimit_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded || _undoing) return;
            if (int.TryParse(TxtLimit.Text, out int v) && v >= 0 && v <= 500)
            {
                // The box may be in AQI; the draft limit itself is always PM2.5 µg/m³.
                int pm25 = _limitInAqi
                    ? Math.Clamp((int)Math.Round(Services.HawanamaService.AqiToPm25(v)), 0, 500)
                    : v;
                if (pm25 != _draftLimit) _draftHistory.Push(_draftLimit);
                _draftLimit = pm25;
                RefreshPreview();
            }
        }

        /// <summary>Saved/draft limit rendered in the unit currently selected for the limit box.</summary>
        private string LimitStr(int pm25) => _limitInAqi
            ? $"> {Services.HawanamaService.Pm25ToAqi(pm25)} AQI"
            : $"> {pm25} µg/m³";

        /// <summary>The stored µg/m³ limit as text in the selected input unit.</summary>
        private string LimitInputText(int pm25) => _limitInAqi
            ? Services.HawanamaService.Pm25ToAqi(pm25).ToString("0")
            : pm25.ToString();

        /// <summary>Writes the stored limit into the box in the selected unit without touching history.</summary>
        private void SetLimitInput(int pm25)
        {
            _undoing = true;
            try
            {
                TxtLimit.Text = LimitInputText(pm25);
            }
            finally
            {
                _undoing = false;
            }
        }

        private void LimitUnitSuffix_Click(object sender, MouseButtonEventArgs e)
        {
            _limitInAqi = !_limitInAqi;
            TxtLimitUnit.Text = _limitInAqi ? "AQI" : "µg/m³";
            SetLimitInput(_draftLimit);
            RefreshPreview();
        }

        private void UnitUgm_Click(object sender, MouseButtonEventArgs e)
        {
            AppSettings.SetUnit(DisplayUnit.UgM3);
            SetUnit(true);
            RefreshPreview();
        }

        private void UnitAqi_Click(object sender, MouseButtonEventArgs e)
        {
            AppSettings.SetUnit(DisplayUnit.Aqi);
            SetUnit(false);
            RefreshPreview();
        }

        private void SetUnit(bool isUgm)
        {
            UnitUgm.Style = (Style)FindResource(isUgm ? "UnitBtnActive" : "UnitBtn");
            UnitAqi.Style = (Style)FindResource(isUgm ? "UnitBtn" : "UnitBtnActive");
            UnitUgm.Child = isUgm ? BuildUnitContent("µg/m³") : BuildPlainUnit("µg/m³");
            UnitAqi.Child = isUgm ? BuildPlainUnit("AQI") : BuildUnitContent("AQI");
        }

        private UIElement BuildUnitContent(string label)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new Path
            {
                Data = (Geometry)FindResource("Icon.Check"),
                Fill = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F)),
                Stretch = Stretch.Uniform,
                Width = 12,
                Height = 12,
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = "  " + label,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F)),
                VerticalAlignment = VerticalAlignment.Center
            });
            return sp;
        }

        private static UIElement BuildPlainUnit(string label) => new TextBlock
        {
            Text = label,
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80))
        };

        private void BtnSave_Click(object sender, MouseButtonEventArgs e)
        {
            AppSettings.SetThreshold(_draftLimit);
            _draftHistory.Clear();
            RefreshPreview();
        }

        private void BtnCancel_Click(object sender, MouseButtonEventArgs e)
        {
            _draftLimit = AppSettings.Threshold;
            SetLimitInput(_draftLimit);
            _draftHistory.Clear();
            RefreshPreview();
        }
    }
}
