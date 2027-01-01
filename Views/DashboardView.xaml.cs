using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SmogShield_Pakistan.DSA.Heaps;
using SmogShield_Pakistan.DSA.LinkedList;
using SmogShield_Pakistan.DSA.Sorting;
using SmogShield_Pakistan.Models;
using SmogShield_Pakistan.Services;

namespace SmogShield_Pakistan.Views
{

    public class CityReading
    {
        public string City { get; set; } = "";
        public int Aqi { get; set; }
        public double Pm25 { get; set; }
        public string Status { get; set; } = "";
        public bool AboveThreshold { get; set; }
        public string Station { get; set; } = "";
        public string State { get; set; } = "";      // LIVE / CACHED / STALE / OFFLINE / SAMPLE / NO DATA
        public DateTime ObservedAt { get; set; }
        public bool IsStale { get; set; }
        public double[] Sparkline { get; set; } = Array.Empty<double>();   // hourly PM2.5 city averages (µg/m³)
        public DateTime[] TrendTimes { get; set; } = Array.Empty<DateTime>();
    }

    public class ForecastLeadRow
    {
        public string Label { get; set; } = "";
        public string Value { get; set; } = "";
        public string Time { get; set; } = "";
    }

    public class DailyForecastRowUi
    {
        public string Day { get; set; } = "";
        public string Value { get; set; } = "";
        public string Basis { get; set; } = "";
    }

    public class StationRow
    {
        public string Rank { get; set; } = "";
        public string Station { get; set; } = "";
        public string City { get; set; } = "";
        public string Value { get; set; } = "";
        public string Flag { get; set; } = "";
        public Brush RowBg { get; set; } = Brushes.Transparent;
        public Brush RankBg { get; set; } = Brushes.Transparent;
        public Brush RankFg { get; set; } = Brushes.Black;
        public Brush FlagBg { get; set; } = Brushes.Transparent;
        public Brush FlagFg { get; set; } = Brushes.Black;
    }

    /// <summary>One row of the smog-gun deployment advisory (Dashboard).</summary>
    public class SmogGunRow
    {
        public string Priority { get; set; } = "";
        public string City { get; set; } = "";
        public string Category { get; set; } = "";
        public string AqiText { get; set; } = "";
    }

    public partial class DashboardView : UserControl
    {
        private static readonly string[] FixedCities = { "Lahore", "Karachi", "Islamabad" };
        private List<Reading> _readings = new();
        private IReadOnlyList<CityAirQualitySummary> _summaries = Array.Empty<CityAirQualitySummary>();   // every city in the snapshot
        private IReadOnlyList<CityAirQualitySummary> _ranked = Array.Empty<CityAirQualitySummary>();      // ranking pool: fresh cities (labelled fallback when none are fresh)
        private readonly Dictionary<string, CityReading> _byCity = new(StringComparer.OrdinalIgnoreCase);
        private readonly CityReading?[] _cards = new CityReading?[3];   // fixed Lahore / Karachi / Islamabad cards
        private List<CityReading> _topThree = new();              // most polluted cities (chart, latest list, forecast)
        private List<StationRow> _stations = new();
        private bool _offlineSnapshot;                            // values come from the saved database rows

