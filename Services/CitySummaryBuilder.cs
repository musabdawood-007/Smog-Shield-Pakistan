using System;
using System.Collections.Generic;
using System.Linq;
using SmogShield_Pakistan.Models;

namespace SmogShield_Pakistan.Services
{
    /// <summary>
    /// Single source of truth for city-level air-quality summaries.
    ///
    /// Aggregation contract (shared by Landing, Dashboard, Ranking, Compare and Settings):
    ///   * readings are grouped by city name, trimmed and compared case-insensitively;
    ///   * a city's primary value is the arithmetic mean of its FRESH station PM2.5 values
    ///     (fresh = observed within HawanamaService.FreshAfter);
    ///   * stale readings never mix into a fresh average. A city that only has stale readings
    ///     is reported with HasFreshData = false so the UI can label it explicitly;
    ///   * the mean is rounded to one decimal and that same rounded value is converted to
    ///     US AQI with HawanamaService.Pm25ToAqi, so every screen shows one number;
    ///   * station count, newest observation, source and freshness travel with the summary.
    /// </summary>
    public static class CitySummaryBuilder
    {
        /// <summary>Grouping/lookup key: trimmed city name, compared case-insensitively by callers.</summary>
        public static string NormalizeCity(string? city) => (city ?? "").Trim();

        /// <summary>Builds one summary per city that has at least one reading, ordered by city name.</summary>
        public static IReadOnlyList<CityAirQualitySummary> Build(IReadOnlyList<Reading>? readings)
        {
            var result = new List<CityAirQualitySummary>();
            if (readings is null || readings.Count == 0) return result;

            foreach (var group in readings
                .Where(r => r is not null && NormalizeCity(r.City).Length > 0)
                .GroupBy(r => NormalizeCity(r.City), StringComparer.OrdinalIgnoreCase))
            {
                var rows = group.ToList();
                var fresh = rows.Where(r => r.IsFresh).ToList();
                var eligible = fresh.Count > 0 ? fresh : rows;

                double pm25 = Math.Round(eligible.Average(r => r.Pm25), 1);

                result.Add(new CityAirQualitySummary
                {
                    City = NormalizeCity(rows[0].City),
                    HasFreshData = fresh.Count > 0,
                    Pm25 = pm25,
                    Aqi = (int)HawanamaService.Pm25ToAqi(pm25),
                    StationCount = eligible.Count,
                    FreshStationCount = fresh.Count,
                    StaleStationCount = rows.Count - fresh.Count,
                    NewestObservedAt = eligible.Max(r => r.ObservedAt),
                    Source = DominantSource(eligible),
                    StationLabel = StationLabelFor(eligible)
                });
            }

            return result
                .OrderBy(s => s.City, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Summary for one city, or null when the snapshot has no reading for it.</summary>
        public static CityAirQualitySummary? Find(
            IReadOnlyList<CityAirQualitySummary> summaries, string? city)
        {
            if (summaries is null || summaries.Count == 0) return null;
            string key = NormalizeCity(city);
            if (key.Length == 0) return null;

            foreach (var s in summaries)
                if (string.Equals(s.City, key, StringComparison.OrdinalIgnoreCase))
                    return s;

            return null;
        }

        /// <summary>
        /// Source/freshness label shown on city cards: LIVE, CACHED, OFFLINE, SAMPLE,
        /// STALE or NO DATA. One wording for every screen.
        /// </summary>
        public static string StateLabel(CityAirQualitySummary? summary, bool live)
        {
            if (summary is null || summary.StationCount == 0) return "NO DATA";
            if (string.Equals(summary.Source, "DATABASE", StringComparison.OrdinalIgnoreCase))
                return "OFFLINE";
            if (string.Equals(summary.Source, "SAMPLE", StringComparison.OrdinalIgnoreCase))
                return "SAMPLE";
            if (!summary.HasFreshData) return "STALE";
            return live ? "LIVE" : "CACHED";
        }

        private static string DominantSource(IReadOnlyList<Reading> rows) =>
            rows.GroupBy(r => r.Source ?? "", StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefault() ?? "";

        private static string StationLabelFor(IReadOnlyList<Reading> rows)
        {
            if (rows.Count == 1)
                return string.IsNullOrWhiteSpace(rows[0].Station)
                    ? "1 station"
                    : rows[0].Station;

            return $"{rows.Count} stations";
        }
    }
}
