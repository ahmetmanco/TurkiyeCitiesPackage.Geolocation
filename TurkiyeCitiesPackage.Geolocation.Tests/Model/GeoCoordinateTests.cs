using System;
using System.Collections.Generic;
using System.Text;

namespace TurkiyeCitiesPackage.Geolocation.Models
{
    public class GeoCoordinateTests
    {
        [Theory]
        [InlineData(91, 30)]
        [InlineData(-91, 30)]
        [InlineData(40, 181)]
        [InlineData(40, -181)]
        public void Constructor_RejectsOutOfRange(double lat, double lon)
            => Assert.Throws<ArgumentOutOfRangeException>(() => new GeoCoordinate(lat, lon));

        [Fact]
        public void Constructor_AcceptsValidCoordinate()
        {
            var c = new GeoCoordinate(39.92, 32.85);
            Assert.Equal(39.92, c.Latitude);
            Assert.Equal(32.85, c.Longitude);
        }
    }
}
