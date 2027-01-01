using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SmogShield_Pakistan.DSA.Sorting;
using SmogShield_Pakistan.Services;

namespace SmogShield_Pakistan.Views
{
    public partial class CompareView : UserControl
    {

        private sealed class CompareCity
        {
            public string Key = "";
            public string Name = "";
            public string Region = "";
            public double Pm25;
            public int Aqi;
            public string AqiLabel = "";
            public DateTime ObservedAt;
            public double[] Trend = Array.Empty<double>();
            public DateTime[] Times = Array.Empty<DateTime>();
        }

        private readonly List<CompareCity> _cityList = new();
        private CompareCity? _cityA;
        private CompareCity? _cityB;
        private bool _loading;

        public CompareView()
        {
            InitializeComponent();
            BuildCityPopup(CityAPanel, CityAItem_Click);
            BuildCityPopup(CityBPanel, CityBItem_Click);
            AppSettings.Changed += OnSettingsChanged;
            Services.WorldClock.Ticked += () => DateText.Text = Services.WorldClock.LongText();
            DateText.Text = Services.WorldClock.LongText();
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
            RefreshCompare();
        }

        private MainWindow? Mw => Window.GetWindow(this) as MainWindow;

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (Window.GetWindow(this) is not MainWindow mw) return;
            if (e.ClickCount == 2)
            {
                mw.WindowState = mw.WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
            }
            else
            {
                try { mw.DragMove(); } catch { }
            }
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw) mw.WindowState = WindowState.Minimized;
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow mw)
            {
                mw.WindowState = mw.WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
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

        private void NavDashboard_Click(object sender, MouseButtonEventArgs e)
        {
            Mw?.ShowDashboard();
        }

        private void NavRanking_Click(object sender, MouseButtonEventArgs e)
        {
            Mw?.ShowRanking();
        }

        private void NavSearch_Click(object sender, MouseButtonEventArgs e)
        {
            Mw?.ShowSearch();
        }

        private void NavSettings_Click(object sender, MouseButtonEventArgs e)
        {
            Mw?.ShowSettings();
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
            Mw?.ShowLanding();
        }

        private async void CompareView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDataAsync();
        }

        private async System.Threading.Tasks.Task LoadDataAsync()
        {
            ApplySession();
            if (_loading) return;
            _loading = true;
            try
            {
                try
                {
                    UpdateSourceBadge();

                    var readings = await Services.HawanamaService.GetReadingsAsync();
                    ApplyReadings(readings);
                    UpdateSourceBadge();
                    DataNoticeText.Text = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live
                        ? $"Live Hawanama data · {_cityList.Count} cities with fresh stations · Last sync {HawanamaService.LastFetchPktText} · {HawanamaService.SourceAttribution}"
                        : "Hawanama offline · " + HawanamaService.SourceLabel.Trim().ToLowerInvariant();
                }
                catch (Exception ex)
                {
                    Services.AppLog.Warn("Compare: readings could not be loaded", ex);
                    DataNoticeText.Text = "Could not load city comparison · see " + Services.AppLog.LogFile;
                }

                if (_cityA is null || _cityB is null)
                {
                    DataNoticeText.Text = "Not enough fresh, measured stations to compare two cities right now.";
                    return;
                }

                await RefreshTrendAsync(_cityA!);
                await RefreshTrendAsync(_cityB!);
                RefreshCompare();
            }
            finally
            {
                _loading = false;
            }
        }

        private void UpdateSourceBadge()
        {
            SourceBadgeText.Text = HawanamaService.IsSyncing ? "  SYNCING LIVE DATA…" : HawanamaService.SourceLabel;
            SourceBadgeText.Foreground = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live
                ? new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F))
                : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
        }

        private void ApplyReadings(List<SmogShield_Pakistan.Models.Reading> readings)
        {
            // Same shared aggregation as Landing/Dashboard/Ranking: mean PM2.5 of a city's
            // fresh stations, rounded to 1 dp, with US AQI derived from that same rounded mean.
            var summaries = CitySummaryBuilder.Build(readings)
                .Where(s => s.HasFreshData)
                .ToList();
            SelectionSort.Sort(summaries, x => x.Pm25, descending: true);

            _cityList.Clear();
            foreach (var s in summaries)
            {
                _cityList.Add(new CompareCity
                {
                    Key = s.City.ToLowerInvariant(),
                    Name = s.City,
                    Region = HawanamaService.ProvinceOf(s.City),
                    Pm25 = s.Pm25,
                    Aqi = s.Aqi,
                    AqiLabel = HawanamaService.AqiCategory(s.Aqi),
                    ObservedAt = s.NewestObservedAt ?? default,
                    Trend = Array.Empty<double>(),
                    Times = Array.Empty<DateTime>()
                });
            }

            if (_cityList.Count == 0)
            {
                _cityA = null;
                _cityB = null;
                return;
            }

            _cityA = _cityList[0];
            _cityB = _cityList.FirstOrDefault(c => !ReferenceEquals(c, _cityA))
                    ?? _cityList[0];

            BuildCityPopup(CityAPanel, CityAItem_Click, SearchText);
            BuildCityPopup(CityBPanel, CityBItem_Click, SearchText);
            UpdateSearchCount();
        }

        public void RefreshCompare()
        {
            if (_cityA is null || _cityB is null) return;
            var cityA = _cityA;
            var cityB = _cityB;

            var date = DateTime.UtcNow.AddHours(5).ToString("MMMM d, yyyy") + " PKT";
            TxtPillDate.Text = date;

            bool ug = AppSettings.Unit == DisplayUnit.UgM3;
            TxtPillPm.Text = ug ? "PM2.5 · µg/m³" : "US AQI · index";
            CityAHeader.Text = ug ? "CURRENT PM2.5 · CITY AVERAGE" : "CURRENT US AQI · CITY AVERAGE";
            CityBHeader.Text = ug ? "CURRENT PM2.5 · CITY B AVERAGE" : "CURRENT US AQI · CITY B AVERAGE";
            CityAUnit.Text = ug ? "  µg/m³" : "  US AQI";
            CityBUnit.Text = CityAUnit.Text;
            TrendAHeader.Text = ug ? "24-hour PM2.5 trend" : "24-hour US AQI trend";
            TrendBHeader.Text = TrendAHeader.Text;
            TrendAUnit.Text = ug ? "Same scale · µg/m³" : "Same scale · US AQI";
            TrendBUnit.Text = TrendAUnit.Text;

            LoadCityCard(cityA, TxtCityA, TxtCityAPm, TxtCityAAqi);
            LoadCityCard(cityB, TxtCityB, TxtCityBPm, TxtCityBAqi);

            var seriesA = UnitSeries(cityA.Trend);
            var seriesB = UnitSeries(cityB.Trend);
            double scaleMax = Math.Max(50, Math.Ceiling(Math.Max(SeriesMax(seriesA), SeriesMax(seriesB)) * 1.15 / 10) * 10);
            DrawTrend(TrendA, seriesA, scaleMax);
            DrawTrend(TrendB, seriesB, scaleMax);
            SetTimeLabels(TrendATimeGrid, cityA.Times);
            SetTimeLabels(TrendBTimeGrid, cityB.Times);
            UpdateDifference();
            UpdateGraphCard();
        }

        private static double SeriesMax(double[] values) => values.Length == 0 ? 0 : values.Max();

        private static void SetTimeLabels(Grid grid, DateTime[] times)
        {
            string[] labels;
            if (times is { Length: >= 2 })
            {
                int last = times.Length - 1;
                labels = Enumerable.Range(0, 5)
                    .Select(i =>
                    {
                        int index = (int)Math.Round((double)i * last / 4.0);
                        return HawanamaService.ToPkt(times[index]).ToString("HH:mm");
                    })
                    .ToArray();
            }
            else
            {
                labels = new[] { "", "", "", "", "" };
            }

            for (int i = 0; i < grid.Children.Count && i < labels.Length; i++)
                if (grid.Children[i] is TextBlock tb) tb.Text = labels[i];
        }

        private async System.Threading.Tasks.Task RefreshTrendAsync(CompareCity city)
        {
            if (string.IsNullOrWhiteSpace(city.Name)) return;

            var hourly = await HawanamaService.GetHourlyTrendAsync(city.Name);
            if (hourly is { Length: >= 2 }) city.Trend = hourly;

            var times = await HawanamaService.GetHourlyTrendTimesAsync(city.Name);
            if (times is { Length: >= 2 }) city.Times = times;
        }

        private static double[] UnitSeries(double[] pm25) =>
            AppSettings.Unit == DisplayUnit.Aqi
                ? pm25.Select(v => Services.HawanamaService.Pm25ToAqi(v)).ToArray()
                : pm25;

        private void LoadCityCard(CompareCity c, TextBlock label, TextBlock big, TextBlock sub)
        {
            label.Text = $"{c.Name} · {c.Region}";
            bool ug = AppSettings.Unit == DisplayUnit.UgM3;
            big.Text = ug ? c.Pm25.ToString("0.0") : c.Aqi.ToString();
            sub.Text = $"{c.AqiLabel} · {HawanamaService.ToPkt(c.ObservedAt):HH:mm} PKT";
        }

        private void UpdateDifference()
        {
            if (_cityA is null || _cityB is null) return;
            var cityA = _cityA;
            var cityB = _cityB;

            bool aqi = AppSettings.Unit == DisplayUnit.Aqi;
            // Use the stored AQI (computed once from the rounded city mean) so the difference
            // panel can never disagree with the city cards above it.
            double a = aqi ? cityA.Aqi : cityA.Pm25;
            double b = aqi ? cityB.Aqi : cityB.Pm25;
            string unit = aqi ? "AQI" : AppSettings.ShortUnit;
            string metric = aqi ? "US AQI" : "PM2.5 concentration";

            double pct = Math.Abs(b) > 0.0001 ? (a - b) / b * 100.0 : 0.0;
            double abs = a - b;
            string fmt = aqi ? "0" : "0.0";

            TxtDiffPct.Text = (pct >= 0 ? "+" : "") + pct.ToString("0.0") + "%";
            TxtDiffFormula.Text = $"({a.ToString(fmt)} − {b.ToString(fmt)}) ÷ {b.ToString(fmt)} × 100";
            TxtDiffAbs.Text = (abs >= 0 ? "+" : "") + abs.ToString(fmt) + " " + unit;

            string aq = pct >= 0 ? "higher" : "lower";
            TxtInsight.Text =
                $"{cityA.Name}'s {metric} is {Math.Abs(pct):0.0}% {aq} than {cityB.Name}'s. " +
                $"{cityB.Name} is the comparison baseline.";
        }

        // ------------------------------------------------------------------
        // Graph card: highway map of cities. Route = BFS shortest path (fewest hops),
        // then the BFS / DFS visiting order from City A. All of it comes from CityGraph -> Graph<T>.
        // ------------------------------------------------------------------

        // Schematic positions (px on a 860x450 canvas) - roughly geographic, nudged apart so labels never collide.
        // Label side: R / L / T / B.
        private static readonly Dictionary<string, (double X, double Y, char Label)> MapPos =
            new(StringComparer.OrdinalIgnoreCase)
            {
                // North: KPK, Islamabad capital area, Azad Kashmir, GB
                ["Gilgit"]        = (671, 10, 'R'),
                ["Skardu"]        = (771, 22, 'R'),
                ["Muzaffarabad"]  = (648, 32, 'R'),
                ["Abbottabad"]    = (566, 30, 'L'),
                ["Murree"]        = (620, 44, 'R'),
                ["Peshawar"]      = (448, 54, 'L'),
                ["Islamabad"]     = (579, 60, 'R'),
                ["Rawalpindi"]    = (552, 99, 'L'),

                // North-east Punjab (G.T. road)
                ["Chakwal"]       = (516, 96, 'T'),
                ["Jhelum"]        = (599, 97, 'B'),
                ["Gujrat"]        = (666, 86, 'L'),
                ["Sialkot"]       = (683, 106, 'T'),
                ["Zafarwal"]      = (764, 97, 'R'),
                ["Narowal"]       = (738, 143, 'R'),
                ["Gujranwala"]    = (660, 129, 'L'),
                ["Hafizabad"]     = (595, 140, 'T'),
                ["Sargodha"]      = (537, 129, 'L'),
                ["Mianwali"]      = (487, 142, 'B'),
                ["Bhakkar"]       = (408, 148, 'L'),

                // Central Punjab
                ["Lahore"]        = (672, 159, 'B'),
                ["Sheikhupura"]   = (620, 150, 'B'),
                ["Faisalabad"]    = (570, 166, 'B'),
                ["Jhang Sadr"]   = (516, 172, 'B'),
                ["Khanewal"]      = (472, 201, 'B'),
                ["Kasur"]         = (676, 190, 'R'),
                ["Okara"]         = (601, 180, 'T'),
                ["Sahiwal"]       = (566, 205, 'B'),
                ["Pakpattan"]     = (620, 218, 'R'),

                // South Punjab
                ["Multan"]        = (439, 210, 'T'),
                ["Muzaffargarh"]  = (410, 232, 'B'),
                ["Dera Ghazi Khan"] = (373, 210, 'B'),
                ["Bahawalpur"]    = (456, 245, 'R'),
                ["Rahim Yar Khan"] = (348, 273, 'R'),

                // Balochistan
                ["Quetta"]        = (75, 208, 'T'),
                ["Khuzdar"]       = (46, 300, 'R'),
                ["Gwadar"]        = (34, 372, 'B'),

                // Sindh
                ["Sukkur"]        = (227, 302, 'T'),
                ["Larkana"]       = (176, 308, 'L'),
                ["Nawabshah"]     = (192, 359, 'R'),
                ["Hyderabad"]     = (188, 388, 'R'),
                ["Karachi"]       = (78, 413, 'R'),

                // Live-data cities (same list the Compare dropdown offers)
                ["Baffa"]             = (535, 48, 'L'),
                ["Kharian"]           = (648, 116, 'R'),
                ["Kotli Loharan"]     = (700, 128, 'R'),
                ["Ladhewala Waraich"] = (636, 150, 'L'),
                ["Raiwind"]           = (700, 168, 'R'),
                ["Arifwala"]          = (628, 196, 'R'),
                ["Kot Addu"]          = (399, 193, 'T'),
                ["Lodhran"]           = (474, 234, 'L'),
                ["Rojhan"]            = (313, 264, 'L'),
                ["Khairpur Mir's"]    = (255, 282, 'R'),
                ["Malir Cantonment"]  = (110, 395, 'T'),
            };

        private static readonly Brush MapEdge = new SolidColorBrush(Color.FromRgb(0xD1, 0xD5, 0xDB));
        private static readonly Brush MapRoute = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
        private static readonly Brush MapNode = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
        private static readonly Brush MapRouteNode = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
        private static readonly Brush MapNodeA = new SolidColorBrush(Color.FromRgb(0x16, 0x65, 0x34));
        private static readonly Brush MapNodeB = new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
        private static readonly Brush MapLabel = new SolidColorBrush(Color.FromRgb(0x4B, 0x55, 0x63));

        private static bool SameCity(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private void UpdateGraphCard()
        {
            if (GraphMap is null || _cityA is null || _cityB is null) return;

            string a = _cityA.Name;
            string b = _cityB.Name;
            var route = new List<string>(CityGraph.Route(a, b));

            DrawGraphMap(a, b, route);

            // 1) Shortest route (BFS)
            if (!CityGraph.Knows(a) || !CityGraph.Knows(b))
            {
                string missing = !CityGraph.Knows(a) ? a : b;
                TxtRoute.Text = $"{missing} is not on the highway map yet.";
            }
            else if (SameCity(a, b))
            {
                TxtRoute.Text = $"{a} — City A and City B are the same city (0 hops).";
            }
            else if (route.Count == 0)
            {
                TxtRoute.Text = $"No road route between {a} and {b} on this map.";
            }
            else
            {
                int hops = route.Count - 1;
                TxtRoute.Text = string.Join("  →  ", route) + $"   ·   {hops} {(hops == 1 ? "hop" : "hops")}";
            }

            // 2) BFS / DFS order from City A
            TxtBfsTitle.Text = $"BFS ORDER FROM {a.ToUpperInvariant()} (HOPS)";
            TxtDfsTitle.Text = $"DFS ORDER FROM {a.ToUpperInvariant()}";

            if (CityGraph.Knows(a))
            {
                var bfs = CityGraph.BreadthFirst(a);
                var dfs = CityGraph.DepthFirst(a);
                const int show = 8;

                var bfsParts = new List<string>();
                for (int i = 0; i < bfs.Count && i < show; i++)
                    bfsParts.Add($"{bfs[i].City} ({bfs[i].Hops})");
                TxtBfs.Text = string.Join("  ›  ", bfsParts) + (bfs.Count > show ? $"  › … +{bfs.Count - show} more" : "");

                var dfsParts = new List<string>();
                for (int i = 0; i < dfs.Count && i < show; i++)
                    dfsParts.Add(dfs[i]);
                TxtDfs.Text = string.Join("  ›  ", dfsParts) + (dfs.Count > show ? $"  › … +{dfs.Count - show} more" : "");
            }
            else
            {
                TxtBfs.Text = "—";
                TxtDfs.Text = "—";
            }

            TxtGraphSub.Text = "Highway links between cities (undirected, unweighted). Pick City A and City B above to see the fewest-hops route. Approximate adjacency, not exact distances.";
            TxtGraphFooter.Text =
                $"Graph · adjacency list stored in our HashTable · {CityGraph.VertexCount} cities (V), {CityGraph.EdgeCount} roads (E) · " +
                "BFS uses our FifoQueue, DFS uses our ArrayStack · BFS / DFS / ShortestPath O(V + E)";
        }

        // ------------------------------------------------------------------
        // Map zoom. +/- buttons scale the canvas with a RenderTransform around its
        // centre (430, 225). RenderTransform (not LayoutTransform) keeps the Viewbox
        // fitting the map exactly, so only the drawing zooms. The factor is clamped
        // to [MapZoomMin, MapZoomMax] so the graph always stays in range.
        // ------------------------------------------------------------------
        private const double MapZoomMin = 0.75;
        private const double MapZoomMax = 3.0;
        private const double MapZoomStep = 0.25;
        private double _mapZoom = 1.0;

        // Pan: mouse drag moves the map in Viewbox space (the same space the mouse
        // delta is measured in), clamped so the graph can never be dragged away.
        private const double MapPanMaxX = 430;   // half the map width
        private const double MapPanMaxY = 225;   // half the map height
        private bool _panning;
        private Point _panStart;
        private double _panX, _panY;

        private void MapZoomIn_Click(object sender, MouseButtonEventArgs e) => SetMapZoom(_mapZoom + MapZoomStep);

        private void MapZoomOut_Click(object sender, MouseButtonEventArgs e) => SetMapZoom(_mapZoom - MapZoomStep);

        private void SetMapZoom(double zoom)
        {
            _mapZoom = Math.Clamp(zoom, MapZoomMin, MapZoomMax);
            ApplyMapTransform();
        }

        private void MapPan_Start(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            _panning = true;
            _panStart = e.GetPosition(MapHost);
            MapHost.CaptureMouse();
        }

        private void MapPan_Move(object sender, MouseEventArgs e)
        {
            if (!_panning) return;

            Point p = e.GetPosition(MapHost);
            double dx = p.X - _panStart.X, dy = p.Y - _panStart.Y;
            _panStart = p;

            _panX = Math.Clamp(_panX + dx, -MapPanMaxX, MapPanMaxX);
            _panY = Math.Clamp(_panY + dy, -MapPanMaxY, MapPanMaxY);
            ApplyMapTransform();
        }

        private void MapPan_End(object sender, MouseButtonEventArgs e)
        {
            _panning = false;
            MapHost.ReleaseMouseCapture();
        }

        /// <summary>
        /// Zoom around the map centre (430, 225), then translate: the scale is applied
        /// first so pan deltas stay in screen space no matter how far zoomed in we are.
        /// </summary>
        private void ApplyMapTransform()
        {
            var group = new TransformGroup();
            group.Children.Add(new ScaleTransform(_mapZoom, _mapZoom, 430, 225));
            group.Children.Add(new TranslateTransform(_panX, _panY));
            GraphMap.RenderTransform = group;
        }

        private void DrawGraphMap(string a, string b, List<string> route)
        {
            GraphMap.Children.Clear();

            bool OnRoute(string city) => route.Exists(r => SameCity(r, city));
            bool EdgeOnRoute(string u, string v)
            {
                for (int i = 0; i + 1 < route.Count; i++)
                    if ((SameCity(route[i], u) && SameCity(route[i + 1], v)) ||
                        (SameCity(route[i], v) && SameCity(route[i + 1], u)))
                        return true;
                return false;
            }

            // Edges first (route edges drawn last so they sit on top).
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var (u, v) in CityGraph.Edges())
                {
                    bool hot = EdgeOnRoute(u, v);
                    if (hot != (pass == 1)) continue;
                    if (!MapPos.TryGetValue(u, out var pu) || !MapPos.TryGetValue(v, out var pv)) continue;

                    GraphMap.Children.Add(new Line
                    {
                        X1 = pu.X, Y1 = pu.Y, X2 = pv.X, Y2 = pv.Y,
                        Stroke = hot ? MapRoute : MapEdge,
                        StrokeThickness = hot ? 3.5 : 1.5,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    });
                }
            }

            // Nodes + labels
            foreach (string city in CityGraph.AllCities())
            {
                if (!MapPos.TryGetValue(city, out var pos)) continue;

                bool isA = SameCity(city, a);
                bool isB = SameCity(city, b);
                double r = isA || isB ? 8 : (OnRoute(city) ? 7 : 5.5);
                Brush fill = isA ? MapNodeA : isB ? MapNodeB : OnRoute(city) ? MapRouteNode : MapNode;

                var dot = new Ellipse
                {
                    Width = r * 2,
                    Height = r * 2,
                    Fill = fill,
                    Stroke = Brushes.White,
                    StrokeThickness = 1.5
                };
                Canvas.SetLeft(dot, pos.X - r);
                Canvas.SetTop(dot, pos.Y - r);
                GraphMap.Children.Add(dot);

                bool strong = isA || isB || OnRoute(city);
                var label = new TextBlock
                {
                    Text = city,
                    FontSize = 11,
                    FontWeight = strong ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = strong ? (isB ? MapNodeB : MapNodeA) : MapLabel
                };
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double w = label.DesiredSize.Width, h = label.DesiredSize.Height;

                double lx, ly;
                switch (pos.Label)
                {
                    case 'L': lx = pos.X - r - 4 - w; ly = pos.Y - h / 2; break;
                    case 'T': lx = pos.X - w / 2;     ly = pos.Y - r - 2 - h; break;
                    case 'B': lx = pos.X - w / 2;     ly = pos.Y + r + 2; break;
                    default:  lx = pos.X + r + 4;     ly = pos.Y - h / 2; break;
                }
                Canvas.SetLeft(label, lx);
                Canvas.SetTop(label, ly);
                GraphMap.Children.Add(label);
            }
        }

        private void BtnCityADrop_Click(object sender, MouseButtonEventArgs e)
        {
            CityBPopup.Visibility = Visibility.Collapsed;
            bool open = CityAPopup.Visibility != Visibility.Visible;
            if (open)
            {
                BuildCityPopup(CityAPanel, CityAItem_Click, SearchText);
                HighlightCity(CityAPanel, _cityA is null ? -1 : _cityList.IndexOf(_cityA));
            }
            CityAPopup.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void CityAItem_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: int index }) return;
            if (index < 0 || index >= _cityList.Count) return;
            var picked = _cityList[index];
            _cityA = picked;
            CityAPopup.Visibility = Visibility.Collapsed;
            ClearCitySearch();
            RefreshCompare();
            await RefreshTrendAsync(picked);
            RefreshCompare();
        }

        private void BtnCityBDrop_Click(object sender, MouseButtonEventArgs e)
        {
            CityAPopup.Visibility = Visibility.Collapsed;
            bool open = CityBPopup.Visibility != Visibility.Visible;
            if (open)
            {
                BuildCityPopup(CityBPanel, CityBItem_Click, SearchText);
                HighlightCity(CityBPanel, _cityB is null ? -1 : _cityList.IndexOf(_cityB));
            }
            CityBPopup.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void CityBItem_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: int index }) return;
            if (index < 0 || index >= _cityList.Count) return;
            var picked = _cityList[index];
            _cityB = picked;
            CityBPopup.Visibility = Visibility.Collapsed;
            ClearCitySearch();
            RefreshCompare();
            await RefreshTrendAsync(picked);
            RefreshCompare();
        }

        private void ClearCitySearch()
        {
            if (CitySearchBox is null) return;
            if (CitySearchBox.Text.Length == 0) return;
            CitySearchBox.Text = "";
        }

        private void BuildCityPopup(StackPanel panel, MouseButtonEventHandler onClick, string filter = "")
        {
            panel.Children.Clear();
            string f = filter.Trim();

            for (int i = 0; i < _cityList.Count; i++)
            {
                if (f.Length > 0 &&
                    _cityList[i].Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 &&
                    _cityList[i].Region.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var item = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 7, 10, 7),
                    Cursor = Cursors.Hand,
                    Background = Brushes.Transparent,
                    Tag = i
                };
                item.MouseLeftButtonDown += onClick;
                item.Child = new TextBlock
                {
                    Text = $"{_cityList[i].Name} · {_cityList[i].Region}",
                    FontSize = 12
                };
                panel.Children.Add(item);
            }
        }

        private string SearchText => CitySearchBox?.Text ?? "";

        private void CitySearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (CitySearchHint is null) return;
            CitySearchHint.Visibility = string.IsNullOrEmpty(CitySearchBox.Text)
                ? Visibility.Visible : Visibility.Collapsed;

            BuildCityPopup(CityAPanel, CityAItem_Click, SearchText);
            BuildCityPopup(CityBPanel, CityBItem_Click, SearchText);
            UpdateSearchCount();

            if (CityAPopup.Visibility == Visibility.Visible)
                HighlightCity(CityAPanel, _cityA is null ? -1 : _cityList.IndexOf(_cityA));
            if (CityBPopup.Visibility == Visibility.Visible)
                HighlightCity(CityBPanel, _cityB is null ? -1 : _cityList.IndexOf(_cityB));
        }

        private void UpdateSearchCount()
        {
            if (CitySearchCount is null || _cityList is null) return;
            string f = SearchText.Trim();
            int shown = f.Length == 0
                ? _cityList.Count
                : _cityList.Count(c =>
                    c.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    c.Region.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
            CitySearchCount.Text = $"{shown} / {_cityList.Count} CITIES";
        }

        private void HighlightCity(StackPanel panel, int selectedIndex)
        {
            var selBg = new SolidColorBrush(Color.FromRgb(0xF0, 0xFD, 0xF4));
            var selFg = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F));
            var normal = (Brush)FindResource("MainText");
            foreach (var child in panel.Children)
            {
                if (child is not Border b) continue;
                bool selected = b.Tag is int idx && idx == selectedIndex;
                b.Background = selected ? selBg : Brushes.Transparent;
                if (b.Child is TextBlock t)
                    t.Foreground = selected ? selFg : normal;
            }
        }

        private void DrawTrend(Canvas canvas, double[] values, double max)
        {
            canvas.Children.Clear();
            if (values == null || values.Length < 2) return;

            double w = 300, h = 90, pad = 6;
            double stepX = (w - pad * 2) / (values.Length - 1);

            var pts = new PointCollection();
            for (int i = 0; i < values.Length; i++)
            {
                double v = Math.Max(0, Math.Min(max, values[i]));
                double x = pad + i * stepX;
                double y = h - pad - (v / max) * (h - pad * 2);
                pts.Add(new Point(x, y));
            }

            var poly = new Polyline
            {
                Points = pts,
                Stroke = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)),
                StrokeThickness = 2,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            canvas.Children.Add(poly);

            var last = pts[pts.Count - 1];
            var dot = new Ellipse
            {
                Width = 5,
                Height = 5,
                Fill = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A))
            };
            canvas.Children.Add(dot);
            Canvas.SetLeft(dot, last.X - 2.5);
            Canvas.SetTop(dot, last.Y - 2.5);
        }

    }
}
