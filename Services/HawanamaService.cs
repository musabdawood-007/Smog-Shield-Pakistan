using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SmogShield_Pakistan.Models;

namespace SmogShield_Pakistan.Services
{

    public static class HawanamaService
    {
        private const string BaseUrl = "https://hawanama-152782825429.asia-south1.run.app";

        public const string SourceAttribution =
            "Source: Hawanama (hawanama.org) · Pakistan Air Quality Initiative (PAQI) · CC BY 4.0";

        public enum DataSourceKind { Live, Cached, Offline }

        public sealed record CityInfo(
            string City, string Province, int StationCount, DateTime? LastUpdateUtc);

        public sealed record HourlyForecastRow(
            string City, int LeadHours, DateTime ValidTimeUtc, double Pm25,
            double Q75, double Q90, int Stations);

        public sealed record DailyForecastRow(
            string City, int LeadDays, DateTime TargetDate, double Pm25,
            double Q75, double Q90, int Stations, string Basis);

        public sealed record EstimateResult(
            string City, DateTime Date, double Pm25, string Model, bool Provisional,
            double Lat, double Lon);

        public sealed record CityCoverage(
            string City, string Province, int Stations, int Reporting,
            int Fresh, int HourlyPoints, DateTime? LatestUtc)
        {
            public bool RegularlyReporting => Fresh > 0 && HourlyPoints >= 12;
            public string Status => Stations == 0 ? "No station"
                : Reporting == 0 ? "No recent reading"
                : Fresh == 0 ? "Stale"
                : HourlyPoints >= 12 ? "Regular"
                : "Intermittent";
            public string AvailabilityText => $"{Reporting}/{Stations} stations reporting";
            public string FrequencyText => HourlyPoints == 0
                ? "no hourly data"
                : $"{HourlyPoints}/24 hourly readings";
            public string LatestText => LatestUtc is null
                ? "no reading"
                : $"{ToPkt(LatestUtc.Value):dd MMM HH:mm} PKT";
        }

        public sealed record ForecastSnapshot(
            string City,
            CityInfo? Info,
            Reading? Measured,
            EstimateResult? Estimate,
            DateTime? HourlyInitUtc,
            IReadOnlyList<HourlyForecastRow> Hourly,
            DateTime? DailyInitDate,
            IReadOnlyList<DailyForecastRow> Daily,
            string HourlyStatus,
            string DailyStatus,
            string EstimateStatus);

        public static readonly TimeSpan FreshAfter = TimeSpan.FromHours(2);

        public const int MaxCities = 49;

        private static readonly TimeSpan HistoryWindow = TimeSpan.FromHours(24);
        private static readonly TimeSpan ReadingsTtl = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan CatalogTtl = TimeSpan.FromMinutes(60);
        private static readonly TimeSpan ForecastTtl = TimeSpan.FromMinutes(60);
        private static readonly TimeSpan DailyForecastTtl = TimeSpan.FromHours(6);
        private static readonly TimeSpan EstimationTtl = TimeSpan.FromHours(6);

        private static volatile List<CityInfo> _cities = new();
        private static volatile Dictionary<string, StationInfo> _locations =
            new(StringComparer.OrdinalIgnoreCase);
        private static volatile List<Reading> _readings = new();
        private static volatile Dictionary<string, double[]> _citySeries =
            new(StringComparer.OrdinalIgnoreCase);
        private static volatile Dictionary<string, DateTime[]> _citySeriesTimes =
            new(StringComparer.OrdinalIgnoreCase);

        private static DateTime _citiesTime = DateTime.MinValue;
        private static DateTime _locationsTime = DateTime.MinValue;
        private static DateTime _cacheTime = DateTime.MinValue;
        private static DateTime _latestMeasurementUtc = DateTime.MinValue;

        private static readonly SemaphoreSlim _readingsLock = new(1, 1);
        private static readonly SemaphoreSlim _citiesLock = new(1, 1);
        private static readonly SemaphoreSlim _locationsLock = new(1, 1);

        private static readonly object _forecastGate = new();
        private static Task? _hourlyTask;
        private static Task? _dailyTask;
        private static volatile Dictionary<string, List<HourlyForecastRow>> _hourlyByCity =
            new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _hourlyInitUtc = DateTime.MinValue;
        private static DateTime _hourlyFetchedAt = DateTime.MinValue;

        private static volatile Dictionary<string, List<DailyForecastRow>> _dailyByCity =
            new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _dailyInitDate = DateTime.MinValue;
        private static DateTime _dailyFetchedAt = DateTime.MinValue;

        private sealed record EstimateCacheItem(EstimateResult Result, DateTime FetchedAt);
        private static readonly ConcurrentDictionary<string, EstimateCacheItem> _estimateCache =
            new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, Task<EstimateResult?>> _estimateInFlight =
            new(StringComparer.OrdinalIgnoreCase);

        private static CancellationTokenSource _fetchCts = new();

