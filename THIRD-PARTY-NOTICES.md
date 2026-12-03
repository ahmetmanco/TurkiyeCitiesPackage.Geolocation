# Üçüncü Parti Lisans Bildirimleri (Third-Party Notices)

Bu paket, Türkiye ilçe sınırlarını çevrimdışı doğrulamak için gömülü sınır verisi içerir:

## Türkiye İlçe Sınır Verisi (`Data/district-boundaries.json.gz`)

- **Kaynak:** [geoBoundaries](https://www.geoboundaries.org/) (William & Mary geoLab), `gbOpen / TUR / ADM2 (2021)`
- **Orijinal Veri:** OpenStreetMap katkıcıları (`© OpenStreetMap contributors`), [osm-boundaries.com](https://osm-boundaries.com)
- **Lisans:** [Open Data Commons Open Database License (ODbL) 1.0](https://opendatacommons.org/licenses/odbl/1-0/)

Veri dosyası, OpenStreetMap verisinden geoBoundaries tarafından sadeleştirilmiş GeoJSON olarak derlenmiş ve bu pakette yalnızca `TurkiyeCitiesPackage` il/ilçe kimlikleriyle eşleştirilerek sıkıştırılmış biçimde paketlenmiştir. Yeniden üretim aracı `tools/BoundaryDataGenerator` klasöründe yer alır.
