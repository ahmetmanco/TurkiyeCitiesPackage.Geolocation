# TurkiyeCitiesPackage.Geolocation

`TurkiyeCitiesPackage` ile birlikte çalışan, **il ve ilçe düzeyinde çevrimdışı konum doğrulama**, **hibrit adres çözümleme** ve ASP.NET Core sürekli doğrulama entegrasyonu sağlayan .NET 10 kütüphanesi.

Özellikle bölge/personel ataması bulunan uygulamalarda (ör. saha personelinin veya teslimat/denetim ekibinin yalnızca atandığı ilçeden işlem yapabilmesi) cihaz konumunun sunucudaki il/ilçe atamasıyla tutarlılığını kontrol etmek ve adres formlarını konumdan otomatik doldurmak için tasarlanmıştır.

---

## Temel Özellikler

- **Tamamen Çevrimdışı İl/İlçe Doğrulaması:** 81 il ve 970+ ilçenin sadeleştirilmiş sınır poligonları paket içine gömülüdür (~730 KB). Ham koordinat sunucudan dışarı çıkmaz (KVKK açısından güvenli), harici API hız sınırı veya ağ gecikmesi yoktur.
- **Sürekli Doğrulama & ASP.NET Core Koruması:**
  - `ILocationVerifier.VerifyAsync`: Koordinatın atanan il/ilçede olup olmadığını (`Match`, `Mismatch`, `Inconclusive`) ve sınır yakınlığı / GPS doğruluk yarıçapını değerlendirir.
  - `[RequireVerifiedLocation]` (MVC/API Controller) ve `.RequireVerifiedLocation()` (Minimal API): Güncel konum doğrulaması olmayan veya süresi dolan istekleri `403 Forbidden` ile reddeder.
  - `app.MapTurkiyeGeolocationEndpoints()`: `POST /api/location/verify`, `GET /api/location/status` ve gömülü `GET /api/location/client.js` endpoint'lerini tek satırda ekler.
- **Hazır Frontend Yardımcısı (`client.js`):** Giriş esnasında bilgilendirici pop-up gösterir, kullanıcı onayından sonra belirli aralıklarla arka planda sürekli konum doğrulaması yapar.
- **Hibrit Mod — Çevrimdışı İl/İlçe + Önbellekli Mahalle (`UseHybridNominatim`):** Adres otomatik doldurma senaryolarında il ve ilçe her zaman çevrimdışı gömülü sınır poligonlarıyla (<1 ms) garantili çözülür; mahalle/köy bilgisi ise kısa zaman aşımı ve ~110 m koordinat ızgarası önbelleğiyle Nominatim'den zenginleştirilir. Nominatim hız sınırına (429) takılırsa veya erişilemezse il ve ilçe sonucu etkilenmez.
- **İsteğe Bağlı Nominatim Desteği:** Mahalle düzeyi veya sınır verisi olmayan nadir ilçeler için OpenStreetMap Nominatim sağlayıcısı (`UseNominatim`) isteğe bağlı olarak etkinleştirilebilir.
- **Gizlilik Odaklı:** `GeoCoordinate.ToString()` koordinatları maskeler, Nominatim istemcisinde URL logları kapatılır ve doğrulama kayıtlarında (`LocationVerification`) ham enlem/boylam saklanmaz.

> **Güvenlik Notu:** GPS koordinatları istemciden geldiği için teknik olarak sahte GPS uygulamalarıyla manipüle edilebilir. Bu paket **tutarlılık kontrolü** sağlar; asıl güvence, kritik işlemlerde il ve ilçe bilgisinin **istemciden hiç alınmayıp sunucu tarafındaki personel atamasından okunmasıdır**.

---

## Kurulum

```bash
dotnet add package TurkiyeCitiesPackage.Geolocation
```

> `TurkiyeCitiesPackage` bağımlılık olarak otomatik yüklenir.

---

## Backend Kurulumu (ASP.NET Core)

### 1. Kullanıcının Atandığı İl/İlçeyi Sağlayın

`IUserAssignedLocationProvider` arayüzünü uygulayarak giriş yapmış kullanıcının (ör. saha personelinin) hangi il ve ilçeye atandığını sunucudaki kaydınızdan döndürün:

```csharp
using System.Security.Claims;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Verification;

public sealed class FieldStaffLocationProvider : IUserAssignedLocationProvider
{
    private readonly IStaffAssignmentRepository _assignments;

    public FieldStaffLocationProvider(IStaffAssignmentRepository assignments)
        => _assignments = assignments;

    public async Task<AssignedLocation?> GetAssignedLocationAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
            return null;

        // Veritabanından personelin atandığı TurkiyeCitiesPackage CityId & DistrictId değerlerini oku
        var assignment = await _assignments.GetByUserIdAsync(userId, cancellationToken);
        return assignment is null
            ? null
            : new AssignedLocation(assignment.CityId, assignment.DistrictId);
    }
}
```

