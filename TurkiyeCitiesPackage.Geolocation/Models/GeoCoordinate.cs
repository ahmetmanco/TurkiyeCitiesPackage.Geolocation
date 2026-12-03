using System;
using System.Collections.Generic;
using System.Text;

namespace TurkiyeCitiesPackage.Geolocation.Models
{
    /// <summary>WGS84 koordinatı. Ham koordinat pakette saklanmaz veya loglanmaz.</summary>
    
    public readonly record struct GeoCoordinate
    {
        /// <summary>Enlem (latitude) değeri.</summary>
        public double Latitude { get; init; }
        /// <summary>Boylam (longitude) değeri.</summary>
        public double Longitude { get; init; }
        /// <summary>WGS84 koordinatını oluşturur.</summary>
        /// <param name="latitude">Enlem (latitude) değeri.</param>
        /// <param name="longitude">Boylam (longitude) değeri.</param>
        public GeoCoordinate(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || latitude is < -90 or > 90)
                throw new ArgumentOutOfRangeException(nameof(latitude), "Enlem -90 ile 90 arasında olmalı.");
            if (double.IsNaN(longitude) || longitude is < -180 or > 180)
                throw new ArgumentOutOfRangeException(nameof(longitude), "Boylam -180 ile 180 arasında olmalı.");

            Latitude = latitude;
            Longitude = longitude;
        }

        /// <summary>
        /// Gizlilik gereği ham koordinat değerlerini maskeler;
        /// loglama veya hata mesajlarında yanlışlıkla koordinat sızmasını önler.
        /// </summary>
        public override string ToString() => "GeoCoordinate(***, ***)";
    }
    
}
