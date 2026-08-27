# Mimari

Bu belge, projenin katmanlarını ve her kararın gerekçesini açıklar.

---

## Katmanlar

### 1. API katmanı — `CrmLeadApi`

Dış dünyaya bakan REST arayüzü. JWT ile korunuyor, Swagger ile dokümante edilmiş.

```
Controller  →  Service  →  Repository  →  Dataverse
```

**Controller** HTTP'yi karşılar. İş mantığı içermez, servise devreder, sonucu döner.

**Service** iş kurallarını tutar. Doğrulama, DTO → Model dönüşümü, hesaplamalar. Verinin
nerede durduğunu bilmez.

**Repository** veri erişimi. Dataverse'e özgü her şey burada hapsedilmiştir: `Entity`,
`ColumnSet`, şema adları (`firstname`, `emailaddress1`).

Bu ayrımın somut faydası: `ILeadRepository`'nin iki implementasyonu var ve aralarında geçiş
`Program.cs`'te tek satır. Controller ve Service'e dokunulmuyor.

```csharp
// builder.Services.AddSingleton<ILeadRepository, InMemoryLeadRepository>();
builder.Services.AddScoped<ILeadRepository, DataverseLeadRepository>();
```

### 2. Plugin katmanı — `CrmLeadApi.Plugins`

Dataverse'in içinde, kayıt olaylarına bağlı çalışan kod. .NET Framework 4.6.2 hedefliyor;
sandbox .NET Core barındırmıyor.

`PluginBase` ortak altyapıyı sağlıyor:

- Servislerin `IServiceProvider`'dan çıkarılması
- Sonsuz döngü koruması (`MaxDepth`)
- Tutarlı hata yönetimi: iş kuralı hatası kullanıcıya, teknik hata trace log'a
- Standart giriş/çıkış logları

`LocalPluginContext` ise context, imajlar, `UserService` / `SystemService` ayrımı ve
`SharedVariables` erişimini tek nesnede topluyor.

### 3. Entegrasyon katmanı — `CrmLeadApi.Webhooks`

Dataverse Webhook'undan tetiklenen Azure Function. Sandbox'ın dışında çalıştığı için
kütüphane kısıtı, süre sınırı ve elle yazılması gereken yeniden deneme mantığı yok.

### 4. Sunum katmanı — `LeadScoreControl`

Form alanının görünümünü değiştiren PCF kontrolü. TypeScript ile yazılmış, sayısal bir alanı
renkli ilerleme çubuğu olarak gösteriyor.

---

## Karar gerekçeleri

### Plugin aşaması nasıl seçilir

Belirleyici soru "ne zaman çalışsın" değil, **"neye ihtiyacım var"**.

| İhtiyaç | Aşama | Neden |
|---|---|---|
| İşlemi tamamen reddet | PreValidation | Transaction açılmadan reddedilir; cascade işlemleri henüz başlamamıştır |
| Kaydın alanlarını değiştir | PreOperation | Target'a yazmak yeterli, ayrıca Update çağırmaya gerek yok |
| Oluşan Id'yi kullan | PostOperation | Id ancak kayıt yazıldıktan sonra vardır |

PreValidation ile PreOperation'ı ayıran şey zamanlama değil **transaction**. İkisi de kayıt
yazılmadan önce çalışır; farkı transaction'ın açılıp açılmamış olmasıdır.

PreValidation'da veri yazılmaz — transaction koruması olmadığı için ana işlem başarısız
olsa bile yazdığınız kayıt geri alınmaz.

### Senkron mu asenkron mu

Tek soru: **"Bu iş yapılamazsa kayıt hiç oluşmasın mı?"**

Evet ise senkron — hata fırlattığınızda ana işlem de geri alınır.
Hayır ise asenkron — hata System Jobs'ta görünür, kayıt etkilenmez.

Dış sisteme HTTP çağrısı **her zaman asenkron**. Senkron olsaydı ve transaction rollback
olsaydı, karşı sistemde kayıt kalır ama Dataverse'te kalmazdı — geri alınamaz yan etki.

