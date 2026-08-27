# CRM Lead API

Microsoft Dataverse (Dynamics 365) üzerinde uçtan uca bir entegrasyon ve özelleştirme çalışması.
Plugin geliştirmeden ALM'e, birim testten bulut entegrasyonuna kadar bir Dynamics 365 çözümünün
tüm katmanlarını içerir.

> Bu depo, on-premises Dynamics CRM tarafından Dataverse ve Power Platform'a geçiş sürecinde
> öğrendiklerimi somut bir projede toplamak için oluşturuldu. Üretim ortamı değil, çalışan bir
> referans uygulamasıdır.

---

## İçindekiler

| Klasör | Ne içeriyor | Teknoloji |
|---|---|---|
| [`src/CrmLeadApi`](src/CrmLeadApi) | Dataverse ile konuşan REST API | .NET 8, ASP.NET Core |
| [`src/CrmLeadApi.Plugins`](src/CrmLeadApi.Plugins) | Pipeline'ın her aşamasını kapsayan 11 plugin | C#, .NET Framework 4.6.2 |
| [`tests/CrmLeadApi.Plugins.Tests`](tests/CrmLeadApi.Plugins.Tests) | Plugin'ler için 24 birim testi | xUnit, FakeXrmEasy |
| [`src/CrmLeadApi.Webhooks`](src/CrmLeadApi.Webhooks) | Dataverse Webhook alıcısı | Azure Functions, .NET 8 isolated |
| [`src/LeadScoreControl`](src/LeadScoreControl) | Form alanı için özel kontrol | PCF, TypeScript |
| [`solutions/LeadManagement`](solutions/LeadManagement) | Kaynak koda açılmış Dataverse çözümü | Solution XML |

---

## Mimari

```
                          ┌─────────────────────────┐
     HTTP  ───────────►   │      CrmLeadApi         │
     (JWT)                │   .NET 8 Web API        │
                          │                         │
                          │  Controller             │
                          │      ↓                  │
                          │  Service   (iş kuralı)  │
                          │      ↓                  │
                          │  Repository (veri)      │
                          └───────────┬─────────────┘
                                      │ managed identity
                                      ▼
                          ┌─────────────────────────┐
                          │       Dataverse         │
                          │                         │
                          │  Plugins (11)           │
                          │  ├─ PreValidation       │
                          │  ├─ PreOperation        │
                          │  └─ PostOperation       │
                          │       (sync / async)    │
                          │                         │
                          │  Custom API             │
                          │  PCF kontrolü           │
                          └───────────┬─────────────┘
                                      │ webhook
                                      ▼
                          ┌─────────────────────────┐
                          │  CrmLeadApi.Webhooks    │
                          │  Azure Function         │
                          └─────────────────────────┘
```

Detaylı açıklama: [docs/architecture.md](docs/architecture.md)

---

## Öne çıkan noktalar

### Secret kullanmayan kimlik doğrulama

API, Dataverse'e **managed identity** ile bağlanıyor. Yapılandırma dosyasında, ortam
değişkeninde ya da Key Vault'ta saklanan bir client secret yok — token'ı Azure üretiyor.

```csharp
var credential = new DefaultAzureCredential();

_client = new ServiceClient(
    new Uri(url),
    async _ => (await credential.GetTokenAsync(
        new TokenRequestContext(new[] { scope }))).Token,
    useUniqueInstance: false,
    logger: null);
```

`DefaultAzureCredential` bulunduğu ortama göre kimlik kaynağı seçiyor: Azure'da managed
identity, yerelde geliştiricinin oturumu. Tek kod, iki ortam, sıfır koşul.

### Katmanlı mimarinin fiilen işe yaraması

`ILeadRepository` arayüzünün iki implementasyonu var:

| Implementasyon | Veri kaynağı |
|---|---|
| `InMemoryLeadRepository` | Bellek içi liste |
| `DataverseLeadRepository` | Dataverse |

Aralarında geçiş `Program.cs`'te tek satır. Controller ve Service katmanlarında tek satır
değişmiyor.

### Pipeline'ın her aşaması

| Sınıf | Message | Stage | Mode | Gösterdiği kavram |
|---|---|---|---|---|
| `PreValidateLeadDelete` | Delete | PreValidation | Sync | Transaction dışı reddetme, cascade öncesi kontrol |
| `PreLeadCreate` | Create | PreOperation | Sync | Target'a yazma, mükerrer kontrolü, derinlik koruması |
| `PostLeadCreate` | Create | PostOperation | Sync | Id gerektiren işler, PostImage |
| `PreLeadUpdate` | Update | PreOperation | Sync | PreImage ile alan karşılaştırma |
| `PostLeadUpdate` | Update | PostOperation | **Async** | Pre/Post image farkı, denetim kaydı |
| `PostLeadQualify` | QualifyLead | PostOperation | Sync | Özel mesaj, OutputParameters |
| `PostLeadAssign` | Assign | PostOperation | Async | InputParameters çeşitliliği |
| `PreContactRetrieveMultiple` | RetrieveMultiple | PreOperation | Sync | Sorgu manipülasyonu |
| `PreContactAssociate` | Associate | PreOperation | Sync | N-N ilişki mesajları |
| `ConvertLeadToOpportunity` | (Custom API) | MainOperation | — | Platform mesajı tanımlama |
| `TopluLeadGuncelle` | — | — | — | ExecuteMultiple ile toplu işlem |