### 2. `Program.cs` İçinde Servisleri ve Endpoint'leri Kaydedin

```csharp
using TurkiyeCitiesPackage.Geolocation.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddAuthentication(/* ... */);
builder.Services.AddAuthorization();

// 1. Paketi ekle (varsayılan: çevrimdışı gömülü sınır poligonları)
builder.Services.AddTurkiyeGeolocation(options =>
{
    options.VerificationValidFor = TimeSpan.FromMinutes(5); // 5 dk içinde yenilenmezse geçersiz
    options.BoundaryToleranceMeters = 300;                  // Sınır dışı 300m GPS sapması -> Inconclusive
    options.MaxAllowedAccuracyMeters = 5000;                // 5 km üzeri kaba konum -> Inconclusive
    options.AllowInconclusive = false;                      // Sadece kesin Match kabul edilsin
});

// 2. Personel atama sağlayıcısını kaydet
builder.Services.AddAssignedLocationProvider<FieldStaffLocationProvider>();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

// 3. Hazır endpoint'leri aç:
//    POST /api/location/verify
//    GET  /api/location/status
//    GET  /api/location/client.js
app.MapTurkiyeGeolocationEndpoints("/api/location");

app.MapControllers();
app.Run();
```

### 3. Kritik İşlemleri `[RequireVerifiedLocation]` ile Koruyun

Saha raporu veya teslimat kaydı gibi işlemlerde **istemciden il/ilçe parametresi almayın**. Doğrulanmış atamayı doğrudan `HttpContext.GetVerifiedLocation()` üzerinden okuyun:

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TurkiyeCitiesPackage.Geolocation.AspNetCore;

[ApiController]
[Route("api/reports")]
[Authorize]
public sealed class FieldReportController : ControllerBase
{
    [HttpPost]
    [RequireVerifiedLocation] // Konum doğrulanmadıysa, süresi dolduysa veya başka ilçedeyse 403 döner
    public async Task<IActionResult> SubmitReport([FromBody] SubmitReportDto dto)
    {
        // İl ve ilçe bilgisi istemciden DEĞİL, sunucu tarafındaki doğrulanmış atamadan alınır!
        var verified = HttpContext.GetVerifiedLocation()!;
        int cityId = verified.Expected.CityId;
        int districtId = verified.Expected.DistrictId;

        // dto içinde cityId / districtId alanı yoktur; istemci değiştiremez.
        // await _reportService.SaveAsync(cityId, districtId, dto.Note);

        return Ok(new { cityId, districtId, saved = true });
    }
}
```

Minimal API kullanıyorsanız:

```csharp
app.MapPost("/api/reports", (SubmitReportDto dto, HttpContext http) =>
{
    var verified = http.GetVerifiedLocation()!;
    return Results.Ok(new { verified.Expected.CityId, verified.Expected.DistrictId });
})
.RequireAuthorization()
.RequireVerifiedLocation();
```

### Doğrudan `ILocationVerifier` Kullanımı (Filtre Olmadan)

```csharp
var result = await verifier.VerifyAsync(
    new GeoCoordinate(40.9801, 28.8721),
    expectedCityId: 34,
    expectedDistrictId: bakirkoyId,
    accuracyMeters: 25);

