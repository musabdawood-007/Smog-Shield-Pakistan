using System;

namespace SmogShield_Pakistan.Models
{
    /// <summary>
    /// One city's agreed air-quality summary: the single definition every screen displays.
    /// Built by <c>Services.CitySummaryBuilder</c> so Landing, Dashboard, Ranking, Compare and
    /// Settings can never disagree about a city's value.
    /// </summary>
    public sealed class CityAirQualitySummary
    {
        /// <summary>City name as reported by the data source (trimmed).</summary>
        public string City { get; init; } = "";

        /// <summary>
        /// True when the value comes from fresh station readings. False means only stale
        /// readings exist for this city, so the UI must label the value instead of showing
        /// it as current.
        /// </summary>
        public bool HasFreshData { get; init; }

        /// <summary>Arithmetic mean of the eligible station PM2.5 values, rounded to 1 decimal (µg/m³).</summary>
        public double Pm25 { get; init; }

        /// <summary>US AQI converted from <see cref="Pm25"/> with HawanamaService.Pm25ToAqi.</summary>
        public int Aqi { get; init; }

        /// <summary>Number of station readings that went into <see cref="Pm25"/>.</summary>
        public int StationCount { get; init; }

        /// <summary>Station readings observed within the freshness window.</summary>
        public int FreshStationCount { get; init; }

        /// <summary>Station readings older than the freshness window (never mixed into a fresh average).</summary>
        public int StaleStationCount { get; init; }

        /// <summary>Newest observation time behind the value (UTC). Null when no reading exists.</summary>
        public DateTime? NewestObservedAt { get; init; }

        /// <summary>Origin of the readings used (HAWANAMA, DATABASE, SAMPLE).</summary>
        public string Source { get; init; } = "";

        /// <summary>How the contributing stations are described on screen.</summary>
        public string StationLabel { get; init; } = "";

        /// <summary>True when a value exists but only stale readings support it.</summary>
        public bool IsStaleOnly => !HasFreshData && StationCount > 0;
    }
}
