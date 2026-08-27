# Plugin Kayıt Rehberi

## Proje kurulumu

1. **Class Library (.NET Framework)** projesi — Framework **4.6.2**. .NET 8 çalışmaz, sandbox .NET Core barındırmaz.
2. Tek paket: `Install-Package Microsoft.CrmSdk.CoreAssemblies`
   Başka paket ekleme. Sandbox harici bağımlılık yükleyemez; assembly kendi kendine yeterli olmalı.
3. Properties → Signing → **Sign the assembly** → New → `PluginKey`, parola koyma.
   Strong name olmadan Dataverse assembly'yi reddeder.
4. Build → `bin\Debug\CrmLeadApi.Plugins.dll`

## Kayıt aracı

```
dotnet tool install --global Microsoft.PowerApps.CLI.Tool
pac tool prt
```

Create New Connection → Office 365 → **kendi kullanıcınla** giriş (Application User ile değil).

Register → Register New Assembly:
- Isolation Mode: **Sandbox**
- Location: **Database**

---

## Step ayarları

| Sınıf | Message | Entity | Stage | Mode | Images |
|---|---|---|---|---|---|
| `PreValidateLeadDelete` | Delete | lead | PreValidation (10) | Sync | — |
| `PreLeadCreate` | Create | lead | PreOperation (20) | Sync | — |
| `PostLeadCreate` | Create | lead | PostOperation (40) | Sync | PostImage |
| `PreLeadUpdate` | Update | lead | PreOperation (20) | Sync | PreImage |
| `PostLeadUpdate` | Update | lead | PostOperation (40) | **Async** | PreImage + PostImage |
| `PostLeadQualify` | QualifyLead | lead | PostOperation (40) | Sync | — |
| `PostLeadAssign` | Assign | lead | PostOperation (40) | Async | — |
| `PreContactRetrieveMultiple` | RetrieveMultiple | contact | PreOperation (20) | Sync | — |
| `PreContactAssociate` | Associate | **(boş bırak)** | PreOperation (20) | Sync | — |
| `AsyncLeadWebhook` | Create | lead | PostOperation (40) | **Async** | — |
| `ConvertLeadToOpportunity` | — | — | MainOperation (30) | — | Custom API üzerinden bağlanır |

### Image alanları

**PostLeadCreate → PostImage:** `subject, firstname, lastname, ownerid, telephone1`

**PreLeadUpdate → PreImage:** `statecode, statuscode, telephone1, emailaddress1, estimatedamount, ownerid`
Filtering Attributes: `telephone1, emailaddress1, estimatedamount, statuscode`

**PostLeadUpdate → PreImage + PostImage:** `statuscode, estimatedamount, ownerid, subject`
Filtering Attributes: `statuscode, estimatedamount, ownerid`

### AsyncLeadWebhook — Secure Configuration

```json
{"url":"https://furkan-test-api-....azurewebsites.net/hooks/lead","apiKey":"..."}
```

Secure Configuration solution export'una dahil edilmez; hassas değerler buraya girilir. Unsecure Configuration ise export'ta görünür.

---

## Custom API kaydı

Power Apps → Solutions → çözümün içinde → New → Automation → Custom API.

| Alan | Değer |
|---|---|
| Unique Name | `fc_ConvertLeadToOpportunity` |
| Name / Display Name | Convert Lead To Opportunity |
| Binding Type | Global |
| Is Function | No |
| Enabled for Workflow | No |
| Allowed Custom Processing Step Type | Async Only |
| Plugin Type | `CrmLeadApi.Plugins.CustomApi.ConvertLeadToOpportunity` |

**Request Parameters** (Custom API Request Parameter tablosu):

| Unique Name | Type | Zorunlu |
|---|---|---|
| `LeadId` | EntityReference | Evet |
| `EstimatedAmount` | Decimal | Hayır |
| `CloseLead` | Boolean | Hayır |

**Response Properties:**

| Unique Name | Type |
|---|---|
| `OpportunityId` | Guid |
| `Message` | String |

Çağırma — Web API:
```
POST /api/data/v9.2/fc_ConvertLeadToOpportunity
{ "LeadId": { "@odata.type":"Microsoft.Dynamics.CRM.lead", "leadid":"..." },
  "EstimatedAmount": 250000, "CloseLead": true }
```

Çağırma — .NET (senin API'nden):
```csharp
var req = new OrganizationRequest("fc_ConvertLeadToOpportunity");
req["LeadId"] = new EntityReference("lead", leadId);
req["EstimatedAmount"] = 250000m;
req["CloseLead"] = true;

var resp = await _dataverse.Client.ExecuteAsync(req);
var opportunityId = (Guid)resp["OpportunityId"];
```

---

## Pipeline referansı

```
PreValidation (10)    Transaction DIŞINDA. İşlemi tamamen reddedeceksen burası.
                      Cascade işlemleri henüz başlamamıştır.
        │
   [transaction başlar]
        │
PreOperation (20)     Kayıt henüz yazılmadı. Target'a yazmak yeterli,
                      ayrıca Update çağırmaya gerek yok.
        │
MainOperation (30)    Platformun kendi işi. Sadece Custom API buraya girer.
        │
PostOperation (40)    Kayıt yazıldı, Id oluştu. Bağlı kayıt oluşturmak için burası.
                      Senkronsa hâlâ transaction içinde — hata rollback yapar.
        │
   [transaction biter]
        │
Asenkron adımlar      Transaction dışında, sıraya alınarak çalışır.
                      Hata ana işlemi geri almaz, System Jobs'ta görünür.
```

## Sık yapılan hatalar

**Update plugininde Target'tan değişmeyen alanı okumak.** Target sadece değişen alanları taşır. Kullanıcı yalnızca telefonu değiştirdiyse Target'ta e-posta yoktur ve `null` döner — "e-posta silinmiş" sanılır. Değişmeyen değerler için PreImage kullan.

**Senkron plugin içinde HTTP çağrısı.** Transaction'ı uzatır, timeout riski yaratır ve rollback olursa karşı sistemde kayıt kalır. Asenkron adıma veya Webhook'a taşı.

**Depth kontrolü koymamak.** Kendi tablosuna yazan bir plugin kendini tetikler. `PluginBase` bunu `MaxDepth` ile kesiyor.

**PostOperation'da Target'a yazmak.** Kayıt zaten yazıldı; Target'a yapılan değişiklik hiçbir şey yapmaz. Açıkça `Update` çağırmak gerekir — ki bu da Depth'i artırır.

**Filtering Attributes tanımlamamak.** Plugin her Update'te çalışır, sistemi gereksiz yere yavaşlatır.

**`SetStateRequest` kullanmak.** Deprecated. `statecode` ve `statuscode`'u normal `Update` ile yaz.

**RetrieveMultiple plugininde ağır iş yapmak.** Her liste, lookup ve rapor sorgusunda çalışır. İçinde sorgu çalıştırmaktan kaçın.

---

## Test ve teşhis

**Trace log'u aç:** Power Platform Admin Center → Environment → Settings → Product → Privacy + Security → Plugin trace log: **All**.

Ardından Advanced Find veya `plugintracelog` tablosundan çıktıları oku. Sandbox'ta debugger yok; `ITracingService` tek görünürlük aracın.

**Profiler:** Plugin Registration Tool → Install Profiler → step'i profile et → hatayı yakala → Visual Studio'da gerçek context ile debug et. Üretim hatalarını yerelde yeniden üretmenin tek pratik yolu bu.
