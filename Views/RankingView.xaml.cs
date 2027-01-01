using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SmogShield_Pakistan.DSA.Sorting;
using SmogShield_Pakistan.DSA.Trees;
using SmogShield_Pakistan.Services;

namespace SmogShield_Pakistan.Views
{

    public class CityRank
    {
        public string City { get; set; } = "";
        public string Region { get; set; } = "";
        public double Pm25 { get; set; }

        public string Rank { get; set; } = "";
        public string Pollutant { get; set; } = "PM2.5";
        public string ValueDisplay { get; set; } = "";
        public string Unit { get; set; } = "µg/m³";
        public double BarWidth { get; set; }
        public Brush RowBg { get; set; } = Brushes.Transparent;
        public Brush RankBg { get; set; } = Brushes.Transparent;
        public Brush RankFg { get; set; } = Brushes.Black;
        public Brush BarColor { get; set; } = Brushes.Gray;
        public Brush Top5Bg { get; set; } = Brushes.Transparent;
        public Brush Top5Fg { get; set; } = Brushes.Gray;
        public Visibility Top5Vis { get; set; } = Visibility.Collapsed;

        // Smog-gun advisory: shown when the city's PM2.5 is above the Settings alert limit
        // (SmogGunAdvisor, i.e. AppSettings.Threshold) - same rule as every other flag.
        public Brush SmogGunBg { get; set; } = Brushes.Transparent;
        public Brush SmogGunFg { get; set; } = Brushes.Gray;
        public Visibility SmogGunVis { get; set; } = Visibility.Collapsed;
    }

    public class CoverageRow
    {
        public string City { get; set; } = "";
        public string Region { get; set; } = "";
        public string Status { get; set; } = "";
        public string Availability { get; set; } = "";
        public string Frequency { get; set; } = "";
        public string Latest { get; set; } = "";
        public Brush StatusBg { get; set; } = Brushes.Transparent;
        public Brush StatusFg { get; set; } = Brushes.Gray;
    }

    public partial class RankingView : UserControl
    {

        private readonly List<CityRank> _cities = new();

        private bool _descending = true;
        private string _pollutant = "PM2.5";
        private bool _staleFallback;   // true when no city has fresh data, so the ranking is labelled stale