if (result.IsMatch)
{
    // Konum beklenen il/ilçe içinde
}
```

### Çok Sunuculu (Load-Balanced) Ortamlar

Varsayılan `ILocationVerificationStore` bellek içidir (`MemoryLocationVerificationStore`). Birden çok uygulama sunucusu çalıştırıyorsanız kendi Redis/SQL uygulamanızı `AddTurkiyeGeolocation()` öncesinde kaydedin:

```csharp
builder.Services.AddSingleton<ILocationVerificationStore, RedisLocationVerificationStore>();
builder.Services.AddTurkiyeGeolocation();
```

### Hibrit Mod: Adres Otomatik Doldurma (`UseHybridNominatim`)

"Konumumu Bul" gibi formlarda **il ve ilçenin her koşulda garantili dolmasını**, mümkün olduğunda da **mahalle/köy bilgisinin otomatik seçilmesini** istiyorsanız `UseHybridNominatim` kullanın:

```csharp
builder.Services.AddTurkiyeGeolocation(options =>
{
    options.UseHybridNominatim(
        userAgent: "AdresUygulamasi/1.0 (iletisim@ornekkurum.org)",
        enrichmentTimeout: TimeSpan.FromSeconds(3), // 3 sn içinde yanıt gelmezse çevrimdışı il/ilçe döner
        cacheDuration: TimeSpan.FromMinutes(30));   // Yakın koordinatlar (~110 m) önbellekten karşılanır
});
```

`ILocationResolver.ResolveAsync` çağrıldığında:
1. Önce çevrimdışı gömülü sınır poligonlarıyla **İl** ve **İlçe** bulunur (ağ bağımsız, <1 ms).
2. Mahalle/köy bilgisi için önce bellek önbelleğine (~110 m ızgara) bakılır; yoksa kısa zaman aşımıyla Nominatim sorgulanır ve `ResolvedLocation.DetectedNeighborhood` doldurulur.
3. Nominatim hız sınırına (HTTP 429) takılırsa, zaman aşımına uğrarsa veya internet yoksa **hata fırlatılmaz**; İl, İlçe ve ilçenin tüm mahalle listesi (`ResolvedLocation.Neighborhoods`) sorunsuz döner.

```csharp
var result = await resolver.ResolveAsync(new GeoCoordinate(41.0422, 29.0083));
if (result.IsSuccess)
{
    var city = result.Location!.City;                         // İstanbul
    var district = result.Location.District;                  // Beşiktaş
    var neighborhood = result.Location.DetectedNeighborhood;  // Sinanpaşa Mah. (veya null)
    var allNeighborhoods = result.Location.Neighborhoods;     // Dropdown için ilçenin tüm mahalleleri
}
```

### İsteğe Bağlı Yalnızca Nominatim Kullanımı (`UseNominatim`)

Nominatim yalnızca mahalle çözümlemesi veya gömülü sınır verisinde olmayan nadir ilçeler için yedek (fallback) gerekiyorsa açılmalıdır:

```csharp
builder.Services.AddTurkiyeGeolocation(options =>
{
    options.UseNominatim(
        userAgent: "SahaUygulamasi/1.0 (iletisim@ornekkurum.org)",
        enableVerificationFallback: true);
});
```

> **Uyarı:** Genel OpenStreetMap Nominatim sunucusu saniyede en fazla 1 istek sınırına sahiptir ve koordinatları dış sunucuya gönderir. Sürekli doğrulama senaryolarında varsayılan çevrimdışı poligon sağlayıcısı önerilir.

---

## Frontend Kurulumu

### Seçenek A — Hazır `client.js` ile (MVC / Razor / Vanilla JS)

`MapTurkiyeGeolocationEndpoints()` ile `/api/location/client.js` otomatik olarak sunulur. Kullanıcı giriş yaptığında pop-up açılır, onay sonrası 2 dakikada bir arka planda konum yenilenir ve formdaki il/ilçe alanları salt okunur doldurulur:

```html
<!-- İl ve ilçe yalnızca bilgi amaçlı salt okunur gösterilir (sunucuya gönderilmez) -->
<div>
    <label>İl</label>
    <input id="cityName" type="text" readonly disabled />
</div>
<div>
    <label>İlçe</label>
    <input id="districtName" type="text" readonly disabled />
</div>

<p id="locationBadge">Konum doğrulanıyor...</p>
<button id="submitReportBtn" disabled>Kaydı Gönder</button>

<script src="/api/location/client.js"></script>
<script>
    const monitor = TurkiyeGeolocation.start({
        verifyUrl: "/api/location/verify",
        intervalMs: 120000, // 2 dakikada bir sürekli doğrula (sunucu süresi: 5 dk)
        showConsentPopup: true,
        popupTitle: "Konum Doğrulaması",
        popupMessage:
            "İşlem yapabilmeniz için atandığınız ilçede bulunduğunuzun doğrulanması gerekmektedir. " +
            "Ham konum bilginiz saklanmaz.",
        onStatusChange: (res) => {
            document.getElementById("cityName").value = res.assignedCityName;
            document.getElementById("districtName").value = res.assignedDistrictName;

            const badge = document.getElementById("locationBadge");
            const btn = document.getElementById("submitReportBtn");

            if (res.isVerified) {
                badge.textContent = `Konum doğrulandı: ${res.assignedCityName} / ${res.assignedDistrictName}`;
                btn.disabled = false;
            } else {
                badge.textContent = `Konum doğrulanamadı (${res.status} - ${res.reason})`;
                btn.disabled = true;
            }
        },
        onError: (err) => {
            document.getElementById("locationBadge").textContent = "Konum hatası: " + err.message;
            document.getElementById("submitReportBtn").disabled = true;
        }
    });

    // Kullanıcı çıkış yaparken izlemeyi durdurun:
    // monitor.stop();
