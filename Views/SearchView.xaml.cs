using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SmogShield_Pakistan.DSA.Hashing;
using SmogShield_Pakistan.DSA.Searching;
using SmogShield_Pakistan.DSA.Sorting;
using SmogShield_Pakistan.DSA.Trees;
using SmogShield_Pakistan.Models;
using SmogShield_Pakistan.Services;

namespace SmogShield_Pakistan.Views
{
    public partial class SearchView : UserControl
    {
        public sealed class StationRow
        {
            public string Name { get; set; } = "";
            public string Code { get; set; } = "";
            public string City { get; set; } = "";
            public string Location { get; set; } = "";
            public double Pm25 { get; set; }
            public double Pm10 { get; set; }
            public string Observed { get; set; } = "";
            public string ValueText { get; set; } = "";
        }

        private readonly List<StationRow> AllStations = new();

        // Sorted array of unique city names -> validated with Binary Search, O(log n).
        private string[] SortedCities = Array.Empty<string>();

        // Hash tables (separate chaining) -> station code / city lookups in O(1) average.
        private readonly HashTable<string, StationRow> _stationByCode = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashTable<string, List<StationRow>> _stationsByCity = new(StringComparer.OrdinalIgnoreCase);

        // AVL tree keyed by PM2.5 -> slider range query in O(log n + k).
        private readonly AvlTree<double, StationRow> _stationsByPm25 = new();

        // BST card: rebuilt only when the data, pollutant or unit changes (not on every slider tick).
        private int _dataVersion;
        private (int Version, bool Pm10, bool Micrograms) _bstKey = (-1, false, false);

        private const string EmptyMessage = "No stations match your search.";

        private string _cityFilter = "";

        // Pollutant Type selector: false = PM2.5 (default), true = PM10.
        private bool _usePm10;
        private bool _fromDatabase;

        private double ValueOf(StationRow s) => _usePm10 ? s.Pm10 : s.Pm25;

        // PM10 is always shown in µg/m³ (the AQI conversion in this app is PM2.5 only).
        private bool ShowMicrograms => _usePm10 || AppSettings.Unit == DisplayUnit.UgM3;

        public SearchView()
        {
            InitializeComponent();
            SeedFromSampleCsv();
            ApplyUnitToRows();
            AppSettings.Changed += OnSettingsChanged;
            Services.WorldClock.Ticked += () => DateText.Text = Services.WorldClock.LongText();
            DateText.Text = Services.WorldClock.LongText();
            IsVisibleChanged += async (_, _) =>
            {
                if (!IsVisible) return;
                await LoadDataAsync();
            };
        }

        private void SeedFromSampleCsv()
        {
            AllStations.Clear();
            foreach (Reading r in CsvDataService.LoadSampleCsv())
            {
                AllStations.Add(new StationRow
                {
                    Name = r.Station,
                    Code = r.Code,
                    City = r.City,
                    Location = r.Location,
                    Pm25 = r.Pm25,
                    Pm10 = r.Pm10,
                    Observed = HawanamaService.ToPkt(r.ObservedAt).ToString("dd MMM HH:mm") + " PKT · sample"
                });
            }

            SortedCities = AllStations
                .Select(s => s.City)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            RebuildIndexes();
            EnsureCityFilter();
            RebuildBsChips();
        }

        private void RebuildIndexes()
        {
            _dataVersion++;
            _stationByCode.Clear();
            _stationsByCity.Clear();
            _stationsByPm25.Clear();

            foreach (var s in AllStations)
            {
                _stationsByPm25.Insert(s.Pm25, s);

                if (!string.IsNullOrEmpty(s.Code) && !_stationByCode.ContainsKey(s.Code))
                    _stationByCode.Put(s.Code, s);

                if (string.IsNullOrEmpty(s.City)) continue;
                if (!_stationsByCity.TryGetValue(s.City, out var bucket))
                {
                    bucket = new List<StationRow>();
                    _stationsByCity.Put(s.City, bucket);
                }
                bucket.Add(s);
            }
        }

        private void EnsureCityFilter()
        {
            if (_cityFilter.Length == 0 || !HasCity(_cityFilter))
                _cityFilter = SortedCities.FirstOrDefault(c => c.Equals("Lahore", StringComparison.OrdinalIgnoreCase))
                    ?? SortedCities.FirstOrDefault()
                    ?? "";
        }

        private StationRow? FindStationByCode(string code) =>
            _stationByCode.TryGetValue(code, out var station) ? station : null;

