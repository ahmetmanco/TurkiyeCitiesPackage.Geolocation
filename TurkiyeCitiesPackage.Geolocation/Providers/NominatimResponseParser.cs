using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using TurkiyeCitiesPackage.Geolocation.Models;

namespace TurkiyeCitiesPackage.Geolocation.Providers
{
    /// <summary>Nominatim reverse yanıtını <see cref="GeoAddress"/> modeline çevirir.</summary>
    public static class NominatimResponseParser
    {
        private static readonly string[] ProvinceKeys = ["province", "state"];
        private static readonly string[] DistrictKeys = ["town", "city_district", "county", "municipality", "district", "city"];
        private static readonly string[] NeighborhoodKeys = ["suburb", "neighbourhood", "quarter", "village"];

        /// <summary>JSON yanıtı ayrıştırır. Adres bulunamazsa veya il yoksa <c>null</c> döner.</summary>
        /// <param name="json">Nominatim jsonv2 yanıtı.</param>
        /// 

        public static GeoAddress? Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty("address", out var address) ||
                address.ValueKind != JsonValueKind.Object)
                return null;

            var province = FirstValue(address, ProvinceKeys);
            if (province is null)
                return null;

            return new GeoAddress(
                province,
                FirstValue(address, DistrictKeys),
                FirstValue(address, NeighborhoodKeys),
                "Nominatim");
        }

        private static string? FirstValue(JsonElement address, string[] keys)
        {
            foreach (var key in keys)
            {
                if (address.TryGetProperty(key, out var el) &&
                    el.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(el.GetString()))
                    return el.GetString();
            }
            return null;
        }

    }
}
