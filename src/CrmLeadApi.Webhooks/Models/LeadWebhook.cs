using System.Net;
using System.Text.Json;
using CrmLeadApi.Webhooks.Models;
using CrmLeadApi.Webhooks.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace CrmLeadApi.Webhooks;

/// <summary>
/// Dataverse Webhook alicisi + AI skorlama.
///
/// ZINCIR:
///   D365'te lead olusur
///     -> Dataverse webhook'u tetikler (asenkron, PostOperation)
///     -> Bu Function payload'i ayristirir
///     -> Gemini API'ye skorlama icin gonderir
///     -> Donen skoru Lead kaydina geri yazar
///     -> PCF kontrolu formda renkli gosterir
///
/// LLM CAGRISI NEDEN BURADA, NEDEN PLUGIN'DE DEGIL:
///
///   1. Sure. Sandbox'ta 2 dakika siniri var. LLM cagrisi normalde 1-3 saniye
///      surer ama model yavaslarsa ya da yeniden denemek gerekirse bu sinir
///      riskli hale gelir.
///
///   2. Kutuphane. Sandbox harici bagimlilik yukleyemez. HttpClient kullanmak
///      icin bile elle JSON ayristirmak gerekir.
///
///   3. Transaction. Senkron plugin'de yapilan HTTP cagrisi transaction'i
///      uzatir. Model yavasladiginda her lead kaydi bekler.
///
///   4. Geri alinamazlik. Cagri basarili olup transaction rollback olursa
///      karsi tarafta islem yapilmis, Dataverse'te kayit yok olur.
///
/// Webhook bu dortunu birden cozuyor.
/// </summary>
public class LeadWebhook
{
    private readonly ILogger<LeadWebhook> _logger;
    private readonly ILeadScoringService _skorlama;
    private readonly IDataverseWriter _yazici;

    private static readonly JsonSerializerOptions Ayarlar = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public LeadWebhook(
        ILogger<LeadWebhook> logger,
        ILeadScoringService skorlama,
        IDataverseWriter yazici)
    {
        _logger = logger;
        _skorlama = skorlama;
        _yazici = yazici;
    }

    [Function("LeadWebhook")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "lead")]
        HttpRequestData request,
        CancellationToken ct)
    {
        var govde = await new StreamReader(request.Body).ReadToEndAsync(ct);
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

        // Sonsuz dongu korumasi: skoru yazdigimizda Update tetiklenecek.
        // O Update tekrar bu webhook'u cagirirsa Depth artar.
        if (context.Depth > 1)
        {
            _logger.LogInformation("Depth {Depth} > 1, atlanýyor.", context.Depth);
            return await Tamam(request);
        }

        var hedef = context.Girdi("Target");
        if (hedef is null)
        {
            _logger.LogWarning("Target bulunamadi.");
            return await Tamam(request);
        }

        var lead = hedef.Value;
        var leadId = lead.Kimlik() ?? context.PrimaryEntityId;

        var ozet = new LeadOzeti(
    Konu: lead.Metin("subject"),
    AdSoyad: lead.Metin("fullname")
             ?? $"{lead.Metin("firstname")} {lead.Metin("lastname")}".Trim(),
    Unvan: lead.Metin("jobtitle"),
    Firma: lead.Metin("companyname"),
    Eposta: lead.Metin("emailaddress1"),
    Telefon: lead.Metin("mobilephone")
             ?? lead.Metin("telephone1")
             ?? lead.Metin("telephone2"),
    Aciklama: lead.Metin("description"),
    TahminiTutar: lead.Sayi("estimatedamount"),
    Kaynak: lead.BicimliDeger("leadsourcecode"),
    Sektor: lead.BicimliDeger("industrycode"));

        _logger.LogInformation("Skorlaniyor: {LeadId} | {AdSoyad}", leadId, ozet.AdSoyad);

        var skor = await _skorlama.SkorlaAsync(ozet, ct);

        if (skor is null)
        {
            // LLM cagrisi basarisiz oldu. 200 donuyoruz cunku Dataverse'in
            // sonsuza kadar tekrar denemesini istemiyoruz - kalici bir hata
            // olabilir. Sorun loglandi, izleme uzerinden takip edilir.
            _logger.LogWarning("Skor uretilemedi, kayit guncellenmeyecek.");
            return await Tamam(request);
        }

        await _yazici.SkorYazAsync(leadId, skor.Skor, skor.Gerekce, ct);

        _logger.LogInformation(
            "Tamamlandi. Lead {LeadId} | Skor {Skor} | {Oncelik} | {Gerekce}",
            leadId, skor.Skor, skor.Oncelik, skor.Gerekce);

        return await Tamam(request);
    }

    private static async Task<HttpResponseData> Tamam(HttpRequestData request)
    {
        var cevap = request.CreateResponse(HttpStatusCode.OK);
        await cevap.WriteStringAsync("ok");
        return cevap;
    }
}