### Plugin mi Power Automate mi

| Kriter | Plugin | Power Automate |
|---|---|---|
| Transaction bütünlüğü | Var, işlemi geri alabilir | Yok, kayıt zaten yazılmış |
| Zamanlanmış çalışma | Yok | Var |
| Test edilebilirlik | Birim testi yazılabilir | Yalnızca çalışma geçmişi |
| Sahiplik | Geliştirici gerekir | Fonksiyonel danışman da bakabilir |

İkisi rakip değil. Veri bütünlüğü plugin'de, orkestrasyon ve bildirim akışta.

### Neden webhook, neden plugin içinden HTTP değil

| | Plugin içinden HTTP | Webhook → Function |
|---|---|---|
| Çalışma süresi | Sandbox'ta 2 dakika | Sınır yok |
| Harici kütüphane | Kullanılamaz | Serbest |
| Yeniden deneme | Elle yazılır | Platform üstlenir |
| Ölçeklenme | CRM kaynaklarını tüketir | Bağımsız |
| Görünürlük | Yalnızca trace log | Application Insights |

Webhook plugin'in yerini almıyor — **plugin içindeki HTTP çağrısının** yerini alıyor.

### Neden managed identity

Client secret bir metindir: saklanması, döndürülmesi, sızmaması gerekir. Key Vault bu metni
daha güvenli bir yere taşır ama ortadan kaldırmaz.

Managed identity metnin kendisini yok ediyor. Azure, kaynağa bir kimlik veriyor ve token'ı
platform üretiyor.

Kullanılabilme koşulu iki maddeli: kod bir Azure kaynağında çalışmalı **ve** bağlanacağı yer
Entra ID ile korunmalı. On-prem servis ya da üçüncü taraf API söz konusuysa secret kaçınılmaz
— o zaman soru "secret olsun mu" değil, "Key Vault'ta mı dursun" olur.

### Kimlik ve yetki ayrı katmanlar

Managed identity "sen kimsin" sorusunu çözüyor. "Ne yapabilirsin" sorusu Dataverse tarafında
ayrıca cevaplanıyor — o kimlik için bir uygulama kullanıcısı açılıp güvenlik rolü atanıyor.

Kimlik Azure'dan, yetki Dataverse'ten geliyor. Bu ikisini birbirine karıştırmak yaygın bir
hata.

---

## Test stratejisi

Plugin'ler `FakeXrmEasy` ile bellekte çalışan sahte bir Dataverse üzerinde test ediliyor.
Ortama bağlanılmıyor.

Test edilebilirliğin ön koşulu, platformdan bağımsız mantığı ayırmak. `TelefonNormalize`
saf bir fonksiyon olduğu için context bile gerekmiyor — ve saf fonksiyon testleri, context
gerektirenlerden onlarca kat hızlı çalışıyor.

Gerçek ortamda üretmesi zor olan senaryolar testte tek satır:

- `Depth = 2` ile sonsuz döngü koruması
- PreImage tanımlanmamış step davranışı
- İş kuralı istisnaları (elenmiş kaydın yeniden açılabilmesi)

---

## ALM

Solution, Azure DevOps pipeline'ında export edilip **unpack** ediliyor.

Dataverse'te yapılan her özelleştirme veritabanına kayıt olarak yazılıyor — dosya olmadığı
için Git takip edemiyor. Unpack işlemi solution'ı XML dosyalarına açarak bu sorunu çözüyor:

```
solutions/LeadManagement/
  Entities/Lead/
  PluginAssemblies/
  SdkMessageProcessingSteps/
  ServiceEndpoints/
  Other/Solution.xml
```

Artık `git diff` ile bir plugin step'ine eklenen filtering attribute görülebiliyor.

**Managed / unmanaged ayrımı:** unmanaged geliştirme ortamında çalıştığınız hâl, her şey
düzenlenebilir. Managed hedef ortama giden hâl — bileşenler kilitli ve solution silindiğinde
içindekiler de temizce kalkıyor.

Kural: geliştirme ortamına asla managed import edilmez.
