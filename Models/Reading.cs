using System;

namespace SmogShield_Pakistan.Models
{
    public class Reading
    {
        public string Code { get; set; } = "";
        public string City { get; set; } = "";
        public string Station { get; set; } = "";
        public string Location { get; set; } = "";
        public double Pm25 { get; set; }
        public double Pm10 { get; set; }
        public double Aqi { get; set; }
        public DateTime ObservedAt { get; set; }
        public string Source { get; set; } = "Sample";

        public bool IsStale { get; set; }

        public bool IsFresh => !IsStale;

        private DateTime ObservedAtUtc =>
            ObservedAt.Kind == DateTimeKind.Utc ? ObservedAt : ObservedAt.ToUniversalTime();

        public DateTime ObservedAtPkt =>
            DateTime.SpecifyKind(ObservedAtUtc.AddHours(5), DateTimeKind.Unspecified);

        public string ObservedAtPktText => ObservedAtPkt.ToString("dd MMM HH:mm") + " PKT";

        public string ObservedAgeText
        {
            get
            {
                var age = DateTime.UtcNow - ObservedAtUtc;
                if (age < TimeSpan.Zero) age = TimeSpan.Zero;
                if (age.TotalMinutes < 60) return $"{(int)age.TotalMinutes} min ago";
                if (age.TotalHours < 48) return $"{(int)age.TotalHours} h ago";
                return $"{(int)age.TotalDays} d ago";
            }
        }

        public string AqiCategory => Aqi switch
        {
            <= 50 => "Good",
            <= 100 => "Moderate",
            <= 150 => "Unhealthy (sensitive)",
            <= 200 => "Unhealthy",
            <= 300 => "Very unhealthy",
            _ => "Hazardous"
        };
    }
}