        private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
        private static readonly Brush GreenDark = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F));
        private static readonly Brush GreenBg = new SolidColorBrush(Color.FromRgb(0xDC, 0xFC, 0xE7));
        private static readonly Brush GreenRow = new SolidColorBrush(Color.FromRgb(0xF0, 0xFD, 0xF4));
        private static readonly Brush GrayBg = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
        private static readonly Brush Gray6 = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
        private static readonly Brush Gray9 = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
        private static readonly Brush AmberBg = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7));
        private static readonly Brush AmberFg = new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
        private static readonly Brush RedBg = new SolidColorBrush(Color.FromRgb(0xFE, 0xE2, 0xE2));
        private static readonly Brush RedFg = new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));
        private static readonly Brush RedBorder = new SolidColorBrush(Color.FromRgb(0xFE, 0xCA, 0xCA));
        private static readonly Brush ClearBg = new SolidColorBrush(Color.FromRgb(0xF0, 0xFD, 0xF4));
        private static readonly Brush ClearFg = new SolidColorBrush(Color.FromRgb(0x16, 0x65, 0x34));
        private static readonly Brush ClearBorder = new SolidColorBrush(Color.FromRgb(0xBB, 0xF7, 0xD0));

        public RankingView()
        {
            InitializeComponent();
            AppSettings.Changed += OnSettingsChanged;
            Services.WorldClock.Ticked += () => DateText.Text = Services.WorldClock.ShortText();
            DateText.Text = Services.WorldClock.ShortText();
            IsVisibleChanged += async (_, _) =>
            {
                if (!IsVisible) return;
                await LoadDataAsync();
            };
        }

        private void ApplySession()
        {
            VisitorNameText.Text = AppSettings.VisitorName;
            VisitorInitials.Text = AppSettings.Initials;
            VisitorRoleText.Text = AppSettings.RoleText;
        }

        private void OnSettingsChanged()
        {
            ApplySession();
            RefreshRanking();
        }

        private async void RankingView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDataAsync();
        }

        private async System.Threading.Tasks.Task LoadDataAsync()
        {
            try
            {

                ApplySession();
                UpdateSourceBadge();
                RefreshRanking();

                var readings = await Services.HawanamaService.GetReadingsAsync();
                ApplyReadings(readings);
                ApplyCoverage(await Services.HawanamaService.GetCityCoverageAsync());
                RefreshRanking();
                UpdateSourceBadge();
                DataNoticeText.Text = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live
                    ? (_staleFallback
                        ? $"Live Hawanama data · no fresh stations right now · {_cities.Count} cities shown from stale readings · Last sync {HawanamaService.LastFetchPktText} · {HawanamaService.SourceAttribution}"
                        : $"Live Hawanama data · {_cities.Count} cities with fresh stations · Last sync {HawanamaService.LastFetchPktText} · {HawanamaService.SourceAttribution}")
                    : "Hawanama offline · " + HawanamaService.SourceLabel.Trim().ToLowerInvariant();
            }
            catch (Exception ex)
            {
                Services.AppLog.Warn("Ranking: readings could not be loaded", ex);
                DataNoticeText.Text = "Could not load rankings · see " + Services.AppLog.LogFile;
                RefreshRanking();
            }
        }

        private void UpdateSourceBadge()
        {
            SourceBadgeText.Text = HawanamaService.IsSyncing ? "  SYNCING LIVE DATA…" : HawanamaService.SourceLabel;
            SourceBadgeText.Foreground = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live
                ? GreenDark
                : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
        }

        private void ApplyReadings(List<SmogShield_Pakistan.Models.Reading> readings)
        {
            // Same shared aggregation as Landing/Dashboard/Compare: mean PM2.5 of a city's
            // fresh stations, rounded to 1 dp. Stale-only cities are used only when nothing
            // is fresh, and the ranking is labelled accordingly.
            var summaries = CitySummaryBuilder.Build(readings);
            var fresh = summaries.Where(s => s.HasFreshData).ToList();
            _staleFallback = fresh.Count == 0;
            var pool = _staleFallback ? summaries : fresh;

            _cities.Clear();
            foreach (var s in pool)
            {
                _cities.Add(new CityRank
                {
                    City = s.City,
                    Region = RegionFor(s.City),
                    Pm25 = s.Pm25
                });
            }
        }

        private static string RegionFor(string city) => HawanamaService.ProvinceOf(city);

        private void ApplyCoverage(IReadOnlyList<HawanamaService.CityCoverage> coverage)
        {
            var regular = coverage.Where(c => c.RegularlyReporting).Select(ToCoverageRow).ToList();
            var other = coverage.Where(c => c.Stations > 0 && !c.RegularlyReporting).Select(ToCoverageRow).ToList();

            RegularCitiesList.ItemsSource = regular;
            OtherCitiesList.ItemsSource = other;
            TxtCoverageTotal.Text = $"{coverage.Count} cities";
            TxtRegularCount.Text = $"{regular.Count} of {coverage.Count} cities regularly reporting";
            TxtOtherCount.Text = $"{other.Count} of {coverage.Count} cities with partial or stale coverage";
            TxtRegularEmpty.Visibility = regular.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtOtherEmpty.Visibility = other.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static CoverageRow ToCoverageRow(HawanamaService.CityCoverage c)
        {
            (Brush bg, Brush fg) = c.Status switch
            {
                "Regular" => (GreenBg, GreenDark),
                "Intermittent" => (AmberBg, AmberFg),
                _ => (GrayBg, Gray6)
            };

            return new CoverageRow
            {
                City = c.City,
                Region = c.Province,
                Status = c.Status,
                Availability = c.AvailabilityText,
                Frequency = c.FrequencyText,
                Latest = c.LatestText,
                StatusBg = bg,
                StatusFg = fg
            };
        }

        private void RefreshRanking()
        {
            if (_cities.Count == 0)
            {
                RankingList.ItemsSource = Array.Empty<CityRank>();
                TxtTotalCities.Text = "0";
                TxtRegionCount.Text = "Across 0 regions";
                TxtHighestVal.Text = "—";
                TxtLowestVal.Text = "—";
                TxtHighestCity.Text = "No city data";
                TxtLowestCity.Text = "No city data";
                TxtHighestUnit.Text = "";
                TxtLowestUnit.Text = "";
                TxtShowing.Text = "No measured city readings yet · " + HawanamaService.SourceLabel.Trim();
                TxtOrder.Text = _descending ? "DESCENDING ORDER" : "ASCENDING ORDER";
                TxtAlgoDetail.Text =
                    "Rankings are built from city averages of fresh measured PM2.5 stations; no readings are available right now.";
                UpdateSmogGunBanner(Array.Empty<CityRank>());
                return;
            }

            _pollutant = "PM2.5";

            var work = _cities.Select(c => new CityRank
            {
                City = c.City, Region = c.Region, Pm25 = c.Pm25
            }).ToList();

            if (_descending) MergeSort.Sort(work, c => c.Pm25, true);
            else QuickSort.Sort(work, c => c.Pm25, false);

            double max = work.Max(c => c.Pm25);
            double min = work.Min(c => c.Pm25);
            double range = max - min; if (range < 1) range = 1;

            for (int i = 0; i < work.Count; i++)
            {
                var c = work[i];
                c.Rank = (i + 1).ToString("00");
                c.Pollutant = _pollutant;
                bool asAqi = AppSettings.Unit == DisplayUnit.Aqi;
                c.ValueDisplay = asAqi
                    ? Services.HawanamaService.Pm25ToAqi(c.Pm25).ToString("0")
                    : c.Pm25.ToString("0.0");
                c.Unit = asAqi ? "US AQI" : "µg/m³";
                double scaleMax = asAqi ? Math.Max(50, Services.HawanamaService.Pm25ToAqi(max)) : max;
                c.BarWidth = 20 + ((asAqi ? Services.HawanamaService.Pm25ToAqi(c.Pm25) : c.Pm25) / scaleMax) * 55;

                bool top5 = i < 5;
                c.Top5Vis = top5 ? Visibility.Visible : Visibility.Collapsed;
                c.Top5Bg = top5 ? GreenBg : Brushes.Transparent;
                c.Top5Fg = top5 ? GreenDark : Gray9;

                if (top5)
                {
                    c.RowBg = GreenRow;
                    c.RankBg = GreenBg;
                    c.RankFg = GreenDark;
                    c.BarColor = Green;
                }
                else
                {
                    c.RowBg = Brushes.Transparent;
                    c.RankBg = Brushes.Transparent;
                    c.RankFg = Gray6;
                    c.BarColor = Gray9;
                }

                // Smog-gun advisory: flag every city whose US AQI has reached the deployment threshold.
                bool deploy = Services.SmogGunAdvisor.ShouldDeploy(c.Pm25);
                c.SmogGunVis = deploy ? Visibility.Visible : Visibility.Collapsed;
                c.SmogGunBg = deploy ? RedBg : Brushes.Transparent;
                c.SmogGunFg = deploy ? RedFg : Gray9;
            }

            RankingList.ItemsSource = work;
            UpdateSmogGunBanner(work);

            bool showAqi = AppSettings.Unit == DisplayUnit.Aqi;
            string cardVal(double pm25) => showAqi
                ? Services.HawanamaService.Pm25ToAqi(pm25).ToString("0")
                : pm25.ToString("0.0");
            string cardUnit = showAqi ? "US AQI" : "µg/m³";
            TxtTotalCities.Text = work.Count.ToString();
            TxtRegionCount.Text = $"Across {work.Select(c => c.Region).Distinct().Count()} regions";
            // AVL tree (self-balancing BST) keyed by PM2.5: the rightmost node is the highest city,
            // the leftmost node is the lowest - correct for both sort directions.
            var byPm25 = new AvlTree<double, CityRank>();
            foreach (var city in work) byPm25.Insert(city.Pm25, city);
            CityRank highest = byPm25.TryGetMax(out var hi) ? hi : work[0];
            CityRank lowest = byPm25.TryGetMin(out var lo) ? lo : work[work.Count - 1];

            TxtHighestLabel.Text = "Highest " + _pollutant;
            TxtHighestVal.Text = cardVal(highest.Pm25);
            TxtHighestCity.Text = highest.City;
            TxtHighestUnit.Text = cardUnit;
            TxtLowestLabel.Text = "Lowest " + _pollutant;
            TxtLowestVal.Text = cardVal(lowest.Pm25);
            TxtLowestCity.Text = lowest.City;
            TxtLowestUnit.Text = cardUnit;

            // Ranking basis label: always say exactly what the list is ordered by.
            string basis = _staleFallback
                ? "Stale-only city averages · no fresh station data"
                : "Fresh-station city averages (≤2 h) · same basis as Dashboard";
            TxtShowing.Text = $"Showing 1–{work.Count} of {work.Count} cities · {basis} · {HawanamaService.SourceLabel.Trim()}";
            TxtOrder.Text = _descending ? "DESCENDING ORDER" : "ASCENDING ORDER";

            TxtAlgorithm.Text = _descending
                ? "  Sorted via Merge Sort Algorithm (O(n log n))"
                : "  Sorted via Quick Sort Algorithm (avg O(n log n))";
            TxtAlgoDetail.Text =
                "Merge Sort: O(n log n) · Quick Sort: average O(n log n). Rankings order cities by mean PM2.5 (µg/m³) of their fresh stations; US AQI is derived from that same mean.";
        }

        // ------------------------------------------------------------------
        // Smog-gun advisory banner. A city qualifies when its PM2.5 is above the Settings alert
        // limit (SmogGunAdvisor.RuleText); the three most urgent are pulled out with our max-heap
        // (HeapSelect.TopK), O(n log k).
        // ------------------------------------------------------------------
        private void UpdateSmogGunBanner(IEnumerable<CityRank> work)
        {
            const int show = 3;
            int flagged = Services.SmogGunAdvisor.CountFlagged(work, c => c.Pm25);
            var top = Services.SmogGunAdvisor.Shortlist(work, c => c.Pm25, show);

            if (flagged == 0)
            {
                SmogGunBanner.Background = ClearBg;
                SmogGunBanner.BorderBrush = ClearBorder;
                SmogGunBannerIcon.Fill = ClearFg;
                TxtSmogGun.Foreground = ClearFg;
                TxtSmogGun.Text =
                    $"SMOG GUN ADVISORY · No city is above the alert limit ({Services.SmogGunAdvisor.RuleText}) · all clear";
                return;
            }

            string list = string.Join("  ›  ", top.Select(c => $"{c.City} ({Services.SmogGunAdvisor.Aqi(c.Pm25)})"));

            SmogGunBanner.Background = RedBg;
            SmogGunBanner.BorderBrush = RedBorder;
            SmogGunBannerIcon.Fill = RedFg;
            TxtSmogGun.Foreground = RedFg;
            TxtSmogGun.Text =
                $"SMOG GUN ADVISORY · {flagged} {(flagged == 1 ? "city is" : "cities are")} above the alert limit ({Services.SmogGunAdvisor.RuleText}) · " +
                $"Priority deployment: {list} · shortlist picked with our max-heap TopK";
        }

        private void BtnSortDropdown_Click(object sender, MouseButtonEventArgs e)
        {
            SortPopup.Visibility = SortPopup.Visibility == Visibility.Visible
                ? Visibility.Collapsed : Visibility.Visible;
            PollutantPopup.Visibility = Visibility.Collapsed;
        }

        private void SortOption_HighLow(object sender, MouseButtonEventArgs e)
        {
            _descending = true;
            TxtSortValue.Text = "Value - High to Low";
            SortPopup.Visibility = Visibility.Collapsed;
            RefreshRanking();
        }

        private void SortOption_LowHigh(object sender, MouseButtonEventArgs e)
        {
            _descending = false;
            TxtSortValue.Text = "Value - Low to High";
            SortPopup.Visibility = Visibility.Collapsed;
            RefreshRanking();
        }

        private void BtnPollutantDropdown_Click(object sender, MouseButtonEventArgs e)
        {
            PollutantPopup.Visibility = PollutantPopup.Visibility == Visibility.Visible
                ? Visibility.Collapsed : Visibility.Visible;
            SortPopup.Visibility = Visibility.Collapsed;
        }

        private void PollutantOption_PM25(object sender, MouseButtonEventArgs e)
        {
            _pollutant = "PM2.5";
            TxtPollutantValue.Text = "PM2.5";
            OptPm25.Background = GreenBg;
            OptPm10.Background = Brushes.Transparent;
            PollutantPopup.Visibility = Visibility.Collapsed;
            RefreshRanking();
        }

        private void PollutantOption_PM10(object sender, MouseButtonEventArgs e)
        {
            DataNoticeText.Text = "PM10 is not published by the Hawanama open-data API (PM2.5 only). Ranking stays on PM2.5.";
            PollutantOption_PM25(sender, e);
        }

        private void NavDashboard_Click(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
                mw.ShowDashboard();
        }

        private void NavCompare_Click(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
                mw.ShowCompare();
        }

        private void NavSearch_Click(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
                mw.ShowSearch();
        }

        private void NavSettings_Click(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
                mw.ShowSettings();
        }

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

        private void BtnEndSession_Click(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
                mw.ShowLanding();
        }

        private void UpdateMaxIcon()
        {
            if (MaxPath == null || Window.GetWindow(this) is not Window win) return;
            var key = win.WindowState == WindowState.Maximized ? "Icon.WindowRestore" : "Icon.WindowMaximize";
            if (TryFindResource(key) is Geometry geo)
                MaxPath.Data = geo;
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is Window win)
                win.WindowState = WindowState.Minimized;
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is not Window win) return;
            win.WindowState = win.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
            UpdateMaxIcon();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw) mw.Close();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is not Window win) return;
            if (e.ClickCount == 2)
            {
                win.WindowState = win.WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
                UpdateMaxIcon();
            }
            else
            {
                win.DragMove();
            }
        }
    }
}
