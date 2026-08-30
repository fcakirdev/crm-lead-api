using System.Net;
using System.Text.Json;
using CrmLeadApi.Webhooks.Models;
using CrmLeadApi.Webhooks.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace CrmLeadApi.Webhooks;

/// <summary>
/// Servis kaydi kapandiginda calisir.
///
/// ZINCIR:
///   Case cozumlenir (statecode -> Resolved)
///     -> Dataverse webhook tetiklenir (asenkron, PostOperation)
///     -> Function musterinin arac bilgilerini ve son 12 aylik servis
///        gecmisini toplar
///     -> LLM iki ayri degerlendirme uretir
///     -> Satis sinyali Contact'a, servis sinyali Case'e yazilir
///
/// LEAD SKORLAMADAN FARKI:
/// Orada tek kaydin alanlarini gonderiyorduk. Burada iliskili kayitlari
/// toplayip bir zaman cizgisi olusturuyoruz. Tekrarlayan sikayet ve teshis
/// tutarsizligi ancak kayitlar arasindaki iliskiye bakarak gorulebiliyor.
/// </summary>
public class CaseKapanisWebhook
{
    private readonly ILogger<CaseKapanisWebhook> _logger;
    private readonly IServisVeriServisi _veri;
    private readonly IServisAnalizServisi _analiz;

    private static readonly JsonSerializerOptions Ayarlar = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CaseKapanisWebhook(
        ILogger<CaseKapanisWebhook> logger,
        IServisVeriServisi veri,
        IServisAnalizServisi analiz)
    {
        _logger = logger;
        _veri = veri;
        _analiz = analiz;
    }

    [Function("CaseKapanisWebhook")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "case-kapanis")]
        HttpRequestData request,
        CancellationToken ct)
    {
        var govde = await new StreamReader(request.Body).ReadToEndAsync(ct);
        _logger.LogInformation("Case webhook alindi. Uzunluk: {Uzunluk}", govde.Length);

        try
        {
            RemoteExecutionContext? context;
            try
            {
                context = JsonSerializer.Deserialize<RemoteExecutionContext>(govde, Ayarlar);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Govde ayristirilamadi.");
                return await Tamam(request);
            }

            if (context is null)
            {
                _logger.LogWarning("Context null.");
                return await Tamam(request);
            }

            _logger.LogInformation(
                "Message={Message} | Entity={Entity} | Stage={Stage} | Depth={Depth}",
                context.MessageName, context.PrimaryEntityName,
                context.Stage, context.Depth);

            // Sonsuz dongu korumasi. Sonuclari yazdigimizda Case uzerinde
            // Update tetikleniyor; Reactivate + Resolve zinciri derinligi
            // 3'e kadar cikarabiliyor.
            if (context.Depth > 3)
            {
                _logger.LogInformation("Depth {Depth} > 3, atlaniyor.", context.Depth);
                return await Tamam(request);
            }

            var caseId = context.PrimaryEntityId;
            if (caseId == Guid.Empty)
            {
                var hedef = context.Girdi("Target");
                caseId = hedef?.Kimlik() ?? Guid.Empty;
            }

            if (caseId == Guid.Empty)
            {
                _logger.LogWarning("Case kimligi bulunamadi.");
                return await Tamam(request);
            }

            _logger.LogInformation("Case kimligi: {CaseId}", caseId);

            var dosya = await _veri.DosyaGetirAsync(caseId, ct);
            if (dosya is null)
            {
                _logger.LogWarning("Musteri dosyasi olusturulamadi.");
                return await Tamam(request);
            }

            _logger.LogInformation(
                "Analiz ediliyor: {Musteri} | {Arac} | {Kayit} servis kaydi",
                dosya.AdSoyad, dosya.Model ?? "-", dosya.ServisGecmisi.Count);

            var sonuc = await _analiz.AnalizEtAsync(dosya, ct);
            if (sonuc is null)
            {
                // Model cagrisi basarisiz. 200 donuyoruz: Dataverse'in sonsuza
                // kadar tekrar denemesini istemiyoruz, hata izleme uzerinden
                // takip edilir.
                _logger.LogWarning("Analiz uretilemedi.");
                return await Tamam(request);
            }

            await _veri.SonucYazAsync(dosya, sonuc, ct);

            _logger.LogInformation("Tamamlandi: {Musteri}", dosya.AdSoyad);

            return await Tamam(request);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "HATA | Tip: {Tip} | Mesaj: {Mesaj} | Ic: {Ic}",
                ex.GetType().Name,
                ex.Message,
                ex.InnerException?.Message ?? "-");

            _logger.LogError("STACK: {Stack}", ex.StackTrace);

            return await Tamam(request);
        }
    }

    private static async Task<HttpResponseData> Tamam(HttpRequestData request)
    {
        var cevap = request.CreateResponse(HttpStatusCode.OK);
        await cevap.WriteStringAsync("ok");
        return cevap;
    }
}