        private List<StationRow> FindStationsByCity(string city) =>
            _stationsByCity.TryGetValue(city, out var bucket)
                ? new List<StationRow>(bucket)
                : new List<StationRow>();

        private bool HasCity(string city) => BinarySearch.Contains(SortedCities, city);

        private void ApplySession()
        {
            VisitorNameText.Text = AppSettings.VisitorName;
            VisitorInitials.Text = AppSettings.Initials;
            VisitorRoleText.Text = AppSettings.RoleText;
        }

        private void OnSettingsChanged()
        {
            ApplySession();
            ApplyUnitToRows();
            RefreshResults();
        }

        private void ApplyUnitToRows()
        {
            bool ug = AppSettings.Unit == DisplayUnit.UgM3;
            foreach (var s in AllStations)
            {
                // One AQI formula everywhere: always derived from PM2.5 with HawanamaService.Pm25ToAqi,
                // never a stored AQI column that could disagree with the other screens.
                if (_usePm10) s.ValueText = s.Pm10.ToString("0.0");
                else s.ValueText = ug ? s.Pm25.ToString("0.0") : Services.HawanamaService.Pm25ToAqi(s.Pm25).ToString("0");
            }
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
        private void NavCompare_Click(object sender, MouseButtonEventArgs e) => Mw?.ShowCompare();
        private void NavSettings_Click(object sender, MouseButtonEventArgs e) => Mw?.ShowSettings();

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

        private async void SearchView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDataAsync();
        }

        private async System.Threading.Tasks.Task LoadDataAsync()
        {
            try
            {
                ApplySession();
                UpdateSourceBadge();
                TxtDateFrom.Text = DateTime.Now.ToString("dd MMM yyyy");
                TxtDateTo.Text = DateTime.Now.ToString("dd MMM yyyy");
                RefreshResults();

                var readings = await Services.HawanamaService.GetReadingsAsync();

                // Provider down and no cache: use the last readings saved in the database.
                _fromDatabase = false;
                if (readings.Count == 0)
                {
                    readings = await System.Threading.Tasks.Task.Run(() => DatabaseHelper.GetOfflineReadings());
                    _fromDatabase = readings.Count >= 3;
                }

                ApplyReadings(readings);
                UpdateSourceBadge();
                DataNoticeText.Text = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live
                    ? $"Live Hawanama data · {AllStations.Count} stations · Last sync {HawanamaService.LastFetchPktText} · {HawanamaService.SourceAttribution}"
                    : _fromDatabase
                        ? $"Hawanama offline · last saved readings from the database · {AllStations.Count} stations"
                        : $"Hawanama offline · bundled sample dataset (Data/sample_readings.csv) · {HawanamaService.SourceLabel.Trim().ToLowerInvariant()}";
            }
            catch (Exception ex)
            {
                Services.AppLog.Warn("Search: readings could not be loaded", ex);
                DataNoticeText.Text = "Could not load station readings · see " + Services.AppLog.LogFile;
            }

            // The freshly loaded dataset may carry no PM10 at all: leave PM10 mode instead of
            // showing 0.0 values as if they were measured.
            if (_usePm10 && !DatasetHasPm10)
            {
                _usePm10 = false;
                DataNoticeText.Text += " · PM10 unavailable in this dataset (PM2.5 only), switched back to PM2.5";
            }

            ApplyUnitToRows();
            RefreshResults();
        }

