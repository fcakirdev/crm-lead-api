using System.Net;
using System.Text.Json;
using CrmLeadApi.Webhooks.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace CrmLeadApi.Webhooks;

/// <summary>
/// Dataverse Webhook alicisi.
///
/// NEDEN PLUGIN ICINDEN HTTP CAGIRMAK YERINE BU:
///  - Sandbox'in 2 dakika calisma siniri ve harici kutuphane yasagi yok
///  - Basarisiz olursa Dataverse ustel geri cekilmeyle tekrar deniyor
///  - Bagimsiz olcekleniyor, CRM kaynaklarini tuketmiyor
///  - Bagimsiz deploy ediliyor, plugin assembly'sine dokunmuyorsun
///  - Application Insights ile gercek gorunurluk var
///
/// KIMLIK DOGRULAMA:
/// Webhook kaydinda WebhookKey secildiginde Dataverse anahtari ?code=... olarak
/// ekliyor. AuthorizationLevel.Function ile Azure zaten bu kontrolu yapiyor;
/// yanlis anahtarla gelen istek koda hic ulasmiyor.
/// </summary>
public class LeadWebhook
{
    private readonly ILogger<LeadWebhook> _logger;

    private static readonly JsonSerializerOptions Ayarlar = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public LeadWebhook(ILogger<LeadWebhook> logger) => _logger = logger;

    [Function("LeadWebhook")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "lead")]
        HttpRequestData request)
    {
        var govde = await new StreamReader(request.Body).ReadToEndAsync();

        _logger.LogInformation("Dataverse webhook alindi. Uzunluk: {Uzunluk}", govde.Length);

        RemoteExecutionContext? context;
        try
        {
            context = JsonSerializer.Deserialize<RemoteExecutionContext>(govde, Ayarlar);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Govde ayristirilamadi.");
            return request.CreateResponse(HttpStatusCode.BadRequest);
        }

        if (context is null)
            return request.CreateResponse(HttpStatusCode.BadRequest);

        _logger.LogInformation(
            "Message={Message} | Entity={Entity} | Stage={Stage} | Mode={Mode} | Depth={Depth}",
            context.MessageName,
            context.PrimaryEntityName,
            context.Stage,
            context.Mode == 0 ? "Sync" : "Async",
            context.Depth);

        // --- Target'i cikar ---
        var hedef = context.Girdi("Target");

        if (hedef is null)
        {
            _logger.LogWarning("InputParameters icinde Target yok.");
            return request.CreateResponse(HttpStatusCode.OK);
        }

        var lead = hedef.Value;

        var leadId = lead.Kimlik() ?? context.PrimaryEntityId;
        var konu = lead.Metin("subject");
        var ad = lead.Metin("firstname");
        var soyad = lead.Metin("lastname");
        var tamAd = lead.Metin("fullname");
        var eposta = lead.Metin("emailaddress1");
        var telefon = lead.Metin("telephone1");
        var tutar = lead.Sayi("estimatedamount");
        var kaynak = lead.Sayi("leadsourcecode");
        var kaynakMetin = lead.BicimliDeger("leadsourcecode");
        var olusturma = lead.Tarih("createdon");
        var sahip = lead.Referans("ownerid");

        _logger.LogInformation(
            "Lead {LeadId} | {TamAd} | Konu: {Konu}",
            leadId, tamAd ?? $"{ad} {soyad}".Trim(), konu);

        _logger.LogInformation(
            "Iletisim: {Eposta} / {Telefon} | Tutar: {Tutar} | Kaynak: {Kaynak} ({KaynakMetin})",
            eposta ?? "-", telefon ?? "-", tutar, kaynak, kaynakMetin ?? "-");

        _logger.LogInformation(
            "Olusturma (UTC): {Olusturma} | Sahip: {Sahip}",
            olusturma, sahip?.Name ?? sahip?.Id.ToString() ?? "-");

        // --- Is mantigi buraya ---
        // Ornekler: pazarlama otomasyonuna gonder, SMS tetikle,
        // Service Bus kuyruguna birak, baska bir sisteme senkronize et.
        //
        // Burada Newtonsoft, Polly, HttpClient gibi istedigin kutuphaneyi
        // kullanabilirsin. Plugin sandbox'inda bunlarin hicbiri mumkun degildi.

        await Task.CompletedTask;

        // 200 disinda bir kod donersen Dataverse yeniden deneyecek.
        // Kalici bir hata varsa (gecersiz veri gibi) 200 donup hatayi
        // kendi tarafinda loglamak daha dogru; aksi halde ayni istek
        // sonsuza kadar tekrar edilir.
        var cevap = request.CreateResponse(HttpStatusCode.OK);
        await cevap.WriteStringAsync("ok");
        return cevap;
    }
}
