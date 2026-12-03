using TurkiyeCitiesPackage.Geolocation.Providers;

namespace TurkiyeCitiesPackage.Geolocation.Tests;

public class NominatimResponseParserTests
{
    [Fact]
    public void Parse_ExtractsProvinceDistrictNeighborhood()
    {
        const string json = """
        {
          "address": {
            "suburb": "Kızılay Mahallesi",
            "city_district": "Çankaya",
            "province": "Ankara",
            "country": "Türkiye"
          }
        }
        """;

        var result = NominatimResponseParser.Parse(json);

        Assert.NotNull(result);
        Assert.Equal("Ankara", result!.Province);
        Assert.Equal("Çankaya", result.District);
        Assert.Equal("Kızılay Mahallesi", result.Neighborhood);
    }

    [Fact]
    public void Parse_FallsBackToStateWhenProvinceMissing()
    {
        const string json = """{ "address": { "state": "İstanbul", "town": "Bakırköy" } }""";

        var result = NominatimResponseParser.Parse(json);

        Assert.Equal("İstanbul", result!.Province);
        Assert.Equal("Bakırköy", result.District);
    }

    [Fact]
    public void Parse_ReturnsNull_WhenNoAddress()
        => Assert.Null(NominatimResponseParser.Parse("""{ "error": "Unable to geocode" }"""));

    [Fact]
    public void Parse_ReturnsNull_WhenNoProvince()
        => Assert.Null(NominatimResponseParser.Parse("""{ "address": { "country": "Türkiye" } }"""));


    [Fact]
    public void Parse_RealBakirkoyResponse()
    {
        const string json = """
    {
      "address": {
        "road": "Kartaltepe Caddesi",
        "suburb": "Kartaltepe Mahallesi",
        "town": "Bakırköy",
        "province": "İstanbul",
        "country": "Türkiye"
      }
    }
    """;

        var result = NominatimResponseParser.Parse(json);

        Assert.Equal("İstanbul", result!.Province);
        Assert.Equal("Bakırköy", result.District);
        Assert.Equal("Kartaltepe Mahallesi", result.Neighborhood);
    }

    [Fact]
    public void Parse_RealBoluMerkezResponse_UsesCityAsDistrict()
    {
        const string json = """
    {
      "address": {
        "suburb": "Karamanlı Mahallesi",
        "city": "Bolu Merkez",
        "province": "Bolu",
        "country": "Türkiye"
      }
    }
    """;

        var result = NominatimResponseParser.Parse(json);

        Assert.Equal("Bolu", result!.Province);
        Assert.Equal("Bolu Merkez", result.District);
        Assert.Equal("Karamanlı Mahallesi", result.Neighborhood);
    }

    [Fact]
    public void Parse_PrefersTownOverCity()
    {
        const string json = """
    { "address": { "city": "Ankara", "town": "Çankaya", "province": "Ankara" } }
    """;

        Assert.Equal("Çankaya", NominatimResponseParser.Parse(json)!.District);
    }
}