        public static DataSourceKind SourceKind { get; private set; } = DataSourceKind.Offline;
        public static bool IsLive => SourceKind == DataSourceKind.Live;
        public static bool IsSyncing { get; private set; }
        public static DateTime LastFetchTime => _cacheTime;
        public static DateTime LastFetchPkt => ToPkt(_cacheTime);
        public static string LastFetchPktText => _cacheTime == DateTime.MinValue
            ? "not synced yet"
            : $"{ToPkt(_cacheTime):HH:mm} PKT";
        public static DateTime? LatestMeasurementUtc => _latestMeasurementUtc == DateTime.MinValue
            ? null
            : _latestMeasurementUtc;

        public static string SourceLabel => SourceKind switch
        {
            DataSourceKind.Live => "  LIVE HAWANAMA",
            DataSourceKind.Cached => "  CACHED HAWANAMA DATA",
            _ => "  NO LIVE DATA"
        };

        public static int MeasuredCityCount => _readings
            .Select(r => r.City).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        public static int MeasuredStationCount => _readings.Count;

        public static int FreshStationCount =>
            _readings.Count(r => !r.IsStale);

        public static int StaleStationCount =>
            _readings.Count(r => r.IsStale);

        public static string ProvinceOf(string city)
        {
            var match = _cities.FirstOrDefault(c =>
                string.Equals(c.City, city, StringComparison.OrdinalIgnoreCase));
            return match?.Province ?? "Pakistan";
        }

        public static async Task<IReadOnlyList<CityCoverage>> GetCityCoverageAsync(
            CancellationToken ct = default)
        {
            await GetReadingsAsync(false, ct).ConfigureAwait(false);

            var cities = _locations.Values
                .Select(s => s.City)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (string city in _readings.Select(r => r.City))
                if (!cities.Contains(city, StringComparer.OrdinalIgnoreCase))
                    cities.Add(city);

            var byCity = _readings
                .GroupBy(r => r.City, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            var result = new List<CityCoverage>();
            foreach (string city in cities)
            {
                int stations = _locations.Values.Count(s =>
                    string.Equals(s.City, city, StringComparison.OrdinalIgnoreCase));

                byCity.TryGetValue(city, out var rows);
                int reporting = rows?.Count ?? 0;
                int fresh = rows?.Count(r => r.IsFresh) ?? 0;
                int hourly = _citySeriesTimes.TryGetValue(city, out var times) ? times.Length : 0;
                DateTime? latest = rows is { Count: > 0 } ? rows.Max(r => r.ObservedAt) : null;

                result.Add(new CityCoverage(
                    city, ProvinceOf(city), stations, reporting, fresh, hourly, latest));
            }

            return result
                .OrderByDescending(c => c.RegularlyReporting)
                .ThenByDescending(c => c.Fresh)
                .ThenBy(c => c.City, StringComparer.OrdinalIgnoreCase)
                .Take(MaxCities)
                .ToList();
        }

        public static async Task<List<Reading>> GetReadingsAsync(
            bool forceRefresh = false, CancellationToken ct = default)
        {
            if (!forceRefresh && _readings.Count > 0 &&
                DateTime.UtcNow - _cacheTime < ReadingsTtl)
                return new List<Reading>(_readings);

            await _readingsLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (!forceRefresh && _readings.Count > 0 &&
                    DateTime.UtcNow - _cacheTime < ReadingsTtl)
                    return new List<Reading>(_readings);

                IsSyncing = true;
                _fetchCts = new CancellationTokenSource();
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                    ct, _fetchCts.Token);

                var fetched = await FetchReadingsAsync(linked.Token).ConfigureAwait(false);

                if (fetched is { Count: > 0 })
                {
                    _readings = fetched;
                    _cacheTime = DateTime.UtcNow;
                    SourceKind = DataSourceKind.Live;
                }
                else if (_readings.Count > 0)
                {

                    SourceKind = DataSourceKind.Cached;
                }
                else
                {
                    _readings = new List<Reading>();
                    SourceKind = DataSourceKind.Offline;
                }

                return new List<Reading>(_readings);
            }
            finally
            {
                IsSyncing = false;
                _readingsLock.Release();
            }
        }

        private static async Task<List<Reading>?> FetchReadingsAsync(CancellationToken ct)
        {
            var citiesTask = EnsureCitiesAsync(ct);
            var locationsTask = EnsureLocationsAsync(ct);
            var rowsTask = FetchMeasurementRowsAsync(ct);

            await Task.WhenAll(citiesTask, locationsTask, rowsTask).ConfigureAwait(false);

            var rows = await rowsTask.ConfigureAwait(false);
            if (rows is null) return null;

            if (rows.Count > 0)
                _latestMeasurementUtc = rows.Max(r => r.DatetimeUtc);

            BuildCityHistory(rows);
            return BuildReadings(rows);
        }