Ortak altyapı `PluginBase` ve `LocalPluginContext` sınıflarında: servis çıkarma, tracing,
sonsuz döngü koruması ve hata yönetimi tek yerde.

### Ortama bağlanmadan çalışan testler

```
Test Explorer:  24 passed, 0 failed
```

FakeXrmEasy ile bellekte sahte bir Dataverse kuruluyor. Testler ortama bağlanmıyor,
internet gerektirmiyor, tek tuşla çalışıyor.

Gerçek ortamda test etmesi zor olan senaryolar burada kolay:

- **Sonsuz döngü koruması** — `Depth = 2` yazıp geçiyorsun. Gerçek ortamda döngüyü kasıtlı
  kurman gerekirdi.
- **PreImage'ın olmadığı durum** — step kaydında image tanımlanmadığında plugin patlamamalı.
- **İş kuralı istisnaları** — "elenmiş lead değiştirilemez" kuralını yazarken, kaydı yeniden
  açan işlemin de engellendiğini test yazarken fark ettim.

### Plugin içinden HTTP çağırmak yerine webhook

Dataverse Webhook, kayıt olayında doğrudan bir Azure Function'a POST atıyor. Sandbox'ın
2 dakika sınırı, harici kütüphane yasağı ve elle yazılması gereken yeniden deneme mantığı
ortadan kalkıyor.

Payload'ı ayrıştırırken bir detay çıktı: Dataverse bu JSON'u WCF'in
`DataContractJsonSerializer`'ı ile üretiyor. Sözlükler `{key, value}` dizisi olarak geliyor,
SDK tipleri `__type` ile etiketleniyor ve tarihler `/Date(1787439173000)/` biçiminde.
`PayloadExtensions` sınıfı bu biçimleri çözüyor — Function projesinin Xrm SDK'ya referans
vermesine gerek kalmıyor.

### ALM

Solution, Azure DevOps pipeline'ı ile export edilip **unpack** ediliyor. Böylece tablolar,
formlar, plugin step'leri ve webhook kayıtları XML dosyası olarak sürüm kontrolüne giriyor.

Dataverse'te bir alan eklediğinde bu veritabanına bir satır olarak yazılıyor — dosya yok,
dolayısıyla Git yok. Unpack bu sorunu çözüyor.

---

## Kurulum

### Gereksinimler

- .NET 8 SDK
- .NET Framework 4.6.2 Developer Pack (plugin projesi için)
- Node.js LTS (PCF kontrolü için)
- Power Platform CLI (`pac`)
- Bir Dataverse ortamı

### API

```bash
cd src/CrmLeadApi
dotnet restore
```

`appsettings.example.json` dosyasını `appsettings.json` olarak kopyalayın ve ortam
adresinizi girin:

```json
{
  "Dataverse": {
    "Url": "https://<ortaminiz>.crm4.dynamics.com",
    "TenantId": "<tenant-id>"
  }
}
```

Yerel geliştirmede Azure CLI ile oturum açın:

```bash
az login --tenant <tenant-id>
dotnet run
```

Swagger: `https://localhost:7078/swagger`

Bağlantıyı doğrulamak için `GET /Health/dataverse` — dönen `UserId`, Dataverse'teki
uygulama kullanıcısının kimliğidir.

### Plugin'ler

```bash
cd src/CrmLeadApi.Plugins
dotnet build --configuration Release
```

Assembly'nin **strong name ile imzalanmış** olması gerekir; Dataverse imzasız assembly
kabul etmiyor.

Kayıt için Plugin Registration Tool kullanın. Step ve image ayarları:
[docs/plugin-registration.md](docs/plugin-registration.md)

### Testler

```bash
cd tests/CrmLeadApi.Plugins.Tests
dotnet test
```

### PCF kontrolü

```bash
cd src/LeadScoreControl
npm install
npm run build
npm start watch    # tarayıcıda yerel test
```

---

## Öğrenilen dersler

Bu projeyi kurarken karşılaştığım ve belgeye yansımayan noktalar:

**Managed identity'de iki farklı GUID var.** Azure'daki Kimlik sayfası *Nesne Kimliği*'ni
gösteriyor, Power Platform ise *Uygulama Kimliği* arıyor. Doğru değer Entra ID → Kurumsal
uygulamalar altında.

**`ServiceClient`'ın token geri çağırma fonksiyonuna sorgu parametreli tam URL geliyor.**
Olduğu gibi scope'a koyarsanız `scope is not in expected format` hatası alırsınız; scope'u
temel adresten üretmek gerekiyor.

**PCF manifest hataları sessiz.** Desteklenmeyen bir tip kombinasyonu (`TwoOptions` +
`usage="input"`) kullandığınızda tip üretimi başarısız oluyor ama derleyici alakasız bir
"module bulunamadı" hatası veriyor.

**Custom API parametre adlarında nokta kullanılamıyor.** Dataverse parametre adlarını
`uniquename` üzerinden üretiyor; OData ise nokta içeren özellik adını kabul etmiyor.

---

## Lisans

MIT — bkz. [LICENSE](LICENSE)