        private static readonly Brush GreenBg = new SolidColorBrush(Color.FromRgb(0xDC, 0xFC, 0xE7));
        private static readonly Brush GreenRow = new SolidColorBrush(Color.FromRgb(0xF0, 0xFD, 0xF4));
        private static readonly Brush GreenDark = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F));
        private static readonly Brush RedBg = new SolidColorBrush(Color.FromRgb(0xFE, 0xF2, 0xF2));
        private static readonly Brush GrayBg = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
        private static readonly Brush RedFg = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));
        private static readonly Brush GrayFg = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
        private static readonly Brush Gray9 = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
        private static readonly Brush RedBorder = new SolidColorBrush(Color.FromRgb(0xFE, 0xCA, 0xCA));
        private static readonly Brush RedDark = new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));
        private static readonly Brush ClearBorder = new SolidColorBrush(Color.FromRgb(0xBB, 0xF7, 0xD0));

        public DashboardView()
        {
            InitializeComponent();
            Loaded += (_, _) => { ApplySession(); StartPatrol(); };
            Unloaded += (_, _) => StopPatrol();
            AppSettings.Changed += OnSettingsChanged;
            Services.WorldClock.Ticked += () => DateText.Text = Services.WorldClock.ShortText();
            DateText.Text = Services.WorldClock.ShortText();
            IsVisibleChanged += async (_, _) =>
            {
                if (!IsVisible) return;
                await LoadDataAsync();
            };
        }

        private void OnSettingsChanged()
        {
            ApplySession();
            LoadCityCards();
            BuildStations();
            LoadStations();
            LoadHeapCard();
            UpdateSmogGunCard();   // alert limit changed -> re-check the smog-gun advisory
            DrawSparklines();
            DrawMainChart();
            _ = LoadForecastCardAsync(_topThree.FirstOrDefault()?.City);
        }

        private void ApplySession()
        {
            try
            {
                VisitorNameText.Text = AppSettings.VisitorName;
                VisitorInitials.Text = AppSettings.Initials;
                VisitorRoleText.Text = AppSettings.RoleText;
                WelcomeText.Text = $"Welcome, {AppSettings.VisitorName.Split(' ')[0]}. Explore city conditions and the stations that need attention.";
                AlertLimitText.Text = $"PM2.5 alert: > {AppSettings.Threshold} µg/m³";
            }
            catch (Exception ex)
            {
                Services.AppLog.Warn("Dashboard: session banner could not be applied", ex);
            }
        }

        public void SetVisitorName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            AppSettings.VisitorName = name.Trim();
            ApplySession();
        }

        private async void DashboardView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDataAsync();
        }

        private async System.Threading.Tasks.Task LoadDataAsync()
        {
            try
            {
                ApplySession();
                UpdateSourceBadge();

                _readings = await HawanamaService.GetReadingsAsync();

                // Provider down and no cache: fall back to the last readings saved in the database.
                _offlineSnapshot = false;
                if (_readings.Count == 0)
                {
                    _readings = await System.Threading.Tasks.Task.Run(() => DatabaseHelper.GetOfflineReadings());
                    _offlineSnapshot = _readings.Count > 0;
                }

                BuildCities();
                BuildStations();
                LoadCityCards();
                LoadStations();
                LoadHeapCard();
                await LoadCityTrendsAsync();
                DrawSparklines();
                DrawMainChart();
                UpdateSourceBadge();
                UpdateFreshnessLine();

                if (!_offlineSnapshot)
                {
                    var snapshot = _readings;
                    _ = System.Threading.Tasks.Task.Run(() => DatabaseHelper.SaveReadings(snapshot));
                    _ = System.Threading.Tasks.Task.Run(() => DatabaseHelper.ClearOldReadings(30));
                }
                _ = LoadForecastCardAsync(_topThree.FirstOrDefault()?.City);
            }
            catch (Exception ex)
            {
                Services.AppLog.Warn("Dashboard: readings could not be loaded", ex);
                DataFreshnessText.Text = "Could not load readings · see " + Services.AppLog.LogFile;
            }
        }

        private void UpdateSourceBadge()
        {
            SourceBadgeText.Text = HawanamaService.IsSyncing
                ? "  SYNCING LIVE DATA…"
                : _offlineSnapshot
                    ? "  OFFLINE · SAVED DATA"
                    : HawanamaService.SourceLabel;
            bool live = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live && !_offlineSnapshot;
            SourceBadgeText.Foreground = live
                ? new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F))
                : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
            TxtChartSub.Text = live
                ? $"{AppSettings.UnitLabel} · hourly city averages · top 3 by fresh PM2.5 · synced {HawanamaService.LastFetchPktText}"
                : $"{AppSettings.UnitLabel} · no fresh measured data";
        }

        private void UpdateFreshnessLine()
        {
            if (_readings.Count == 0)
            {
                DataFreshnessText.Text =
                    "No readings available · Hawanama unreachable and no saved readings in the database";
                return;
            }

            string prefix = _offlineSnapshot
                ? "Offline · last saved readings from the database"
                : HawanamaService.SourceKind switch
                {
                    HawanamaService.DataSourceKind.Live => "Live Hawanama",
                    HawanamaService.DataSourceKind.Cached => "Cached Hawanama (last good fetch)",
                    _ => "Hawanama unavailable"
                };

            var latest = HawanamaService.LatestMeasurementUtc;
            string latestText = latest is null
                ? "no measurement"
                : $"{HawanamaService.ToPkt(latest.Value):dd MMM HH:mm} PKT";

            DataFreshnessText.Text =
                $"{prefix} · {HawanamaService.MeasuredStationCount} stations in " +
                $"{HawanamaService.MeasuredCityCount} cities · " +
                $"{HawanamaService.FreshStationCount} fresh (≤2 h) · " +
                $"{HawanamaService.StaleStationCount} stale · latest {latestText}";
        }

        private void BuildCities()
        {
            _summaries = CitySummaryBuilder.Build(_readings);

            // Ranking pool = fresh city summaries. Only when nothing is fresh (for example the
            // offline database fallback) are stale-only cities used, and the UI labels that state.
            _ranked = _summaries.Where(s => s.HasFreshData).ToList();
            if (_ranked.Count == 0) _ranked = _summaries.ToList();

            bool live = HawanamaService.IsLive;
            _byCity.Clear();
            foreach (var summary in _summaries)
                _byCity[summary.City] = ToCityReading(summary, live);

            for (int i = 0; i < FixedCities.Length; i++)
                _cards[i] = _byCity.TryGetValue(FixedCities[i], out var card) ? card : null;

            // Heap (priority queue): 3 most polluted cities in O(n log 3) - no full sort needed.
            _topThree = HeapSelect.TopK(_ranked, 3, s => s.Pm25)
                .Select(s => _byCity.TryGetValue(s.City, out var top) ? top : null)
                .Where(top => top is not null)
                .Select(top => top!)
                .ToList();

            UpdateSmogGunCard();
        }

        // ------------------------------------------------------------------
        // Smog-gun deployment advisory. A city qualifies when its PM2.5 is above the Settings
        // alert limit (SmogGunAdvisor.RuleText == AppSettings.Threshold) - the very same rule the
        // Dashboard, station and city flags use, so the two can never disagree. The deployment
        // shortlist is the top-5 of those cities picked with our max-heap (HeapSelect.TopK) in
        // O(n log k) - no full sort needed.
        // ------------------------------------------------------------------
        private void UpdateSmogGunCard()
        {
            SmogGunThreshold.Text = $"{SmogGunAdvisor.RuleText} (≈ AQI {SmogGunAdvisor.LimitAqi})";

            int flagged = SmogGunAdvisor.CountFlagged(_ranked, s => s.Pm25);
            var top = SmogGunAdvisor.Shortlist(_ranked, s => s.Pm25);

            if (flagged == 0)
            {
                SmogGunCard.Background = GreenRow;
                SmogGunCard.BorderBrush = ClearBorder;
                SmogGunIcon.Fill = GreenDark;
                SmogGunTitle.Foreground = GreenDark;
                SmogGunSummary.Foreground = GreenDark;
                SmogGunSummary.Text =
                    $"All clear — no city is above {SmogGunAdvisor.RuleText}. Keep monitoring.";
                SmogGunList.ItemsSource = Array.Empty<SmogGunRow>();
                SmogGunFooter.Foreground = GreenDark;
                SmogGunFooter.Text =
                    $"Advisory rule: {SmogGunAdvisor.RuleText} (same as the Settings alert limit) · shortlist built with our max-heap (HeapSelect.TopK, O(n log k))";
                return;
            }

            var rows = new List<SmogGunRow>(top.Count);
            for (int i = 0; i < top.Count; i++)
            {
                var s = top[i];
                rows.Add(new SmogGunRow
                {
                    Priority = (i + 1).ToString("0"),
                    City = s.City,
                    Category = HawanamaService.AqiCategory(s.Aqi),
                    AqiText = s.Aqi.ToString("0") + " AQI"
                });
            }

            SmogGunCard.Background = RedBg;
            SmogGunCard.BorderBrush = RedBorder;
            SmogGunIcon.Fill = RedDark;
            SmogGunTitle.Foreground = RedDark;
            SmogGunSummary.Foreground = RedDark;
            SmogGunSummary.Text = flagged == 1
                ? $"1 city is above {SmogGunAdvisor.RuleText} — deploy a smog gun to it first."
                : $"{flagged} cities are above {SmogGunAdvisor.RuleText} — deploy to the most polluted first.";
            SmogGunList.ItemsSource = rows;
            SmogGunFooter.Foreground = RedDark;
            SmogGunFooter.Text =
                $"Ranked by US AQI · {top.Count} of {flagged} shortlisted with our max-heap (HeapSelect.TopK, O(n log k)) · alert limit {SmogGunAdvisor.RuleText}";
        }

        private static CityReading ToCityReading(CityAirQualitySummary s, bool live) => new()
        {
            City = s.City,
            Pm25 = s.Pm25,
            Aqi = s.Aqi,
            Status = HawanamaService.AqiCategory(s.Aqi),
            AboveThreshold = s.Pm25 > AppSettings.Threshold,
            Station = s.StationLabel,
            State = CitySummaryBuilder.StateLabel(s, live),
            ObservedAt = s.NewestObservedAt ?? default,
            IsStale = !s.HasFreshData
        };

        private async System.Threading.Tasks.Task LoadCityTrendsAsync()
        {
            // Trends feed the three fixed cards and the top-three chart, so both show the
            // same hourly series for a city.
            var wanted = new List<CityReading>();
            wanted.AddRange(_cards.Where(c => c is not null)!);
            wanted.AddRange(_topThree);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var city in wanted)
            {
                if (string.IsNullOrWhiteSpace(city.City) || !seen.Add(city.City)) continue;

                var series = await HawanamaService.GetHourlyTrendAsync(city.City);
                if (series is { Length: >= 2 })
                    city.Sparkline = series;

                var times = await HawanamaService.GetHourlyTrendTimesAsync(city.City);
                if (times is { Length: >= 2 })
                    city.TrendTimes = times;
            }
        }

        private void BuildStations()
        {
            bool ug = AppSettings.Unit == DisplayUnit.UgM3;
            var fresh = _readings
                .Where(r => r.IsFresh)
                .ToList();
            BubbleSort.Sort(fresh, r => r.Pm25, descending: true);

            var ranked = new SinglyLinkedList<StationRow>();
            foreach (Reading r in fresh)
            {
                if (ranked.Count >= 5) break;
                ranked.Add(new StationRow
                {
                    Rank = (ranked.Count + 1).ToString("00"),
                    Station = r.Station,
                    City = $"{r.City} · {r.ObservedAtPkt:HH:mm} PKT",
                    Value = ug ? r.Pm25.ToString("0.0") : HawanamaService.Pm25ToAqi(r.Pm25).ToString("0"),
                    Flag = r.Pm25 > AppSettings.Threshold ? $"ABOVE {AppSettings.Threshold}" : "Within threshold"
                });
            }
            var rows = ranked.ToList();

            TxtStationsValueHeader.Text = ug ? "PM2.5 (µg/m³)" : "US AQI (index)";
            TxtLatestTitle.Text = ug ? "TOP 3 · PM2.5 µg/m³" : "TOP 3 · US AQI";

            for (int i = 0; i < rows.Count; i++)
            {
                bool above = rows[i].Flag.StartsWith("ABOVE");
                bool top = i == 0;
                rows[i].RowBg = top ? GreenRow : Brushes.Transparent;
                rows[i].RankBg = top ? GreenBg : Brushes.Transparent;
                rows[i].RankFg = top ? GreenDark : GrayFg;
                rows[i].FlagBg = above ? RedBg : Brushes.Transparent;
                rows[i].FlagFg = above ? RedFg : Gray9;
            }

            _stations = rows;
        }

        public void LoadCityCards()
        {
            // The three cards are fixed cities: each one always shows its own city, looked up
            // in the shared summary (never a dynamically ranked city in a "Lahore" card).
            SetCityCard(_cards[0], FixedCities[0], TxtCity1, TxtLahoreAqi, TxtLahoreStatus,
                LahoreUnit, LahoreBadge, LahoreBadgeText, TxtCity1Meta);
            SetCityCard(_cards[1], FixedCities[1], TxtCity2, TxtKarachiAqi, TxtKarachiStatus,
                KarachiUnit, KarachiBadge, KarachiBadgeText, TxtCity2Meta);
            SetCityCard(_cards[2], FixedCities[2], TxtCity3, TxtIslamabadAqi, TxtIslamabadStatus,
                IslamabadUnit, IslamabadBadge, IslamabadBadgeText, TxtCity3Meta);

            // The "latest" list beside the chart follows the top-three ranking, so its city
            // names are written from the data instead of being fixed in XAML.
            SetLatestCity(TxtLatestName1, TxtLatestLahore, _topThree.ElementAtOrDefault(0));
            SetLatestCity(TxtLatestName2, TxtLatestKarachi, _topThree.ElementAtOrDefault(1));
            SetLatestCity(TxtLatestName3, TxtLatestIslamabad, _topThree.ElementAtOrDefault(2));
        }

        private static void SetLatestCity(TextBlock name, TextBlock value, CityReading? c)
        {
            if (c is null)
            {
                name.Text = "  No fresh city";
                value.Text = "—";
                return;
            }

            name.Text = "  " + c.City;
            value.Text = AppSettings.Str(c.Pm25, c.Aqi);
        }

        private static void SetCityCard(CityReading? c, string cityName, TextBlock name, TextBlock big, TextBlock status,
            TextBlock unitLabel, Border badge, TextBlock badgeText, TextBlock meta)
        {
            if (c is null)
            {
                name.Text = "  " + cityName;
                big.Text = "—";
                unitLabel.Text = "";
                status.Text = "No reading for this city";
                meta.Text = "Not fabricated · waiting for a station report";
                badge.Background = GrayBg;
                badgeText.Text = "NO DATA";
                badgeText.Foreground = GrayFg;
                return;
            }

            name.Text = "  " + c.City;
            bool ug = AppSettings.Unit == DisplayUnit.UgM3;
            big.Text = ug ? c.Pm25.ToString("0.0") : c.Aqi.ToString();
            unitLabel.Text = ug ? "  µg/m³" : "  US AQI";
            status.Text = ug ? HawanamaService.PmCategory(c.Pm25) : c.Status;

            string observed = c.ObservedAt == default
                ? "no observation"
                : $"{HawanamaService.ToPkt(c.ObservedAt):HH:mm} PKT";
            meta.Text = $"{c.Station} · {observed} · {c.State}";

            bool above = c.Pm25 > AppSettings.Threshold;
            badge.Background = above ? RedBg : GrayBg;
            badgeText.Text = above ? "ABOVE THRESHOLD" : "BELOW THRESHOLD";
            badgeText.Foreground = above ? RedFg : GrayFg;
        }

        public void LoadStations()
        {
            StationsList.ItemsSource = _stations;
        }

        // ------------------------------------------------------------------
        // Heap card: every city average goes into our BinaryHeap (max-heap on PM2.5).
        // The root lives in one green box at the top (Peek, O(1)); the next two heap
        // levels are drawn as a small tree with connector lines (indices 1-2, then 3-6).
        // "Pop" dequeues the root (O(log n)) and the next most polluted city rises up.
        // ------------------------------------------------------------------
        private BinaryHeap<CityAirQualitySummary>? _heapCard;
        private CityAirQualitySummary[]? _heapArray;   // snapshot the tree is drawn from
        private readonly List<string> _popped = new();

        private void LoadHeapCard()
        {
            if (HeapTree is null || TxtHeapRootCity is null) return;

            _popped.Clear();
            if (_ranked.Count == 0)
            {
                _heapCard = null;
                _heapArray = null;
                TxtHeapSub.Text = "No city readings to put in the heap.";
                TxtHeapRootTag.Text = "[0] ROOT";
                TxtHeapRootCity.Text = "No data";
                TxtHeapRootValue.Text = "";
                TxtHeapRootNote.Text = "the heap fills up when city readings arrive";
                TxtHeapPopped.Text = "";
                TxtHeapPopped.Visibility = Visibility.Collapsed;
                HeapTree.Children.Clear();
                TxtHeapTreeLabel.Text = "HEAP TREE · ROOT + LEVELS 1–2";
                return;
            }

            // Reversed comparison => the root is the HIGHEST PM2.5.
            _heapCard = new BinaryHeap<CityAirQualitySummary>((a, b) => b.Pm25.CompareTo(a.Pm25));
            foreach (var city in _ranked) _heapCard.Push(city);

            TxtHeapSub.Text = $"{_heapCard.Count} city averages pushed into a max-heap. " +
                              "Root [0] is always the most polluted city — Press Pop to extract it, O(log n).";
            RenderHeapCard();
        }

        private void RenderHeapCard()
        {
            if (_heapCard is null) return;

            if (_heapCard.IsEmpty)
            {
                TxtHeapRootTag.Text = "EMPTY";
                TxtHeapRootCity.Text = "Heap is empty";
                TxtHeapRootValue.Text = "";
                TxtHeapRootNote.Text = "every city has been popped";
                TxtHeapPopped.Text = _popped.Count == 0 ? "" : "Popped: " + string.Join(" → ", _popped);
                TxtHeapPopped.Visibility = TxtHeapPopped.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                _heapArray = null;
                HeapTree.Children.Clear();
                return;
            }

            var root = _heapCard.Peek()!;
            TxtHeapRootTag.Text = "[0] ROOT";
            TxtHeapRootCity.Text = root.City;
            TxtHeapRootValue.Text = AppSettings.Str(root.Pm25, root.Aqi);
            TxtHeapRootNote.Text = "max-heap top · most polluted city · Peek O(1)";
            TxtHeapPopped.Text = _popped.Count == 0 ? "" : "Popped: " + string.Join(" → ", _popped);
            TxtHeapPopped.Visibility = TxtHeapPopped.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

            // The heap drawn as a tree: root in the green box above, levels 1-2 below it.
            // Anything deeper than index 6 is counted in the label instead of drawn.
            _heapArray = _heapCard.ToArray();
            int hidden = _heapArray.Length - Math.Min(7, _heapArray.Length);
            TxtHeapTreeLabel.Text = hidden > 0
                ? $"HEAP TREE · ROOT + LEVELS 1–2 · +{hidden} NODES IN DEEPER LEVELS"
                : "HEAP TREE · ROOT + LEVELS 1–2";
            RenderHeapTree();
        }

        private void HeapPop_Click(object sender, MouseButtonEventArgs e)
        {
            if (_heapCard is null || _heapCard.IsEmpty) return;
            _popped.Add(_heapCard.Pop()!.City);
            RenderHeapCard();
        }

        // ------------------------------------------------------------------
        // Heap tree: levels 1 and 2 (indices 1-2, then 3-6) drawn under the green
        // root box with connector lines, DSA-Lab style. Every level is spread evenly
        // across the card so parents sit over their children and the array's
        // parent(i) = (i-1)/2 shape stays visible. Deeper nodes are only counted.
        // ------------------------------------------------------------------
        private void RenderHeapTree()
        {
            if (HeapTree is null) return;
            HeapTree.Children.Clear();

            if (_heapArray is null || _heapArray.Length <= 1)
            {
                HeapTree.Height = 0;
                return;
            }

            int n = _heapArray.Length;
            double w = HeapTree.ActualWidth;
            if (w < 80) w = 360;                           // before the first layout pass

            const double nodeH = 40, topPad = 4, rowGap = 16;
            double y1 = topPad;
            double y2 = y1 + nodeH + rowGap;

            int l1 = Math.Min(2, n - 1);                       // level 1: indices 1..l1
            int l2 = Math.Max(0, Math.Min(6, n - 1) - 2);      // level 2: indices 3..2+l2
            bool hasL2 = l2 > 0;

            double slot1 = w / l1;
            double slot2 = hasL2 ? w / l2 : w;
            double nodeW = Math.Min(86, Math.Min(slot1, slot2) - 6);

            double X1(int i) => (i - 1 + 0.5) * slot1;
            double X2(int i) => (i - 3 + 0.5) * slot2;

            // Edges first, so the node boxes draw over the line ends.
            for (int i = 1; i <= l1; i++)
                AddHeapEdge(w / 2, 0, X1(i), y1);

            if (hasL2)
            {
                for (int i = 1; i <= l1; i++)
                {
                    int left = 2 * i + 1, right = left + 1;
                    if (left >= 3 && left <= 2 + l2) AddHeapEdge(X1(i), y1 + nodeH, X2(left), y2);
                    if (right >= 3 && right <= 2 + l2) AddHeapEdge(X1(i), y1 + nodeH, X2(right), y2);
                }
            }

            for (int i = 1; i <= l1; i++)
                PlaceHeapNode(MakeHeapNode(i, _heapArray[i], nodeW), X1(i), y1);

            if (hasL2)
                for (int i = 3; i <= 2 + l2; i++)
                    PlaceHeapNode(MakeHeapNode(i, _heapArray[i], nodeW), X2(i), y2);

            HeapTree.Height = (hasL2 ? y2 + nodeH : y1 + nodeH) + 4;
        }

        private void HeapTree_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Card width changed (window resize): re-spread the tree over the new width.
            if (_heapArray is not null) RenderHeapTree();
        }

        private void AddHeapEdge(double x1, double y1, double x2, double y2)
        {
            HeapTree.Children.Add(new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = new SolidColorBrush(Color.FromRgb(0xD1, 0xD5, 0xDB)),
                StrokeThickness = 1
            });
        }

        private void PlaceHeapNode(Border node, double centerX, double top)
        {
            Canvas.SetLeft(node, centerX - node.Width / 2);
            Canvas.SetTop(node, top);
            HeapTree.Children.Add(node);
        }

        private Border MakeHeapNode(int index, CityAirQualitySummary city, double nodeW)
        {
            int parent = (index - 1) / 2;
            int left = 2 * index + 1, right = left + 1;

            var name = new TextBlock
            {
                Text = city.City,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("MainText"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = Math.Max(40, nodeW - 14)
            };

            var meta = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            meta.Children.Add(new TextBlock
            {
                Text = $"[{index}] ",
                FontSize = 9,
                Foreground = Gray9
            });
            meta.Children.Add(new TextBlock
            {
                Text = AppSettings.Str(city.Pm25, city.Aqi),
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("MainText")
            });

            var stack = new StackPanel();
            stack.Children.Add(name);
            stack.Children.Add(meta);

            return new Border
            {
                Width = nodeW,
                Height = 40,
                Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                CornerRadius = new CornerRadius(8),
                Child = stack,
                ToolTip = $"[{index}] {city.City} · parent [{parent}]" +
                          (left < _heapArray!.Length ? $" · children [{left}]" : "") +
                          (right < _heapArray.Length ? $" [{right}]" : "")
            };
        }

        // ------------------------------------------------------------------
        // Smog-gun patrol animation. The EPA mist truck drives right-to-left along
        // the road strip in the advisory card (its cab faces left, so this is
        // forward motion - cannon mist trailing behind). Every x-position of the
        // drive lives in a circular linked list: each DispatcherTimer tick calls
        // Advance(), and after the last node the cursor wraps back to the first
        // one (O(1) per frame), so the truck re-enters from the right and loops
        // forever.
        // ------------------------------------------------------------------
        private CircularLinkedList<double>? _patrolPath;
        private DispatcherTimer? _patrolTimer;
        private Image? _patrolTruck;

        private void SmogGunRoadCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => BuildPatrolRoad();

        private void BuildPatrolRoad()
        {
            var canvas = SmogGunRoadCanvas;
            if (canvas is null) return;

            double w = canvas.ActualWidth, h = canvas.ActualHeight;
            if (w < 60 || h < 40) return;

            canvas.Children.Clear();

            // Asphalt strip along the bottom with a dashed centre line.
            const double roadH = 16;
            var road = new Rectangle
            {
                Width = w,
                Height = roadH,
                Fill = new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37))
            };
            canvas.Children.Add(road);
            Canvas.SetTop(road, h - roadH);
            canvas.Children.Add(new Line
            {
                X1 = 8,
                Y1 = h - roadH / 2,
                X2 = w - 8,
                Y2 = h - roadH / 2,
                Stroke = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 12, 9 }
            });

            // White mist blur hugging the road (drawn behind the truck).
            var mist = new Rectangle { Width = w, Height = 40 };
            Canvas.SetTop(mist, h - roadH - 40);
            var mistFill = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            mistFill.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0));
            mistFill.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF), 1));
            mist.Fill = mistFill;
            canvas.Children.Add(mist);

            // The truck: cab faces left and the cannon sprays right, so it drives rightwards.
            _patrolTruck = new Image
            {
                Source = new System.Windows.Media.Imaging.BitmapImage(
                    new Uri("pack://application:,,,/Assets/Images/Green EPA Anti-Smog Mist Truck.png")),
                Height = 64,
                Stretch = Stretch.Uniform
            };
            canvas.Children.Add(_patrolTruck);
            Canvas.SetTop(_patrolTruck, h - roadH - 60);

            BuildPatrolPath(w);
            Canvas.SetLeft(_patrolTruck, _patrolPath?.Current ?? -70);
        }

        private void BuildPatrolPath(double roadWidth)
        {
            // Circular linked list of x-positions, ordered right -> left: the truck's
            // cab faces left, so it drives forward (cab leading) and the cannon mist
            // trails behind it. Walking off the left edge wraps straight back to the
            // first node (off-screen right).
            _patrolPath = new CircularLinkedList<double>();
            for (double x = roadWidth + 10; x >= -70; x -= 6)
                _patrolPath.Add(x);
        }

        private void StartPatrol()
        {
            if (_patrolTimer != null) return;

            _patrolTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
            _patrolTimer.Tick += (_, _) =>
            {
                var path = _patrolPath;
                var truck = _patrolTruck;
                if (path is null || truck is null) return;
                Canvas.SetLeft(truck, path.Advance());
            };
            _patrolTimer.Start();
        }

        private void StopPatrol()
        {
            _patrolTimer?.Stop();
            _patrolTimer = null;
        }

        private void DrawSparklines()
        {
            // One sparkline per fixed card, so the mini chart belongs to the city named above it.
            DrawSparkline(SparkLahore, _cards[0]?.Sparkline ?? Array.Empty<double>());
            DrawSparkline(SparkKarachi, _cards[1]?.Sparkline ?? Array.Empty<double>());
            DrawSparkline(SparkIslamabad, _cards[2]?.Sparkline ?? Array.Empty<double>());
        }

        private static void DrawSparkline(Canvas canvas, double[] values)
        {
            if (values == null || values.Length < 2) return;
            canvas.Children.Clear();

            double min = double.MaxValue, max = double.MinValue;
            foreach (var v in values) { if (v < min) min = v; if (v > max) max = v; }
            double range = max - min; if (range < 1) range = 1;

            double w = canvas.Width, h = canvas.Height;
            var pts = new PointCollection();
            for (int i = 0; i < values.Length; i++)
            {
                double x = i * (w / (values.Length - 1));
                double y = h - 2 - ((values[i] - min) / range) * (h - 4);
                pts.Add(new Point(x, y));
            }

            canvas.Children.Add(new Polyline
            {
                Points = pts,
                Stroke = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)),
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
        }

        public void DrawMainChart()
        {
            MainChart.Children.Clear();
            ChartLegend.Children.Clear();

            const double size = 220;
            const double center = size / 2;
            const double scaleMax = 300;
            double[] radii = { 58, 78, 98 };
            const double thickness = 14;

            var palette = new[]
            {
                Color.FromRgb(0x16, 0xA3, 0x4A),
                Color.FromRgb(0x4B, 0x55, 0x63),
                Color.FromRgb(0x9C, 0xA3, 0xAF)
            };
            var track = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));

            var cities = _topThree;
            double sum = 0;
            int counted = 0;
            DateTime? windowEnd = null;

            for (int i = 0; i < cities.Count; i++)
            {
                var color = new SolidColorBrush(palette[i % palette.Length]);
                DrawTrackRing(center, radii[i], thickness, track);

                var values = cities[i].Sparkline;
                if (values.Length == 0)
                {
                    AddLegendRow(cities[i].City, null, color);
                    continue;
                }

                double avg = values.Average();
                sum += avg;
                counted++;

                double fraction = Math.Clamp(avg / scaleMax, 0, 1);
                DrawRingArc(center, radii[i], thickness, color, fraction);

                if (cities[i].TrendTimes.Length > 0)
                {
                    DateTime latest = cities[i].TrendTimes.Max();
                    if (windowEnd is null || latest > windowEnd) windowEnd = latest;
                }

                AddLegendRow(cities[i].City, avg, color);
            }

            TxtDonutValue.Text = counted > 0 ? Math.Round(sum / counted).ToString("0") : "—";
            TxtDonutLabel.Text = counted > 0 ? "AVG US AQI" : "NO DATA";
            TxtChartWindow.Text = counted > 0
                ? "Averages over the measured hourly window · ends " +
                  (windowEnd is null
                      ? "—"
                      : $"{HawanamaService.ToPkt(windowEnd.Value):dd MMM HH:mm} PKT")
                : "No measured hourly data available right now";
        }

        private void DrawTrackRing(double center, double radius, double thickness, Brush stroke)
        {
            var ring = new Ellipse
            {
                Width = 2 * radius,
                Height = 2 * radius,
                Stroke = stroke,
                StrokeThickness = thickness
            };
            Canvas.SetLeft(ring, center - radius);
            Canvas.SetTop(ring, center - radius);
            MainChart.Children.Add(ring);
        }

        private void DrawRingArc(double center, double radius, double thickness, Brush stroke, double fraction)
        {
            if (fraction <= 0) return;

            double startAngle = -Math.PI / 2;
            double endAngle = startAngle + 2 * Math.PI * fraction;
            var start = new Point(center + radius * Math.Cos(startAngle), center + radius * Math.Sin(startAngle));
            var end = new Point(center + radius * Math.Cos(endAngle), center + radius * Math.Sin(endAngle));

            Geometry geometry;
            if (fraction >= 0.9999)
            {
                geometry = new EllipseGeometry
                {
                    Center = new Point(center, center),
                    RadiusX = radius,
                    RadiusY = radius
                };
            }
            else
            {
                var figure = new PathFigure { StartPoint = start };
                figure.Segments.Add(new ArcSegment
                {
                    Point = end,
                    Size = new Size(radius, radius),
                    IsLargeArc = fraction > 0.5,
                    SweepDirection = SweepDirection.Clockwise
                });
                geometry = new PathGeometry { Figures = { figure } };
            }

            MainChart.Children.Add(new Path
            {
                Data = geometry,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
        }

        private void AddLegendRow(string city, double? avg, Brush chip)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chipBorder = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(3),
                Background = chip,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(chipBorder, 0);

            var name = new TextBlock
            {
                Text = city,
                FontSize = 12,
                Foreground = (Brush)FindResource("MainText"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(name, 1);

            var value = new TextBlock
            {
                Text = avg is null ? "no data" : Math.Round(avg.Value).ToString("0"),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("MainText"),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetColumn(value, 2);

            row.Children.Add(chipBorder);
            row.Children.Add(name);
            row.Children.Add(value);
            ChartLegend.Children.Add(row);
        }

        private async System.Threading.Tasks.Task LoadForecastCardAsync(string? city)
        {
            var green = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
            var amber = new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));

            if (string.IsNullOrWhiteSpace(city))
            {
                TxtMeasuredCardCity.Text = "Measured";
                TxtMeasuredPm.Text = "—";
                TxtMeasuredAqi.Text = "No fresh measured city";
                TxtMeasuredStation.Text = "";
                TxtMeasuredTime.Text = "";
                TxtMeasuredFreshness.Text = "NO DATA";
                TxtMeasuredFreshness.Foreground = amber;
                TxtEstimatePm.Text = "—";
                TxtEstimateDate.Text = "No estimate";
                TxtEstimateModel.Text = "";
                TxtForecastInit.Text = "No forecast";
                ForecastLeadList.ItemsSource = Array.Empty<ForecastLeadRow>();
                DailyForecastList.ItemsSource = Array.Empty<DailyForecastRowUi>();
                return;
            }

            TxtMeasuredCardCity.Text = city;

            HawanamaService.ForecastSnapshot snapshot;
            try
            {
                snapshot = await HawanamaService.GetForecastSnapshotAsync(city);
            }
            catch (Exception ex)
            {
                Services.AppLog.Warn($"Dashboard: forecast snapshot for {city} failed", ex);
                TxtMeasuredAqi.Text = "Forecast/estimate request failed · see " + Services.AppLog.LogFile;
                return;
            }

            var measured = snapshot.Measured;
            if (measured is null)
            {
                TxtMeasuredPm.Text = "—";
                TxtMeasuredAqi.Text = "No measured station for this city";
                TxtMeasuredStation.Text = "Nothing measured in the last 24 h";
                TxtMeasuredTime.Text = "";
                TxtMeasuredFreshness.Text = "NO DATA";
                TxtMeasuredFreshness.Foreground = amber;
            }
            else
            {
                TxtMeasuredPm.Text = $"{measured.Pm25:0.0} µg/m³";
                TxtMeasuredAqi.Text = $"{measured.Aqi:0} US AQI · {measured.AqiCategory}";
                TxtMeasuredStation.Text = measured.Station;
                TxtMeasuredTime.Text = $"{measured.ObservedAtPkt:dd MMM HH:mm} PKT · {measured.ObservedAgeText}";
                TxtMeasuredFreshness.Text = measured.IsStale ? "STALE" : "FRESH";
                TxtMeasuredFreshness.Foreground = measured.IsStale ? amber : green;
            }

            var estimate = snapshot.Estimate;
            if (estimate is null)
            {
                TxtEstimatePm.Text = "—";
                TxtEstimateDate.Text = snapshot.EstimateStatus;
                TxtEstimateModel.Text = "Daily estimate, not a measurement";
            }
            else
            {
                TxtEstimatePm.Text = $"{estimate.Pm25:0.0} µg/m³";
                TxtEstimateDate.Text = $"{estimate.Date:dd MMM yyyy} · {estimate.Lat:0.00}, {estimate.Lon:0.00}";
                TxtEstimateModel.Text = $"{estimate.Model}" +
                                        (estimate.Provisional ? " · provisional" : " · final");
            }

            TxtForecastInit.Text = snapshot.HourlyInitUtc is null
                ? snapshot.HourlyStatus
                : $"init {HawanamaService.ToPkt(snapshot.HourlyInitUtc.Value):dd MMM HH:mm} PKT";

            ForecastLeadList.ItemsSource = snapshot.Hourly
                .Select(h => new ForecastLeadRow
                {
                    Label = $"+{h.LeadHours} h",
                    Value = $"{h.Pm25:0} µg/m³",
                    Time = HawanamaService.ToPkt(h.ValidTimeUtc).ToString("dd MMM HH:mm")
                })
                .ToList();

            DailyForecastList.ItemsSource = snapshot.Daily
                .Select(d => new DailyForecastRowUi
                {
                    Day = HawanamaService.ToPkt(d.TargetDate).ToString("ddd dd MMM"),
                    Value = $"{d.Pm25:0} µg/m³",
                    Basis = $"{d.Basis} · {d.Stations} stn"
                })
                .ToList();

            TxtHourlyStatus.Text = snapshot.HourlyStatus == "available"
                ? $"model forecast · {snapshot.Hourly.Count} lead times"
                : snapshot.HourlyStatus;
            TxtDailyStatus.Text = snapshot.DailyStatus == "available"
                ? $"model forecast · {snapshot.Daily.Count} days"
                : snapshot.DailyStatus;
        }

        private void NavRanking_Click(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
                mw.ShowRanking();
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
