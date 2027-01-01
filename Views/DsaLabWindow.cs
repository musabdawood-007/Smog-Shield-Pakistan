using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmogShield_Pakistan.DSA.Heaps;
using SmogShield_Pakistan.DSA.Trees;
using SmogShield_Pakistan.Models;
using SmogShield_Pakistan.Services;

namespace SmogShield_Pakistan.Views
{
    /// <summary>
    /// DSA Lab: shows the Heap, the Trees (plain BST vs AVL) and the Graph (BFS / DFS) working
    /// on the same live data the app uses. Opened from Settings. Built in code, no XAML.
    /// </summary>
    public sealed class DsaLabWindow : Window
    {
        private readonly TextBox _heapOutput = MakeOutput();
        private readonly TextBox _treeOutput = MakeOutput();
        private readonly TextBox _graphOutput = MakeOutput();

        private readonly TextBox _rangeMin = new() { Text = "0", Width = 70, Margin = new Thickness(6, 0, 12, 0) };
        private readonly TextBox _rangeMax = new() { Text = "150", Width = 70, Margin = new Thickness(6, 0, 12, 0) };
        private readonly ComboBox _fromCity = new() { Width = 150, Margin = new Thickness(6, 0, 12, 0) };
        private readonly ComboBox _toCity = new() { Width = 150, Margin = new Thickness(6, 0, 12, 0) };

        private List<Reading> _pool = new();
        private List<(string City, double Pm25)> _cities = new();

        public DsaLabWindow()
        {
            Title = "SmogShield · DSA Lab";
            Width = 900;
            Height = 640;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = new FontFamily("Segoe UI");
            Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF7, 0xF5));

            var cityNames = CityGraph.AllCities();
            _fromCity.ItemsSource = cityNames;
            _toCity.ItemsSource = cityNames;
            _fromCity.SelectedItem = cityNames.Contains("Karachi") ? "Karachi" : cityNames.FirstOrDefault();
            _toCity.SelectedItem = cityNames.Contains("Lahore") ? "Lahore" : cityNames.FirstOrDefault();

            var tabs = new TabControl { Margin = new Thickness(12) };
            tabs.Items.Add(new TabItem { Header = "Heap · Priority Queue", Content = _heapOutput });
            tabs.Items.Add(new TabItem { Header = "Tree · BST vs AVL", Content = BuildTreeTab() });
            tabs.Items.Add(new TabItem { Header = "Graph · BFS / DFS", Content = BuildGraphTab() });
            Content = tabs;

            _heapOutput.Text = "Loading readings…";
            _treeOutput.Text = "Loading readings…";
            ShowGraph();

