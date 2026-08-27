# Plugin Test Projesi — Kurulum

## 1. Proje oluştur

Visual Studio → **File → New → Project** → arama kutusuna `xUnit`

**"xUnit Test Project (.NET Framework)"** seç — .NET Core/8 olanı değil.

- Project name: `CrmLeadApi.Plugins.Tests`
- Framework: **.NET Framework 4.6.2** (plugin projesiyle aynı olmalı)
- Add to solution

## 2. Paketler

Package Manager Console → **Default project: CrmLeadApi.Plugins.Tests**

```
Install-Package FakeXrmEasy.9
Install-Package xunit
Install-Package xunit.runner.visualstudio
```

`FakeXrmEasy.9`, Dynamics 365 v9 SDK'sıyla uyumlu sürüm. `Microsoft.CrmSdk.CoreAssemblies` bağımlılık olarak otomatik gelir.

**Lisans notu:** FakeXrmEasy 1.x sürümü MIT lisanslı ve ticari kullanımda ücretsiz. 2.x ve sonrası çift lisanslı — ticari kullanım için anahtar gerekiyor. Portfolyo ve öğrenme amaçlı 1.x fazlasıyla yeterli.

## 3. Referans ekle

Test projesine sağ tık → **Add → Reference → Projects** → `CrmLeadApi.Plugins` işaretle.

## 4. Test dosyalarını ekle

Bu klasördeki dört dosyayı test projesine kopyala:

- `PluginTestHelper.cs`
- `TelefonNormalizeTests.cs`
- `PreLeadCreateTests.cs`
- `PreValidateLeadDeleteTests.cs`

`UnitTest1.cs` dosyasını sil.

## 5. Çalıştır

`Test → Test Explorer` → **Run All Tests** (Ctrl+R, A)

16 test yeşil yanmalı.

---

## Testler ne doğruluyor

| Test sınıfı | Kapsam |
|---|---|
| `TelefonNormalizeTests` | Saf fonksiyon: beş farklı telefon formatı, boş değerler, tanınmayan format |
| `PreLeadCreateTests` | Mükerrer kontrolü, kapalı lead istisnası, normalizasyon, varsayılan atama, Depth koruması |
| `PreValidateLeadDeleteTests` | Dönüştürülmüş lead silme reddi, açık aktivite kontrolü, temiz kaydın silinebilmesi |
| `PreLeadUpdateTests` | PreImage karşılaştırması, tutar artış kuralı, elenmiş kayıt kilidi ve yeniden açma istisnası |

---

## Kavramlar

### XrmFakedContext nedir

Bellekte çalışan sahte bir Dataverse. `Initialize` ile içine kayıt koyuyorsun, plugin `RetrieveMultiple` veya `Retrieve` çağırdığında gerçekten o kayıtlar dönüyor. Hiçbir ortama bağlanmıyor — testler milisaniyeler içinde çalışıyor, internet gerekmiyor, trial süresi dolsa bile çalışmaya devam ediyor.

### Neden test edilebilir yazıldı

`PluginBase` ve `LocalPluginContext` sayesinde plugin'ler `IServiceProvider`'dan bağımsız düşünülebiliyor. `TelefonNormalize` gibi saf mantık ayrı bir metoda çıkarıldığı için context bile gerekmiyor.

Kural şu: **platformdan bağımsız olan her şey ayrı bir metoda çıkar.** Test yazmaya çalıştığında test edilemeyen kodu fark edersin — bu, mimariyi düzelten en iyi geri bildirim mekanizması.

### Depth testi neden önemli

`DepthBirdenBuyukse_PluginErkenCikar` testinde mükerrer kayıt **var** ama plugin hata fırlatmıyor. Çünkü `Depth = 2`, yani plugin başka bir plugin tarafından tetiklenmiş. Sonsuz döngü koruması devrede.

Bunu gerçek ortamda test etmek çok zor — döngüyü kasıtlı kurman gerekir. Sahte context'te tek satır.

### PreImage testi neden kritik

Update mesajında Target sadece değişen alanları taşır. `TutarIkiKatindanFazlaArtarsa_HataFirlatir` testinde Target'ta yalnızca `estimatedamount` var; `statecode` yok. Önceki değere ulaşmanın tek yolu PreImage.

`PreImageYoksa_PluginSessizceCikar` testi de bir savunma: step kaydında PreImage tanımlamayı unutursan plugin patlamamalı.

---

## Sık karşılaşılan sorunlar

**`ExecutePluginWith` bulunamıyor** → `using FakeXrmEasy;` eksik.

**OptionSetValue karşılaştırması çalışmıyor** → `Initialize` içinde `statecode` alanını `new OptionSetValue(0)` olarak vermeyi unutma; düz `0` yazarsan sorgu eşleşmez.

**Test projesi build olmuyor** → Framework sürümlerinin ikisinde de 4.6.2 olduğunu doğrula.

**Testler Test Explorer'da görünmüyor** → `xunit.runner.visualstudio` paketi kurulu mu kontrol et, sonra solution'ı rebuild et.