</script>
```

### Seçenek B — React / Vue / Angular (SPA)

JWT kullanıyorsanız `Authorization` başlığıyla doğrudan `POST /api/location/verify` çağırabilir ya da `client.js`'i `headers` seçeneğiyle kullanabilirsiniz:

```ts
// 1. Giriş sonrası kullanıcıya bilgilendirme modalı gösterip onay alın.
// 2. Onay verildikten sonra konumu alın ve 2 dakikada bir tekrarlayın:
async function verifyCurrentLocation(accessToken: string) {
  const pos = await new Promise<GeolocationPosition>((resolve, reject) =>
    navigator.geolocation.getCurrentPosition(resolve, reject, {
      enableHighAccuracy: true,
      timeout: 15000,
    })
  );

  const res = await fetch("/api/location/verify", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      Authorization: `Bearer ${accessToken}`,
    },
    body: JSON.stringify({
      latitude: pos.coords.latitude,
      longitude: pos.coords.longitude,
      accuracyMeters: pos.coords.accuracy,
    }),
  });

  if (!res.ok) throw new Error(`Doğrulama hatası: ${res.status}`);
  return res.json(); // { isVerified, status, reason, assignedCityName, assignedDistrictName, validUntilUtc }
}
```

---

## Hata Kodları (`[RequireVerifiedLocation]` — HTTP 403)

Filtre isteği reddettiğinde `ProblemDetails` içinde `code` alanı döner:

| `code` | Anlamı |
|---|---|
| `location_verification_required` | Kullanıcı henüz hiç konum doğrulaması yapmadı. |
| `location_verification_expired` | Son doğrulama `VerificationValidFor` süresinden eski. |
| `location_assignment_changed` | Kullanıcının atandığı il/ilçe değişti; yeniden doğrulama gerekli. |
| `location_mismatch` | Cihaz konumu atanan ilçenin dışında. |
| `location_inconclusive` | Sınıra çok yakın veya GPS doğruluğu yetersiz (`AllowInconclusive = false`). |

---

## Katman ve Dosya Haritası

| Katman | Sorumluluk | Temel Dosyalar |
|---|---|---|
| **Soyutlamalar** | DI sözleşmeleri ve genişletme noktaları | `Abstractions/ILocationVerifier.cs`, `Abstractions/ILocationResolver.cs`, `Abstractions/IGeoProvider.cs`, `Abstractions/ILocationVerificationStore.cs`, `Abstractions/IUserAssignedLocationProvider.cs` |
| **Doğrulama** | İl/ilçe tutarlılık kararı, sınır toleransı, oturum deposu | `Verification/LocationVerifier.cs`, `Verification/LocationVerificationModels.cs`, `Verification/MemoryLocationVerificationStore.cs` |
| **Çevrimdışı Sınırlar** | Gömülü GeoJSON poligonları, nokta-içinde ve sınıra-uzaklık | `Boundaries/BoundaryGeometry.cs`, `Boundaries/DistrictBoundaryIndex.cs`, `Data/district-boundaries.json.gz` |
| **Sağlayıcılar** | Çevrimdışı poligon ve isteğe bağlı Nominatim | `Providers/PolygonGeoProvider.cs`, `Providers/NominatimGeoProvider.cs`, `Providers/NominatimResponseParser.cs` |
| **ASP.NET Core** | Filtre, endpoint'ler ve `HttpContext` uzantısı | `AspNetCore/RequireVerifiedLocationAttribute.cs`, `AspNetCore/GeolocationEndpointRouteBuilderExtensions.cs`, `AspNetCore/VerifiedLocationHttpContextExtensions.cs` |
| **İstemci & DI** | Tarayıcı pop-up/sürekli doğrulama, ayarlar ve kayıt | `Client/turkiye-geolocation.js`, `GeolocationOptions.cs`, `ServiceCollectionExtensions.cs` |
| **Metin & Modeller** | Türkçe karakter/ad eşleştirme ve maskeli koordinat | `Text/TurkishTextNormalizer.cs`, `Text/DistrictNameMatcher.cs`, `Models/GeoCoordinate.cs` |

---

## Lisans ve Veri Atfı

- Kütüphane kodu **MIT** lisanslıdır.
- Pakete gömülü Türkiye ilçe sınır verisi (`Data/district-boundaries.json.gz`), [geoBoundaries](https://www.geoboundaries.org/) (William & Mary geoLab) tarafından [OpenStreetMap](https://www.openstreetmap.org/copyright) verisinden derlenmiştir ve **ODbL 1.0** lisansına tabidir (`© OpenStreetMap contributors`). Ayrıntılar için [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) dosyasına bakın.