            Loaded += async (_, _) => await LoadDataAsync();
        }

        private static TextBox MakeOutput() => new()
        {
            IsReadOnly = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12.5,
            Padding = new Thickness(12),
            BorderThickness = new Thickness(0),
            Background = Brushes.White,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        private static Button MakeButton(string text, RoutedEventHandler onClick)
        {
            var button = new Button { Content = text, Padding = new Thickness(16, 5, 16, 5), MinWidth = 90 };
            button.Click += onClick;
            return button;
        }

        private static TextBlock Label(string text) =>
            new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

        private UIElement BuildTreeTab()
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10) };
            bar.Children.Add(Label("Range query  PM2.5 from"));
            bar.Children.Add(_rangeMin);
            bar.Children.Add(Label("to"));
            bar.Children.Add(_rangeMax);
            bar.Children.Add(MakeButton("Run", (_, _) => ShowTrees()));

            var panel = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(bar, Dock.Top);
            panel.Children.Add(bar);
            panel.Children.Add(_treeOutput);
            return panel;
        }

        private UIElement BuildGraphTab()
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10) };
            bar.Children.Add(Label("From"));
            bar.Children.Add(_fromCity);
            bar.Children.Add(Label("To"));
            bar.Children.Add(_toCity);
            bar.Children.Add(MakeButton("Explore", (_, _) => ShowGraph()));

            var panel = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(bar, Dock.Top);
            panel.Children.Add(bar);
            panel.Children.Add(_graphOutput);
            return panel;
        }

        private async System.Threading.Tasks.Task LoadDataAsync()
        {
            try
            {
                var readings = await HawanamaService.GetReadingsAsync();
                var fresh = readings.Where(r => r.IsFresh).ToList();
                _pool = fresh.Count > 0 ? fresh : readings;

                // Same shared city summary as the main screens: mean PM2.5 of a city's fresh
                // stations rounded to 1 dp, so this lab never disagrees with the Dashboard.
                _cities = Services.CitySummaryBuilder.Build(readings)
                    .Select(s => (City: s.City, Pm25: s.Pm25))
                    .ToList();
            }
            catch (Exception ex)
            {
                Services.AppLog.Warn("DSA lab: readings could not be loaded", ex);
                _pool = new List<Reading>();
                _cities = new List<(string City, double Pm25)>();
            }

            ShowHeap();
            ShowTrees();
        }

        // ------------------------------------------------------------------ Heap
        private void ShowHeap()
        {
            if (_pool.Count == 0)
            {
                _heapOutput.Text = "No readings available right now.";
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"HEAP / PRIORITY QUEUE   ({_pool.Count} stations)");
            sb.AppendLine(new string('─', 64));
            sb.AppendLine();
            sb.AppendLine("Top 5 most polluted stations - HeapSelect.TopK, O(n log k):");
            int rank = 1;
            foreach (var r in HeapSelect.TopK(_pool, 5, x => x.Pm25))
                sb.AppendLine($"  {rank++}. {Trim(r.Station, 28),-28} {Trim(r.City, 14),-14} {r.Pm25,7:0.0} µg/m³");

            sb.AppendLine();
            sb.AppendLine("Priority queue - max-heap, Pop() always returns the worst station, O(log n):");
            var heap = new BinaryHeap<Reading>((a, b) => b.Pm25.CompareTo(a.Pm25));
            foreach (var r in _pool) heap.Push(r);

            for (int i = 1; i <= 10 && !heap.IsEmpty; i++)
            {
                var r = heap.Pop()!;
                sb.AppendLine($"  pop #{i,-2} {Trim(r.Station, 28),-28} {r.Pm25,7:0.0}   (heap size now {heap.Count})");
            }

            sb.AppendLine();
            sb.AppendLine("Why a heap? The Dashboard needs only the top few stations; a heap of size k avoids sorting all n.");
            _heapOutput.Text = sb.ToString();
        }

        // ------------------------------------------------------------------ Trees
        private void ShowTrees()
        {
            if (_cities.Count == 0)
            {
                _treeOutput.Text = "No readings available right now.";
                return;
            }

            // Sorted input is the worst case for a plain BST.
            var ascending = _cities.OrderBy(c => c.Pm25).ToList();
            var bst = new BinarySearchTree<double, string>();
            var avl = new AvlTree<double, string>();
            foreach (var (city, pm25) in ascending)
            {
                bst.Insert(pm25, city);
                avl.Insert(pm25, city);
            }

            var sb = new StringBuilder();
            sb.AppendLine($"TREES   ({ascending.Count} cities keyed by PM2.5, inserted lowest to highest)");
            sb.AppendLine(new string('─', 64));
            sb.AppendLine();
            sb.AppendLine($"  Plain BST height : {bst.Height,3}    <- sorted input makes it a linked list (O(n))");
            sb.AppendLine($"  AVL tree height  : {avl.Height,3}    <- rotations keep it about log2(n) (O(log n))");
            sb.AppendLine();

            if (avl.TryGetMin(out var lowest) && avl.TryGetMax(out var highest))
            {
                sb.AppendLine($"  Lowest  city (leftmost node)  : {lowest}");
                sb.AppendLine($"  Highest city (rightmost node) : {highest}");
            }

            sb.AppendLine();
            sb.AppendLine("In-order traversal (left, node, right) = sorted by PM2.5:");
            foreach (var kv in avl.InOrder().Take(12))
                sb.AppendLine($"  {kv.Key,7:0.0}  {kv.Value}");

            sb.AppendLine();
            sb.AppendLine("Pre-order of the plain BST (first 8):  " +
                string.Join(", ", bst.PreOrder().Take(8).Select(kv => kv.Value)));
            sb.AppendLine("Post-order of the plain BST (first 8): " +
                string.Join(", ", bst.PostOrder().Take(8).Select(kv => kv.Value)));

            sb.AppendLine();
            if (double.TryParse(_rangeMin.Text, out double lo) && double.TryParse(_rangeMax.Text, out double hi))
            {
                var inRange = avl.Range(lo, hi);
                sb.AppendLine($"Range query {lo:0.#} to {hi:0.#} µg/m³ - AVL Range(), O(log n + k): {inRange.Count} cities");
                foreach (var city in inRange) sb.AppendLine($"  {city}");
            }
            else
            {
                sb.AppendLine("Enter two numbers for the range query.");
            }

            _treeOutput.Text = sb.ToString();
        }

        // ------------------------------------------------------------------ Graph
        private void ShowGraph()
        {
            string? from = _fromCity.SelectedItem as string;
            string? to = _toCity.SelectedItem as string;
            if (from is null || to is null)
            {
                _graphOutput.Text = "Pick two cities.";
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("GRAPH   (cities joined by major highways, adjacency list)");
            sb.AppendLine(new string('─', 64));
            sb.AppendLine();

            sb.AppendLine($"Breadth-first from {from} (queue) - nearest cities first:");
            foreach (var (city, hops) in CityGraph.BreadthFirst(from))
                sb.AppendLine($"  {hops} hop{(hops == 1 ? " " : "s")}  {city}");

            sb.AppendLine();
            sb.AppendLine($"Depth-first from {from} (stack):");
            sb.AppendLine("  " + string.Join(" → ", CityGraph.DepthFirst(from)));

            sb.AppendLine();
            var route = CityGraph.Route(from, to);
            sb.AppendLine(route.Count == 0
                ? $"Shortest route {from} → {to}: no connection"
                : $"Shortest route {from} → {to} ({route.Count - 1} hops): {string.Join(" → ", route)}");

            _graphOutput.Text = sb.ToString();
        }

        private static string Trim(string text, int max) =>
            text.Length <= max ? text : text.Substring(0, max - 1) + "…";
    }
}
