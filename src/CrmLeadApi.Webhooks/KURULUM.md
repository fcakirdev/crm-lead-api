# Dataverse Webhook → Azure Function

## Neden bu mimari

`AsyncLeadWebhook` plugin'inde `HttpWebRequest` ile dış sisteme çağrı yapıyorduk. Çalışır ama üretimde tercih edilen yol bu değil:

| Sorun | Plugin içinden HTTP | Webhook → Function |
|---|---|---|
| Çalışma süresi | Sandbox'ta 2 dakika sınırı | Sınır yok (Consumption'da 10 dk, ayarlanabilir) |
| Harici kütüphane | Kullanılamaz, assembly kendi kendine yeterli olmalı | Serbest — Newtonsoft, Polly, HttpClient |
| Yeniden deneme | Elle yazmalısın | Dataverse üstel geri çekilmeyle otomatik dener |
| Ölçeklenme | CRM kaynaklarını tüketir | Bağımsız ölçeklenir |
| Dağıtım | Assembly yeniden derlenip yüklenir | Function bağımsız deploy edilir |
| Hata ayıklama | Yalnızca trace log | Application Insights, canlı log akışı |

Webhook, plugin'in yerini almıyor — **plugin'in içindeki HTTP çağrısının** yerini alıyor. İş kuralları, doğrulama, veri değiştirme hâlâ plugin işi.

---

## 1. Visual Studio projesi

**File → New → Project → Azure Functions**

- Name: `CrmLeadApi.Webhooks`
- Functions worker: **.NET 8.0 Isolated (Long Term Support)**
- Function: **Http trigger**
- Authorization level: **Function**

`Function1.cs`'i sil, bu klasördeki iki dosyayı ekle:
- `RemoteExecutionContext.cs` → `Models` klasörüne
- `LeadWebhook.cs` → kök dizine

Ek paket gerekmiyor; `System.Text.Json` .NET 8 ile geliyor.

## 2. Yerel test

`F5` ile çalıştır. Konsolda şuna benzer bir satır çıkacak:

```
Functions:
  LeadWebhook: [POST] http://localhost:7071/api/lead
```

Postman'den örnek bir gövdeyle POST atarak modelin doğru ayrıştırdığını görebilirsin. Gerçek payload'ı görmek için önce Azure'a deploy edip Dataverse'ten tetiklemek daha pratik.

## 3. Azure'a yayınla

Proje → sağ tık → **Publish** → Azure → Azure Function App (Windows) → `furkan-crm-webhook` seç → Finish → **Publish**.

## 4. Function anahtarını al

Azure Portal → Function App → **Functions** → `LeadWebhook` → **Function Keys** → `default` anahtarını kopyala.

Uç nokta adresi:

```
https://furkan-crm-webhook.azurewebsites.net/api/lead?code=<ANAHTAR>
```

## 5. Webhook'u Dataverse'e kaydet

XrmToolBox → Plugin Registration → **Register → Register New Web Hook**

| Alan | Değer |
|---|---|
| Name | `LeadWebhook` |
| Endpoint URL | `https://furkan-crm-webhook.azurewebsites.net/api/lead` |
| Authentication | **WebhookKey** |
| Value | Function anahtarı |

`WebhookKey` seçildiğinde Dataverse anahtarı `?code=` olarak ekliyor — Azure Function'ın kendi anahtar sistemiyle birebir uyuşuyor. Bu yüzden en pratik seçenek bu.

## 6. Step kaydet

Oluşan `LeadWebhook` kaydına sağ tık → **Register New Step**

| Alan | Değer |
|---|---|
| Message | `Create` |
| Primary Entity | `lead` |
| Event Pipeline Stage | **PostOperation** |
| Execution Mode | **Asynchronous** |

Webhook'lar yalnızca asenkron çalışır — senkron seçeneği gri gelir. Mantıklı: dış sistem çağrısı transaction içinde olmamalı.

## 7. Test

D365'te yeni bir lead oluştur. Ardından:

Azure Portal → Function App → **Log stream** (canlı log akışı)

Şuna benzer satırlar görmelisin:

```
Dataverse webhook alindi. Uzunluk: 4231
Message=Create | Entity=lead | Stage=40 | Mode=Async | Depth=1 | Org=...
Lead 3f2a... | Ahmet Yilmaz | test@ornek.com | 5551112233 | Konu: ...
```

Log gelmiyorsa: Dataverse tarafında **Settings → System Jobs** listesine bak, webhook işi hatalı görünüyorsa mesajı orada.

---

## Payload yapısı

Dataverse serileştirilmiş SDK tiplerini gönderiyor. Bilmen gereken üç sarmalama:

```json
"OptionSetValue"  → { "Value": 8 }
"Money"           → { "Value": 250000.00 }
"EntityReference" → { "Id": "...", "LogicalName": "systemuser", "Name": "Furkan" }
```

`Attributes` da sözlük değil, iki paralel dizi:

```json
"Attributes": {
  "Keys":   ["subject", "emailaddress1", "leadsourcecode"],
  "Values": ["Yeni Talep", "test@ornek.com", { "Value": 8 }]
}
```

`EntityJsonExtensions` içindeki `Metin()` ve `Sayi()` metotları bu yapıyı çözüyor. Bu sayede Function projesinin Xrm SDK'ya referans vermesine gerek kalmıyor — .NET 8'de zaten SDK tam desteklenmiyor.

---

## Plugin ne zaman, webhook ne zaman

**Plugin kalsın:**
- İş kuralı doğrulaması, işlemi reddetme
- Kaydın alanlarını değiştirme
- Aynı transaction içinde bağlı kayıt oluşturma
- Dataverse içinde kalan her şey

**Webhook'a taşı:**
- Dış sisteme HTTP çağrısı
- Uzun süren işlemler
- Harici kütüphane gerektiren işler
- Bağımsız ölçeklenmesi gereken entegrasyonlar

`AsyncLeadWebhook` plugin'ini artık silebilirsin — yerini doğru mimari aldı.