        private static List<Reading> BuildReadings(List<MeasurementRow> rows)
        {
            var now = DateTime.UtcNow;
            var result = new List<Reading>();

            foreach (var group in rows.GroupBy(r => r.LocationId, StringComparer.OrdinalIgnoreCase))
            {
                var latest = group.OrderByDescending(r => r.DatetimeUtc).First();
                double ageHours = (now - latest.DatetimeUtc).TotalHours;

                if (ageHours < -1 || ageHours > HistoryWindow.TotalHours) continue;
                if (latest.Value <= 0) continue;

                _locations.TryGetValue(latest.LocationId, out var station);

                string city = !string.IsNullOrWhiteSpace(station?.City)
                    ? station!.City
                    : latest.City;
                if (string.IsNullOrWhiteSpace(city)) continue;

                string stationName = !string.IsNullOrWhiteSpace(station?.Name)
                    ? station!.Name
                    : latest.Station;

                double pm25 = Math.Round(latest.Value, 1);

                result.Add(new Reading
                {
                    Code = CodeFor(latest.LocationId, city),
                    City = city,
                    Station = string.IsNullOrWhiteSpace(stationName)
                        ? $"{city} · PAQI station"
                        : stationName,
                    Location = $"{city}, {ProvinceOf(city)}",
                    Pm25 = pm25,
                    Pm10 = 0,
                    Aqi = Pm25ToAqi(pm25),
                    ObservedAt = latest.DatetimeUtc,
                    Source = "HAWANAMA",
                    IsStale = ageHours > FreshAfter.TotalHours
                });
            }

            return result
                .OrderBy(r => r.City, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Station, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void BuildCityHistory(List<MeasurementRow> rows)
        {
            var cutoff = DateTime.UtcNow - HistoryWindow;
            var series = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            var times = new Dictionary<string, DateTime[]>(StringComparer.OrdinalIgnoreCase);

            foreach (var group in rows
                .Where(r => r.Value > 0 && r.DatetimeUtc >= cutoff)
                .GroupBy(CityOf, StringComparer.OrdinalIgnoreCase))
            {
                var buckets = group
                    .GroupBy(r => new DateTime(
                        r.DatetimeUtc.Year, r.DatetimeUtc.Month, r.DatetimeUtc.Day,
                        r.DatetimeUtc.Hour, 0, 0, DateTimeKind.Utc))
                    .Select(g => new
                    {
                        Hour = g.Key,
                        Value = Math.Round(g.Average(r => r.Value), 1)
                    })
                    .OrderBy(x => x.Hour)
                    .ToList();

                if (buckets.Count < 2) continue;

                if (buckets.Count > 24)
                    buckets = buckets.Skip(buckets.Count - 24).ToList();

                series[group.Key] = buckets.Select(b => b.Value).ToArray();
                times[group.Key] = buckets.Select(b => b.Hour).ToArray();
            }

            _citySeries = series;
            _citySeriesTimes = times;
        }

        public static async Task<double[]?> GetHourlyTrendAsync(
            string city, CancellationToken ct = default)
        {
            if (!_citySeries.TryGetValue(city, out var series) || series.Length < 2)
            {
                await GetReadingsAsync(false, ct).ConfigureAwait(false);
                if (!_citySeries.TryGetValue(city, out series) || series.Length < 2)
                    return null;
            }
            return (double[])series.Clone();
        }

        public static async Task<DateTime[]?> GetHourlyTrendTimesAsync(
            string city, CancellationToken ct = default)
        {
            if (!_citySeriesTimes.TryGetValue(city, out var times) || times.Length < 2)
            {
                await GetReadingsAsync(false, ct).ConfigureAwait(false);
                if (!_citySeriesTimes.TryGetValue(city, out times) || times.Length < 2)
                    return null;
            }
            return (DateTime[])times.Clone();
        }

        private static async Task EnsureCitiesAsync(CancellationToken ct)
        {
            if (_cities.Count > 0 && DateTime.UtcNow - _citiesTime < CatalogTtl) return;

            await _citiesLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (_cities.Count > 0 && DateTime.UtcNow - _citiesTime < CatalogTtl) return;

                var list = await FetchCitiesAsync(ct).ConfigureAwait(false);
                if (list.Count > 0)
                {
                    _cities = list;
                    _citiesTime = DateTime.UtcNow;
                }
            }
            finally
            {
                _citiesLock.Release();
            }
        }

        private static async Task<List<CityInfo>> FetchCitiesAsync(CancellationToken ct)
        {
            using var doc = await GetJsonAsync($"{BaseUrl}/api/v1/cities", ct).ConfigureAwait(false);
            if (doc is null) return new List<CityInfo>();

            try
            {
                if (!doc.RootElement.TryGetProperty("cities", out var array) ||
                    array.ValueKind != JsonValueKind.Array)
                    return new List<CityInfo>();

                var list = new List<CityInfo>();
                foreach (var row in array.EnumerateArray())
                {
                    string country = Str(row, "country");
                    if (!string.Equals(country, "Pakistan", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string name = Str(row, "name");
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    list.Add(new CityInfo(
                        name.Trim(),
                        Str(row, "state", "Pakistan"),
                        (int)Num(row, "station_count"),
                        ParseUtc(Str(row, "last_update"))));
                }

                return list
                    .GroupBy(c => c.City, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .OrderBy(c => c.City, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                return new List<CityInfo>();
            }
        }

        private static async Task EnsureLocationsAsync(CancellationToken ct)
        {
            if (_locations.Count > 0 && DateTime.UtcNow - _locationsTime < CatalogTtl) return;

            await _locationsLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (_locations.Count > 0 && DateTime.UtcNow - _locationsTime < CatalogTtl) return;

                var map = await FetchLocationsAsync(ct).ConfigureAwait(false);
                if (map.Count > 0)
                {
                    _locations = map;
                    _locationsTime = DateTime.UtcNow;
                }
            }
            finally
            {
                _locationsLock.Release();
            }
        }

        private static async Task<Dictionary<string, StationInfo>> FetchLocationsAsync(
            CancellationToken ct)
        {
            var map = new Dictionary<string, StationInfo>(StringComparer.OrdinalIgnoreCase);

            using var doc = await GetJsonAsync($"{BaseUrl}/api/v1/openaq/locations", ct)
                .ConfigureAwait(false);
            if (doc is null) return map;

            try
            {
                if (!doc.RootElement.TryGetProperty("results", out var array) ||
                    array.ValueKind != JsonValueKind.Array)
                    return map;

                foreach (var row in array.EnumerateArray())
                {
                    string country = Str(row, "country");
                    if (!string.Equals(country, "PK", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string id = Str(row, "location_id");
                    if (string.IsNullOrWhiteSpace(id)) continue;

                    map[id] = new StationInfo(
                        id,
                        Str(row, "location"),
                        Str(row, "city"),
                        Num(row, "lat"),
                        Num(row, "lon"),
                        Str(row, "timezone", "Asia/Karachi"),
                        Str(row, "provider", "PAQI"),
                        Str(row, "network", "PAQI"));
                }
            }
            catch
            {
                return new Dictionary<string, StationInfo>(StringComparer.OrdinalIgnoreCase);
            }

            return map;
        }

        private static async Task<List<MeasurementRow>?> FetchMeasurementRowsAsync(
            CancellationToken ct)
        {
            DateTime from = DateTime.UtcNow - HistoryWindow;
            string baseUrl = $"{BaseUrl}/api/v1/openaq/measurements" +
                             $"?datetime_from={from:yyyy-MM-ddTHH:mm:ssZ}&limit=1000";

            var rows = new List<MeasurementRow>();
            string? cursor = null;
            int pages = 0;

            do
            {
                string url = cursor is null
                    ? baseUrl
                    : baseUrl + "&cursor=" + Uri.EscapeDataString(cursor);

                using var doc = await GetJsonAsync(url, ct).ConfigureAwait(false);
                if (doc is null) return rows.Count > 0 ? rows : null;

                try
                {
                    if (!doc.RootElement.TryGetProperty("results", out var array) ||
                        array.ValueKind != JsonValueKind.Array)
                        return rows.Count > 0 ? rows : null;

                    foreach (var row in array.EnumerateArray())
                    {
                        string country = Str(row, "country");
                        if (!string.Equals(country, "PK", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string parameter = Str(row, "parameter");
                        if (!string.Equals(parameter, "pm25", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string id = Str(row, "location_id");
                        if (string.IsNullOrWhiteSpace(id)) continue;

                        var at = ParseUtc(Str(row, "datetime"));
                        if (at is null) continue;

                        rows.Add(new MeasurementRow(
                            id,
                            Str(row, "location"),
                            Str(row, "city"),
                            Num(row, "value"),
                            at.Value,
                            Num(row, "lat"),
                            Num(row, "lon")));
                    }

                    cursor = doc.RootElement.TryGetProperty("meta", out var meta) &&
                             meta.TryGetProperty("next_cursor", out var next) &&
                             next.ValueKind == JsonValueKind.String
                        ? next.GetString()
                        : null;
                }
                catch
                {
                    return rows.Count > 0 ? rows : null;
                }

                pages++;
            }
            while (!string.IsNullOrEmpty(cursor) && pages < 10);

            return rows;
        }

        public static async Task<ForecastSnapshot> GetForecastSnapshotAsync(
            string city, CancellationToken ct = default)
        {
            await GetReadingsAsync(false, ct).ConfigureAwait(false);

            var info = _cities.FirstOrDefault(c =>
                string.Equals(c.City, city, StringComparison.OrdinalIgnoreCase));
            var measured = _readings
                .Where(r => string.Equals(r.City, city, StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.IsStale)
                .ThenByDescending(r => r.ObservedAt)
                .FirstOrDefault();

            var hourlyTask = GetHourlyForecastAsync(city, ct);
            var dailyTask = GetDailyForecastAsync(city, ct);
            var estimateTask = GetEstimateAsync(city, ct);

            await Task.WhenAll(hourlyTask, dailyTask, estimateTask).ConfigureAwait(false);

            var hourly = await hourlyTask.ConfigureAwait(false);
            var daily = await dailyTask.ConfigureAwait(false);
            var estimate = await estimateTask.ConfigureAwait(false);

            return new ForecastSnapshot(
                city,
                info,
                measured,
                estimate,
                _hourlyInitUtc == DateTime.MinValue ? null : _hourlyInitUtc,
                hourly,
                _dailyInitDate == DateTime.MinValue ? null : _dailyInitDate,
                daily,
                hourly.Count > 0 ? "available" : "no hourly forecast",
                daily.Count > 0 ? "available" : "no daily forecast",
                estimate is not null ? "available" : "no estimate");
        }

        public static async Task<IReadOnlyList<HourlyForecastRow>> GetHourlyForecastAsync(
            string city, CancellationToken ct = default)
        {
            await EnsureHourlyForecastAsync(ct).ConfigureAwait(false);

            return _hourlyByCity.TryGetValue(city, out var rows)
                ? rows.OrderBy(r => r.LeadHours).ToList()
                : new List<HourlyForecastRow>();
        }

        private static async Task EnsureHourlyForecastAsync(CancellationToken ct)
        {
            if (_hourlyByCity.Count > 0 && DateTime.UtcNow - _hourlyFetchedAt < ForecastTtl)
                return;

            Task task;
            lock (_forecastGate)
            {
                if (_hourlyByCity.Count > 0 && DateTime.UtcNow - _hourlyFetchedAt < ForecastTtl)
                    return;
                task = _hourlyTask ??= FetchHourlyForecastAsync(ct);
            }

            try
            {
                await task.ConfigureAwait(false);
            }
            finally
            {
                lock (_forecastGate)
                    if (ReferenceEquals(_hourlyTask, task)) _hourlyTask = null;
            }
        }

        private static async Task FetchHourlyForecastAsync(CancellationToken ct)
        {
            using var doc = await GetJsonAsync(
                    $"{BaseUrl}/api/v1/open/forecast/hourly/latest?basis=model", ct)
                .ConfigureAwait(false);
            if (doc is null) return;

            try
            {
                var root = doc.RootElement;
                var init = ParseUtc(Str(root, "init_time"));

                if (!root.TryGetProperty("stations", out var stations) ||
                    stations.ValueKind != JsonValueKind.Array)
                    return;

                var map = new Dictionary<string, Dictionary<int, List<(double Pm, double Q75, double Q90, DateTime Valid)>>>(
                    StringComparer.OrdinalIgnoreCase);

                foreach (var station in stations.EnumerateArray())
                {
                    string city = Str(station, "city");
                    if (string.IsNullOrWhiteSpace(city)) continue;
                    if (!IsPakistaniCity(city)) continue;

                    if (!station.TryGetProperty("leads", out var leads) ||
                        leads.ValueKind != JsonValueKind.Array)
                        continue;

                    if (!map.TryGetValue(city, out var byLead))
                    {
                        byLead = new Dictionary<int, List<(double, double, double, DateTime)>>();
                        map[city] = byLead;
                    }

                    foreach (var lead in leads.EnumerateArray())
                    {
                        int leadHours = (int)Num(lead, "lead_hours");
                        double pm = Num(lead, "pm25");
                        var valid = ParseUtc(Str(lead, "valid_time"));
                        if (leadHours <= 0 || pm <= 0 || valid is null) continue;

                        if (!byLead.TryGetValue(leadHours, out var bucket))
                        {
                            bucket = new List<(double, double, double, DateTime)>();
                            byLead[leadHours] = bucket;
                        }
                        bucket.Add((pm, Num(lead, "q75"), Num(lead, "q90"), valid.Value));
                    }
                }

                var result = new Dictionary<string, List<HourlyForecastRow>>(
                    StringComparer.OrdinalIgnoreCase);

                foreach (var cityPair in map)
                {
                    var rows = new List<HourlyForecastRow>();
                    foreach (var leadPair in cityPair.Value.OrderBy(p => p.Key))
                    {
                        var bucket = leadPair.Value;
                        if (bucket.Count == 0) continue;

                        rows.Add(new HourlyForecastRow(
                            cityPair.Key,
                            leadPair.Key,
                            bucket[0].Valid,
                            Math.Round(bucket.Average(b => b.Pm), 1),
                            Math.Round(bucket.Average(b => b.Q75), 1),
                            Math.Round(bucket.Average(b => b.Q90), 1),
                            bucket.Count));
                    }

                    if (rows.Count > 0) result[cityPair.Key] = rows;
                }

                _hourlyByCity = result;
                _hourlyInitUtc = init ?? DateTime.MinValue;
                _hourlyFetchedAt = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                AppLog.Warn("Hawanama: hourly forecast could not be fetched", ex);
            }
        }

        public static async Task<IReadOnlyList<DailyForecastRow>> GetDailyForecastAsync(
            string city, CancellationToken ct = default)
        {
            await EnsureDailyForecastAsync(ct).ConfigureAwait(false);

            return _dailyByCity.TryGetValue(city, out var rows)
                ? rows.OrderBy(r => r.LeadDays).ToList()
                : new List<DailyForecastRow>();
        }

        private static async Task EnsureDailyForecastAsync(CancellationToken ct)
        {
            if (_dailyByCity.Count > 0 && DateTime.UtcNow - _dailyFetchedAt < DailyForecastTtl)
                return;

            Task task;
            lock (_forecastGate)
            {
                if (_dailyByCity.Count > 0 && DateTime.UtcNow - _dailyFetchedAt < DailyForecastTtl)
                    return;
                task = _dailyTask ??= FetchDailyForecastAsync(ct);
            }

            try
            {
                await task.ConfigureAwait(false);
            }
            finally
            {
                lock (_forecastGate)
                    if (ReferenceEquals(_dailyTask, task)) _dailyTask = null;
            }
        }

        private static async Task FetchDailyForecastAsync(CancellationToken ct)
        {
            using var datesDoc = await GetJsonAsync(
                    $"{BaseUrl}/api/v1/open/forecast/daily/dates", ct)
                .ConfigureAwait(false);
            if (datesDoc is null) return;

            string? date = null;
            try
            {
                if (datesDoc.RootElement.TryGetProperty("dates", out var dates) &&
                    dates.ValueKind == JsonValueKind.Array)
                    date = dates.EnumerateArray()
                        .Where(d => d.ValueKind == JsonValueKind.String)
                        .Select(d => d.GetString())
                        .LastOrDefault();
            }
            catch { }

            if (string.IsNullOrWhiteSpace(date)) return;

            using var doc = await GetJsonAsync(
                    $"{BaseUrl}/api/v1/open/forecast/daily/{date}?basis=model", ct)
                .ConfigureAwait(false);
            if (doc is null) return;

            try
            {
                if (!doc.RootElement.TryGetProperty("forecasts", out var forecasts) ||
                    forecasts.ValueKind != JsonValueKind.Array)
                    return;

                var map = new Dictionary<string, Dictionary<int, List<(double Pm, double Q75, double Q90, DateTime Target, string Basis)>>>(
                    StringComparer.OrdinalIgnoreCase);

                foreach (var row in forecasts.EnumerateArray())
                {
                    string city = Str(row, "city_name");
                    if (string.IsNullOrWhiteSpace(city)) continue;
                    if (!IsPakistaniCity(city)) continue;

                    int leadDays = (int)Num(row, "lead_days");
                    double pm = Num(row, "pm25_forecast");
                    var target = ParseDate(Str(row, "target_date"));
                    if (leadDays <= 0 || pm <= 0 || target is null) continue;

                    if (!map.TryGetValue(city, out var byLead))
                    {
                        byLead = new Dictionary<int, List<(double, double, double, DateTime, string)>>();
                        map[city] = byLead;
                    }

                    if (!byLead.TryGetValue(leadDays, out var bucket))
                    {
                        bucket = new List<(double, double, double, DateTime, string)>();
                        byLead[leadDays] = bucket;
                    }

                    bucket.Add((
                        pm,
                        Num(row, "pm25_q75"),
                        Num(row, "pm25_q90"),
                        target.Value,
                        Str(row, "forecast_basis", "model")));
                }

                var result = new Dictionary<string, List<DailyForecastRow>>(
                    StringComparer.OrdinalIgnoreCase);

                foreach (var cityPair in map)
                {
                    var rows = new List<DailyForecastRow>();
                    foreach (var leadPair in cityPair.Value.OrderBy(p => p.Key))
                    {
                        var bucket = leadPair.Value;
                        if (bucket.Count == 0) continue;

                        rows.Add(new DailyForecastRow(
                            cityPair.Key,
                            leadPair.Key,
                            bucket[0].Target,
                            Math.Round(bucket.Average(b => b.Pm), 1),
                            Math.Round(bucket.Average(b => b.Q75), 1),
                            Math.Round(bucket.Average(b => b.Q90), 1),
                            bucket.Count,
                            bucket[0].Basis));
                    }

                    if (rows.Count > 0) result[cityPair.Key] = rows;
                }

                _dailyByCity = result;
                _dailyFetchedAt = DateTime.UtcNow;
                _dailyInitDate = ParseDate(date) ?? DateTime.MinValue;
            }
            catch (Exception ex)
            {
                AppLog.Warn("Hawanama: daily forecast could not be fetched", ex);
            }
        }

        public static async Task<EstimateResult?> GetEstimateAsync(
            string city, CancellationToken ct = default)
        {
            var center = GetCityCenter(city);
            if (center is null) return null;

            string key = $"{city}|{center.Value.Lat:0.###}|{center.Value.Lon:0.###}";

            if (_estimateCache.TryGetValue(key, out var cached) &&
                DateTime.UtcNow - cached.FetchedAt < EstimationTtl)
                return cached.Result;

            if (_estimateInFlight.TryGetValue(key, out var running))
                return await running.ConfigureAwait(false);

            var task = FetchEstimateAsync(city, center.Value.Lat, center.Value.Lon, key, ct);
            _estimateInFlight[key] = task;
            try
            {
                return await task.ConfigureAwait(false);
            }
            finally
            {
                _estimateInFlight.TryRemove(key, out _);
            }
        }

        private static async Task<EstimateResult?> FetchEstimateAsync(
            string city, double lat, double lon, string key, CancellationToken ct)
        {
            using var datesDoc = await GetJsonAsync(
                    $"{BaseUrl}/api/v1/open/estimation/dates", ct)
                .ConfigureAwait(false);
            if (datesDoc is null) return null;

            string? date = null;
            try
            {
                if (datesDoc.RootElement.TryGetProperty("dates", out var dates) &&
                    dates.ValueKind == JsonValueKind.Array)
                    date = dates.EnumerateArray()
                        .Where(d => d.ValueKind == JsonValueKind.String)
                        .Select(d => d.GetString())
                        .LastOrDefault();
            }
            catch { }

            if (string.IsNullOrWhiteSpace(date)) return null;

            var inv = CultureInfo.InvariantCulture;
            using var doc = await GetJsonAsync(
                    $"{BaseUrl}/api/v1/open/estimation/{date}/point" +
                    $"?lat={lat.ToString("0.####", inv)}&lon={lon.ToString("0.####", inv)}", ct)
                .ConfigureAwait(false);
            if (doc is null) return null;

            try
            {
                double pm = Num(doc.RootElement, "pm25");
                if (pm <= 0) return null;

                var result = new EstimateResult(
                    city,
                    ParseDate(Str(doc.RootElement, "date")) ?? ParseDate(date)!.Value,
                    Math.Round(pm, 1),
                    Str(doc.RootElement, "model", "support_aware"),
                    doc.RootElement.TryGetProperty("provisional", out var p) &&
                    p.ValueKind == JsonValueKind.True,
                    lat,
                    lon);

                _estimateCache[key] = new EstimateCacheItem(result, DateTime.UtcNow);
                return result;
            }
            catch
            {
                return null;
            }
        }

        private static (double Lat, double Lon)? GetCityCenter(string city)
        {
            var stations = _locations.Values
                .Where(s => string.Equals(s.City, city, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (stations.Count == 0) return null;

            return (stations.Average(s => s.Lat), stations.Average(s => s.Lon));
        }

        public static void ClearCache()
        {
            _readings = new List<Reading>();
            _cacheTime = DateTime.MinValue;
            _latestMeasurementUtc = DateTime.MinValue;
            _citySeries = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            _citySeriesTimes = new Dictionary<string, DateTime[]>(StringComparer.OrdinalIgnoreCase);
            _cities = new List<CityInfo>();
            _citiesTime = DateTime.MinValue;
            _locations = new Dictionary<string, StationInfo>(StringComparer.OrdinalIgnoreCase);
            _locationsTime = DateTime.MinValue;
            _hourlyByCity = new Dictionary<string, List<HourlyForecastRow>>(StringComparer.OrdinalIgnoreCase);
            _hourlyFetchedAt = DateTime.MinValue;
            _hourlyInitUtc = DateTime.MinValue;
            _dailyByCity = new Dictionary<string, List<DailyForecastRow>>(StringComparer.OrdinalIgnoreCase);
            _dailyFetchedAt = DateTime.MinValue;
            _dailyInitDate = DateTime.MinValue;
            _estimateCache.Clear();
            SourceKind = DataSourceKind.Offline;
            IsSyncing = false;
        }

        public static void CancelPending()
        {
            try { _fetchCts.Cancel(); } catch { }
        }

        private const int MaxRequestsPerMinute = 60;
        private const int MaxConcurrentRequests = 4;

        private static readonly HttpClient Http = CreateHttpClient();
        private static readonly Queue<DateTime> RequestTimes = new();
        private static readonly object RequestLock = new();
        private static readonly SemaphoreSlim Concurrent = new(MaxConcurrentRequests, MaxConcurrentRequests);

        public static int LastHttpStatus { get; private set; }
        public static string LastError { get; private set; } = "";

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
            client.DefaultRequestHeaders.Add("Accept", "application/json");
            client.DefaultRequestHeaders.Add("User-Agent", "SmogShield-Pakistan/2.1 (Hawanama open data)");
            return client;
        }

        private static async Task<bool> ThrottleAsync(CancellationToken ct)
        {
            while (true)
            {
                TimeSpan wait;
                lock (RequestLock)
                {
                    var now = DateTime.UtcNow;
                    while (RequestTimes.Count > 0 &&
                           now - RequestTimes.Peek() >= TimeSpan.FromMinutes(1))
                        RequestTimes.Dequeue();

                    if (RequestTimes.Count < MaxRequestsPerMinute)
                    {
                        RequestTimes.Enqueue(now);
                        return true;
                    }

                    wait = TimeSpan.FromMinutes(1) - (now - RequestTimes.Peek()) +
                           TimeSpan.FromMilliseconds(50);
                    if (wait < TimeSpan.FromMilliseconds(50))
                        wait = TimeSpan.FromMilliseconds(50);
                }

                await Task.Delay(wait, ct).ConfigureAwait(false);
            }
        }

        private static async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct)
        {
            await Concurrent.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (!await ThrottleAsync(ct).ConfigureAwait(false)) return null;

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        using var response = await Http.GetAsync(url, ct).ConfigureAwait(false);
                        LastHttpStatus = (int)response.StatusCode;

                        if (response.StatusCode == HttpStatusCode.TooManyRequests)
                        {
                            LastError = "HTTP 429 rate limited";
                            if (attempt == 0)
                            {
                                await Task.Delay(2500, ct).ConfigureAwait(false);
                                continue;
                            }
                            return null;
                        }

                        if ((int)response.StatusCode >= 500 && attempt == 0)
                        {
                            LastError = $"HTTP {(int)response.StatusCode}";
                            await Task.Delay(1200, ct).ConfigureAwait(false);
                            continue;
                        }

                        if (!response.IsSuccessStatusCode)
                        {
                            LastError = $"HTTP {(int)response.StatusCode}";
                            return null;
                        }

                        string body = await response.Content.ReadAsStringAsync(ct)
                            .ConfigureAwait(false);
                        LastError = "";
                        return JsonDocument.Parse(body);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.Message;
                        if (attempt == 0)
                        {
                            await Task.Delay(800, ct).ConfigureAwait(false);
                            continue;
                        }
                        return null;
                    }
                }

                return null;
            }
            finally
            {
                Concurrent.Release();
            }
        }

        private static bool IsPakistaniCity(string city)
        {
            if (_cities.Count == 0) return true;
            return _cities.Any(c =>
                string.Equals(c.City, city, StringComparison.OrdinalIgnoreCase));
        }

        private static string CityOf(MeasurementRow row)
        {
            if (_locations.TryGetValue(row.LocationId, out var station) &&
                !string.IsNullOrWhiteSpace(station.City))
                return station.City;
            return row.City;
        }

        private static string CodeFor(string locationId, string city)
        {
            string prefix = city.Length >= 3
                ? city.Substring(0, 3).ToUpperInvariant()
                : city.ToUpperInvariant();
            string hash = locationId.Length >= 4
                ? locationId.Substring(0, 4).ToUpperInvariant()
                : locationId.ToUpperInvariant();
            return $"{prefix}-{hash}";
        }

        private static string Str(JsonElement parent, string name, string fallback = "")
        {
            if (!parent.TryGetProperty(name, out var prop)) return fallback;
            return prop.ValueKind switch
            {
                JsonValueKind.String => prop.GetString() ?? fallback,
                JsonValueKind.Number => prop.ToString(),
                _ => fallback
            };
        }

        private static double Num(JsonElement parent, string name, double fallback = 0)
        {
            if (!parent.TryGetProperty(name, out var prop)) return fallback;

            if (prop.ValueKind == JsonValueKind.Number)
                return prop.GetDouble();

            if (prop.ValueKind == JsonValueKind.String &&
                double.TryParse(prop.GetString(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var parsed))
                return parsed;

            return fallback;
        }

        private static DateTime? ParseUtc(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;

            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var dto))
                return dto.UtcDateTime;

            if (DateTime.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var dt))
                return DateTime.SpecifyKind(dt, DateTimeKind.Utc);

            return null;
        }

        private static DateTime? ParseDate(string? value) =>
            DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var dt)
                ? DateTime.SpecifyKind(dt.Date, DateTimeKind.Utc)
                : null;

        public static DateTime ToPkt(DateTime utc)
        {
            if (utc == DateTime.MinValue) return DateTime.MinValue;
            var u = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
            return DateTime.SpecifyKind(u.AddHours(5), DateTimeKind.Unspecified);
        }

        public static double Pm25ToAqi(double pm25)
        {
            if (pm25 <= 12.0) return Math.Round((50.0 / 12.0) * pm25);
            if (pm25 <= 35.4) return Math.Round(((100.0 - 50.0) / (35.4 - 12.0)) * (pm25 - 12.0) + 50.0);
            if (pm25 <= 55.4) return Math.Round(((150.0 - 100.0) / (55.4 - 35.4)) * (pm25 - 35.4) + 100.0);
            if (pm25 <= 150.4) return Math.Round(((200.0 - 150.0) / (150.4 - 55.4)) * (pm25 - 55.4) + 150.0);
            if (pm25 <= 250.4) return Math.Round(((300.0 - 200.0) / (250.4 - 150.4)) * (pm25 - 150.4) + 200.0);
            return Math.Round(((500.0 - 300.0) / (500.0 - 250.4)) * (pm25 - 250.4) + 300.0);
        }

        /// <summary>
        /// Inverse of <see cref="Pm25ToAqi"/>: the PM2.5 concentration (µg/m³) whose US AQI
        /// band midpoint is the given index. Used when the Settings alert limit is typed in AQI.
        /// </summary>
        public static double AqiToPm25(double aqi)
        {
            if (aqi <= 50) return aqi * (12.0 / 50.0);
            if (aqi <= 100) return (aqi - 50.0) * (35.4 - 12.0) / 50.0 + 12.0;
            if (aqi <= 150) return (aqi - 100.0) * (55.4 - 35.4) / 50.0 + 35.4;
            if (aqi <= 200) return (aqi - 150.0) * (150.4 - 55.4) / 50.0 + 55.4;
            if (aqi <= 300) return (aqi - 200.0) * (250.4 - 150.4) / 100.0 + 150.4;
            return (aqi - 300.0) * (500.0 - 250.4) / 200.0 + 250.4;
        }

        /// <summary>US AQI band name for an index value. One definition for every screen.</summary>
        public static string AqiCategory(int aqi) => aqi switch
        {
            <= 50 => "Good",
            <= 100 => "Moderate",
            <= 150 => "Unhealthy (sensitive)",
            <= 200 => "Unhealthy",
            <= 300 => "Very unhealthy",
            _ => "Hazardous"
        };

        /// <summary>US EPA PM2.5 concentration band (µg/m³) for the raw value.</summary>
        public static string PmCategory(double pm25) => pm25 switch
        {
            <= 12.0 => "Good",
            <= 35.4 => "Moderate",
            <= 55.4 => "Unhealthy (sensitive)",
            <= 150.4 => "Unhealthy",
            <= 250.4 => "Very unhealthy",
            _ => "Hazardous"
        };

        private sealed record StationInfo(
            string Id, string Name, string City, double Lat, double Lon,
            string Timezone, string Provider, string Network);

        private sealed record MeasurementRow(
            string LocationId, string Station, string City, double Value,
            DateTime DatetimeUtc, double Lat, double Lon);
    }
}
