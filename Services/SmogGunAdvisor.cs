using System;
using System.Collections.Generic;
using SmogShield_Pakistan.DSA.Heaps;

namespace SmogShield_Pakistan.Services
{
    /// <summary>
    /// Smog-gun deployment advisory.
    ///
    /// The trigger is the SAME rule the rest of the app flags with: a city's PM2.5 must be
    /// greater than <see cref="AppSettings.Threshold"/> - the "High Pollution Alert Limit"
    /// the user edits on the Settings screen. Nothing here is hard-coded, so the Settings
    /// limit, the Dashboard/Station flags and this advisory can never disagree.
    ///
    /// The deployment shortlist is the top <see cref="MaxDeployments"/> most polluted of those
    /// cities, picked with our max-heap (HeapSelect.TopK) in O(n log k) - no full sort needed.
    /// US AQI is only ever a display value, derived from PM2.5 with HawanamaService.Pm25ToAqi.
    /// </summary>
    public static class SmogGunAdvisor
    {
        /// <summary>How many cities the advisory shortlists (max-heap TopK).</summary>
        public const int MaxDeployments = 5;

        /// <summary>The PM2.5 limit in µg/m³ that triggers the advisory - live from Settings.</summary>
        public static int Pm25Limit => AppSettings.Threshold;

        /// <summary>US AQI equivalent of the current limit, for labels only.</summary>
        public static int LimitAqi => (int)HawanamaService.Pm25ToAqi(AppSettings.Threshold);

        /// <summary>Rule as shown in the UI: "PM2.5 > 200 µg/m³".</summary>
        public static string RuleText => $"PM2.5 > {AppSettings.Threshold} µg/m³";

        /// <summary>US AQI for a PM2.5 reading - the one formula used everywhere.</summary>
        public static int Aqi(double pm25) => (int)HawanamaService.Pm25ToAqi(pm25);

        /// <summary>True when the reading is above the current Settings alert limit.</summary>
        public static bool ShouldDeploy(double pm25) => pm25 > AppSettings.Threshold;

        /// <summary>
        /// Cities that crossed the limit, most urgent first.
        /// Selection is a max-heap TopK over the flagged set: O(n log k).
        /// </summary>
        public static List<T> Shortlist<T>(IEnumerable<T> source, Func<T, double> pm25, int max = MaxDeployments)
        {
            var flagged = new List<T>();
            foreach (var item in source)
                if (ShouldDeploy(pm25(item)))
                    flagged.Add(item);

            return HeapSelect.TopK(flagged, max, pm25);
        }

        /// <summary>How many cities in the snapshot are above the current Settings alert limit.</summary>
        public static int CountFlagged<T>(IEnumerable<T> source, Func<T, double> pm25)
        {
            int n = 0;
            foreach (var item in source)
                if (ShouldDeploy(pm25(item)))
                    n++;
            return n;
        }
    }
}