        private void UpdateSourceBadge()
        {
            SourceBadgeText.Text = HawanamaService.IsSyncing ? "  SYNCING LIVE DATA…" : HawanamaService.SourceLabel;
            SourceBadgeText.Foreground = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live
                ? new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F))
                : new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));
        }

        private void ApplyReadings(List<Reading> readings)
        {
            if (readings.Count == 0) return;

            var rows = readings.Select(r => new StationRow
            {
                Name = r.Station,
                Code = r.Code,
                City = r.City,
                Location = r.Location,
                Pm25 = r.Pm25,
                Pm10 = r.Pm10,
                Observed = $"{r.ObservedAtPkt:HH:mm} PKT{(r.IsStale ? " · STALE" : "")}"
            }).ToList();

            if (rows.Count < 3) return;

            bool cityChanged = !HasCity(_cityFilter);

            AllStations.Clear();
            AllStations.AddRange(rows);
            RebuildIndexes();
            ApplyUnitToRows();

            SortedCities = AllStations
                .Select(s => s.City)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            EnsureCityFilter();
            if (cityChanged || !HasCity(_cityFilter)) RebuildBsChips();
        }

        public void RefreshResults()
        {
            string q = (TxtSearch.Text ?? "").Trim();
            double min = SliderMin.Value;
            double max = SliderMax.Value;

            // PM10 readings run higher than the 0-250 scale, so the slider's top end means "no upper limit".
            double filterMax = _usePm10 && max >= SliderMax.Maximum ? double.MaxValue : max;

            IEnumerable<StationRow> query;

            var exact = q.Length > 0 ? FindStationByCode(q) : null;
            if (exact is not null)
            {
                query = new[] { exact };
            }
            else if (q.Length > 0)
            {
                query = FindStationsByCity(q);
            }
            else if (_cityFilter.Length > 0)
            {
                query = FindStationsByCity(_cityFilter);
            }
            else
            {
                query = _usePm10 ? AllStations : _stationsByPm25.Range(min, max);
            }

            var filtered = query
                .Where(s => ValueOf(s) >= min && ValueOf(s) <= filterMax)
                .ToList();
            InsertionSort.Sort(filtered, s => ValueOf(s), descending: true);

            ResultsList.ItemsSource = filtered;
            TxtFoundCount.Text = $"{filtered.Count} STATIONS FOUND";
            TxtEmpty.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtEmpty.Text = filtered.Count == 0 ? BuildEmptyMessage(q.Length > 0 ? q : _cityFilter) : EmptyMessage;

            string label = q.Length > 0 ? q : (_cityFilter.Length > 0 ? _cityFilter : "all stations");
            bool live = HawanamaService.SourceKind == HawanamaService.DataSourceKind.Live;
            TxtResultsSub.Text = live
                ? $"Live results for “{label}” · {HawanamaService.SourceLabel.Trim()}"
                : $"Sample results for “{label}” · bundled dataset";
            TxtChipCity.Text = label;
            TxtChipRange.Text = RangeLabel(min, max);
            TxtMinVal.Text = ValLabel(min);
            TxtMaxVal.Text = ValLabel(max);
            TxtValueHeader.Text = _usePm10 ? "PM10 · µg/m³"
                : AppSettings.Unit == DisplayUnit.UgM3 ? "PM2.5 · µg/m³" : "US AQI · index";
            TxtPollutant.Text = _usePm10 ? "PM10" : "PM2.5";
            TxtChipPollutant.Text = _usePm10 ? "PM10" : "PM2.5";
            TxtScaleEndMin.Text = ValLabel(250);
            TxtScaleEndMax.Text = ValLabel(250);
            TxtTableFooter.Text = $"{DateTime.UtcNow.AddHours(5):dd MMM yyyy} · All {filtered.Count} results shown · {HawanamaService.SourceLabel.Trim()}";

            UpdateBstCard();
        }

        // ------------------------------------------------------------------
        // BST card: every station goes into a plain BST keyed by its current value (PM2.5 or PM10),
        // inserted in the order the readings arrived. An AVL tree gets the same data for comparison.
        // ------------------------------------------------------------------
        private string NodeLabel(double value) =>
            ShowMicrograms ? value.ToString("0") : HawanamaService.Pm25ToAqi(value).ToString("0");

        private void UpdateBstCard()
        {
            if (BstCanvas is null || AllStations.Count == 0) return;

            var key = (_dataVersion, _usePm10, ShowMicrograms);
            if (key == _bstKey) return;
            _bstKey = key;

            var bst = new BinarySearchTree<double, StationRow>();
            var avl = new AvlTree<double, StationRow>();
            foreach (var s in AllStations)
            {
                double v = ValueOf(s);
                bst.Insert(v, s);
                avl.Insert(v, s);
            }

            string pollutant = _usePm10 ? "PM10" : "PM2.5";
            TxtBstStats.Text =
                $"{bst.Count} stations inserted by {pollutant} in arrival order · BST height {bst.Height} · " +
                $"a self-balancing AVL tree would need only {avl.Height} levels.";

            DrawBst(bst);

            // Traversals (first 8 nodes each)
            const int show = 8;
            string Join(IEnumerable<KeyValuePair<double, StationRow>> seq) =>
                string.Join("  ›  ", seq.Take(show).Select(p => NodeLabel(p.Key)));

            TxtBstOrders.Text =
                $"In-order (sorted):  {Join(bst.InOrder())}\n" +
                $"Pre-order:  {Join(bst.PreOrder())}\n" +
                $"Post-order:  {Join(bst.PostOrder())}";

            // Min / Max walk only the left-most / right-most path.
            if (bst.TryGetMin(out var cleanest) && bst.TryGetMax(out var dirtiest))
            {
                TxtBstMinMax.Text =
                    $"Cleanest: {cleanest.Name} · {cleanest.City} ({NodeLabel(ValueOf(cleanest))})    " +
                    $"Most polluted: {dirtiest.Name} · {dirtiest.City} ({NodeLabel(ValueOf(dirtiest))})";

                bst.Find(ValueOf(dirtiest), out int steps);
                TxtBstFind.Text =
                    $"Find {NodeLabel(ValueOf(dirtiest))} (most polluted value): found after {steps} comparisons " +
                    $"— at most the height ({bst.Height}), far fewer than scanning {bst.Count} stations.";
            }
            else
            {
                TxtBstMinMax.Text = "";
                TxtBstFind.Text = "";
            }
        }

        private void DrawBst(BinarySearchTree<double, StationRow> bst)
        {
            BstCanvas.Children.Clear();

            const int maxDepth = 3;                      // draw 4 levels = at most 15 nodes
            const double w = 640, top = 24, rowGap = 54, r = 17;
            var nodes = bst.Snapshot(maxDepth);
            if (nodes.Count == 0) return;

            Point Center(int depth, int slot) =>
                new Point((slot + 0.5) / (1 << depth) * w, top + depth * rowGap);

            var edge = new SolidColorBrush(Color.FromRgb(0xD1, 0xD5, 0xDB));
            var green = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
            var red = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));

            // Edges first so nodes sit on top. A node's parent slot is slot / 2 one level up.
            foreach (var n in nodes)
            {
                if (n.Depth == 0) continue;
                var p0 = Center(n.Depth - 1, n.Slot / 2);
                var p1 = Center(n.Depth, n.Slot);
                BstCanvas.Children.Add(new Line
                {
                    X1 = p0.X, Y1 = p0.Y, X2 = p1.X, Y2 = p1.Y,
                    Stroke = edge,
                    StrokeThickness = 1.5
                });
            }

            foreach (var n in nodes)
            {
                var c = Center(n.Depth, n.Slot);
                bool root = n.Depth == 0;
                bool above = !_usePm10 && n.Key > AppSettings.Threshold;

                Brush fill = root ? new SolidColorBrush(Color.FromRgb(0xDC, 0xFC, 0xE7))
                           : above ? new SolidColorBrush(Color.FromRgb(0xFE, 0xF2, 0xF2))
                           : Brushes.White;
                Brush stroke = above ? red : green;

                var dot = new Ellipse
                {
                    Width = r * 2,
                    Height = r * 2,
                    Fill = fill,
                    Stroke = stroke,
                    StrokeThickness = root ? 2.5 : 1.5
                };
                Canvas.SetLeft(dot, c.X - r);
                Canvas.SetTop(dot, c.Y - r);
                BstCanvas.Children.Add(dot);

                var text = new TextBlock
                {
                    Text = NodeLabel(n.Key) + (n.Count > 1 ? $"×{n.Count}" : ""),
                    FontSize = n.Count > 1 ? 9 : 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = above ? red : new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27))
                };
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(text, c.X - text.DesiredSize.Width / 2);
                Canvas.SetTop(text, c.Y - text.DesiredSize.Height / 2);
                BstCanvas.Children.Add(text);
            }

            // Tiny caption under the tree.
            string caption = bst.Height > maxDepth + 1
                ? $"Showing the top {maxDepth + 1} of {bst.Height} levels · root = first station that arrived · red = above the {AppSettings.Threshold} µg/m³ alert"
                : $"All {bst.Height} levels shown · root = first station that arrived · red = above the {AppSettings.Threshold} µg/m³ alert";
            var cap = new TextBlock { Text = caption, FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)) };
            Canvas.SetLeft(cap, 4);
            Canvas.SetTop(cap, top + maxDepth * rowGap + r + 6);
            BstCanvas.Children.Add(cap);
        }

        // Graph (BFS over the city map): when nothing matches, suggest the closest cities that do have stations.
        private string BuildEmptyMessage(string city)
        {
            var nearby = CityGraph.NearbyWithData(city, c => _stationsByCity.ContainsKey(c), 3);
            return nearby.Count == 0
                ? EmptyMessage
                : $"{EmptyMessage} Nearby cities with stations: {string.Join(", ", nearby)}.";
        }

        private void PollutantBox_Click(object sender, MouseButtonEventArgs e)
        {
            // Never show 0.0 as a measured PM10: the Hawanama API only publishes PM2.5, so
            // without sample/CSV PM10 values the switch is refused with a visible explanation.
            if (!_usePm10 && !DatasetHasPm10)
            {
                DataNoticeText.Text =
                    "PM10 is not published by the Hawanama open-data API (PM2.5 only), and the current dataset has no PM10 values. Staying on PM2.5.";
                return;
            }

            _usePm10 = !_usePm10;
            ApplyUnitToRows();
            RefreshResults();
        }

        // True only when the loaded rows actually carry measured PM10 (bundled sample CSV does,
        // live Hawanama data does not).
        private bool DatasetHasPm10 => AllStations.Any(s => s.Pm10 > 0);

        private string RangeLabel(double min, double max)
        {
            bool ug = ShowMicrograms;
            return ug ? $"{(int)min}-{(int)max} µg/m³"
                      : $"{(int)HawanamaService.Pm25ToAqi(min)}-{(int)HawanamaService.Pm25ToAqi(max)} AQI";
        }

        private string ValLabel(double pm25)
        {
            bool ug = ShowMicrograms;
            return ug ? $"{(int)pm25} µg/m³" : $"{(int)HawanamaService.Pm25ToAqi(pm25)} AQI";
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded) return;
            string q = (TxtSearch.Text ?? "").Trim();
            if (q.Length > 0 && HasCity(q)) _cityFilter = q;
            RefreshResults();
        }

        private void TxtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) RefreshResults();
        }

        private void ChipCityClear_Click(object sender, MouseButtonEventArgs e)
        {
            TxtSearch.Text = "";
            EnsureCityFilter();
            HighlightBsChip(_cityFilter);
            RefreshResults();
        }

        private void ChipRange_Click(object sender, MouseButtonEventArgs e)
        {
            SliderMin.Value = 0;
            SliderMax.Value = 250;
        }

        private void ChipPollutant_Click(object sender, MouseButtonEventArgs e)
        {
            TxtSearch.Text = "";
            EnsureCityFilter();
            HighlightBsChip(_cityFilter);
            RefreshResults();
        }

        private void SliderMin_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            if (SliderMin.Value > SliderMax.Value) SliderMax.Value = SliderMin.Value;
            RefreshResults();
        }

        private void SliderMax_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            if (SliderMax.Value < SliderMin.Value) SliderMin.Value = SliderMax.Value;
            RefreshResults();
        }

        private void BtnApplyFilters_Click(object sender, MouseButtonEventArgs e)
        {
            RefreshResults();
        }

        private void BtnResetFilters_Click(object sender, MouseButtonEventArgs e)
        {
            SliderMin.Value = 0;
            SliderMax.Value = 250;
            TxtSearch.Text = "";
            EnsureCityFilter();
            HighlightBsChip(_cityFilter);
            RefreshResults();
        }

        private void RebuildBsChips()
        {
            if (BsCityChips == null) return;
            BsCityChips.Children.Clear();

            var green = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F));
            var gray = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));

            foreach (string city in SortedCities)
            {
                bool active = city.Equals(_cityFilter, StringComparison.OrdinalIgnoreCase);
                var chip = new Border
                {
                    Style = (Style)FindResource(active ? "CityChipActive" : "CityChip"),
                    Cursor = Cursors.Hand,
                    Tag = city
                };
                chip.MouseLeftButtonDown += BsChip_Click;
                chip.Child = new TextBlock
                {
                    Text = city,
                    FontSize = 11,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? green : gray
                };
                BsCityChips.Children.Add(chip);
            }
        }

        private void BsChip_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { Tag: string city }) BS_Select(city);
        }

        private void HighlightBsChip(string? target)
        {
            var green = new SolidColorBrush(Color.FromRgb(0x16, 0x74, 0x3F));
            var gray = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));

            foreach (var child in BsCityChips.Children)
            {
                if (child is not Border chip) continue;
                bool active = target != null &&
                    string.Equals(chip.Tag as string, target, StringComparison.OrdinalIgnoreCase);
                chip.Style = (Style)FindResource(active ? "CityChipActive" : "CityChip");
                if (chip.Child is TextBlock text)
                {
                    text.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                    text.Foreground = active ? green : gray;
                }
            }
        }

        private void BS_Select(string city)
        {
            if (!HasCity(city)) return;
            _cityFilter = city;
            HighlightBsChip(city);
            TxtSearch.Text = city;
            RefreshResults();
        }
    }
}
