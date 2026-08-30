using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text;
using System.Text.Json;

namespace CrmLeadApi.Webhooks.Services;

/// <summary>
/// Lead skorlama icin LLM istemcisi (Google Gemini).
///
/// NEDEN responseSchema, NEDEN "JSON dondur" DEGIL:
/// Modele metin icinde "JSON dondur" demek yeterli degil - bazen aciklama
/// ekliyor, bazen markdown blogu icine sariyor, bazen alan adini degistiriyor.
/// Cikan metni ayristirmak icin yazilan kod kirilgan oluyor.
///
/// responseMimeType + responseSchema ile modele bir sema veriyorsun ve model
/// o semaya uymak zorunda kaliyor. CRM alanina yazacagin bir deger uretirken
/// bu fark kritik: bicim garantisi olmayan bir cevabi dogrudan veritabanina
/// yazamazsin.
///
/// MALIYET VE KOTA:
/// Ucretsiz katmanda model basina dakikalik ve gunluk istek siniri var.
/// Sinir asilinca 429 doner. Uretimde su sorular sorulur:
///   - Her kayitta mi cagrilmali, yoksa belirli kosullarda mi?
///   - Hangi model yeterli? Bu is icin Flash fazlasiyla yeterli.
///   - Ayni girdi tekrar gelirse cache'lenebilir mi?
/// </summary>
public interface ILeadScoringService
{
    Task<LeadScore?> SkorlaAsync(LeadOzeti lead, CancellationToken ct = default);
}

public record LeadOzeti(
    string? Konu,
    string? AdSoyad,
    string? Unvan,
    string? Firma,
    string? Eposta,
    string? Telefon,
    string? Aciklama,
    decimal? TahminiTutar,
    string? Kaynak,
    string? Sektor);

public record LeadScore(int Skor, string Gerekce, string Oncelik);

public class GeminiLeadScoringService : ILeadScoringService
{
    private readonly HttpClient _http;
    private readonly ILogger<GeminiLeadScoringService> _logger;
    private readonly string _model;
    private readonly string _apiKey;

    private const string SistemTalimati = """
        Sen bir B2B satis analistisin. Sana verilen lead bilgilerini degerlendirip
        0-100 arasi bir oncelik skoru uretiyorsun.

        Degerlendirme olcutleri:
        - Iletisim bilgisi eksiksizligi (e-posta ve telefon varsa daha yuksek)
        - Tahmini tutarin buyuklugu
        - Kaynak kanalin niteligi (referans > web formu > satin alinmis liste)
        - Sektor uyumu

        Kurallar:
        - Gerekceyi tek cumlede, en fazla 20 kelimeyle yaz.
        - Veri eksikse skoru dusur ama sifir verme; eksik veri belirsizliktir,
          olumsuzluk degil.
        - Tahminde bulunma. Verilmeyen bir bilgiyi varsaymadan degerlendir.
        - Oncelik degeri skorla tutarli olmali: 0-39 Dusuk, 40-69 Orta, 70-100 Yuksek.
        """;

    public GeminiLeadScoringService(
        HttpClient http,
        IConfiguration config,
        ILogger<GeminiLeadScoringService> logger)
    {
        _logger = logger;
        _model = config["Gemini:Model"] ?? "gemini-2.5-flash";
        _apiKey = config["Gemini:ApiKey"]
            ?? throw new InvalidOperationException("Gemini:ApiKey tanimli degil.");

        _http = http;
        _http.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
        _http.DefaultRequestHeaders.Add("x-goog-api-key", _apiKey);
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<LeadScore?> SkorlaAsync(LeadOzeti lead, CancellationToken ct = default)
    {
        var istek = new
        {
            system_instruction = new
            {
                parts = new[] { new { text = SistemTalimati } }
            },

            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = LeadMetni(lead) } }
                }
            },

            generationConfig = new
            {
                temperature = 0.2,          // dusuk sicaklik: tutarli skorlar
                maxOutputTokens = 512,

                // Yapilandirilmis cikti garantisi
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        skor = new
                        {
                            type = "INTEGER",
                            description = "0 ile 100 arasi oncelik skoru"
                        },
                        gerekce = new
                        {
                            type = "STRING",
                            description = "Tek cumlelik gerekce, en fazla 20 kelime"
                        },
                        oncelik = new
                        {
                            type = "STRING",
                            @enum = new[] { "Dusuk", "Orta", "Yuksek" }
                        }
                    },
                    required = new[] { "skor", "gerekce", "oncelik" }
                }
            }
        };

        var govde = new StringContent(
            JsonSerializer.Serialize(istek),
            Encoding.UTF8,
            "application/json");

        var yol = $"v1beta/models/{_model}:generateContent";
        try
        {
            var cevap = await _http.PostAsync(yol, govde, ct);
            var metin = await cevap.Content.ReadAsStringAsync(ct);

            if (!cevap.IsSuccessStatusCode)
            {
                // 429: kota asildi. Ucretsiz katmanda dakikalik/gunluk sinir var.
                _logger.LogError("Gemini API hatasi {Kod}: {Govde}", cevap.StatusCode, metin);
                return null;
            }

            _logger.LogInformation("Gemini ham cevap: {Cevap}", metin);
            return CevabiAyristir(metin);
        }
        catch (TaskCanceledException)
        {
            _logger.LogWarning("Gemini API zaman asimi.");
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gemini API cagrisi basarisiz: {Mesaj}", ex.Message);
            return null;
        }
    }

    private static string LeadMetni(LeadOzeti lead)
    {
        var sb = new StringBuilder("Asagidaki lead'i degerlendir:\n\n");

        sb.AppendLine($"Konu: {lead.Konu ?? "belirtilmemis"}");
        sb.AppendLine($"Ad soyad: {lead.AdSoyad ?? "belirtilmemis"}");
        sb.AppendLine($"Unvan: {lead.Unvan ?? "belirtilmemis"}");
        sb.AppendLine($"Firma: {lead.Firma ?? "belirtilmemis"}");
        sb.AppendLine($"E-posta: {(string.IsNullOrWhiteSpace(lead.Eposta) ? "yok" : "var")}");
        sb.AppendLine($"Telefon: {(string.IsNullOrWhiteSpace(lead.Telefon) ? "yok" : "var")}");
        sb.AppendLine($"Tahmini tutar: {(lead.TahminiTutar.HasValue ? lead.TahminiTutar.Value.ToString("N0") + " TL" : "belirtilmemis")}");
        sb.AppendLine($"Kaynak: {lead.Kaynak ?? "belirtilmemis"}");
        sb.AppendLine($"Sektor: {lead.Sektor ?? "belirtilmemis"}");

        if (!string.IsNullOrWhiteSpace(lead.Aciklama))
            sb.AppendLine($"\nAciklama: {lead.Aciklama}");

        return sb.ToString();
    }

    /// <summary>
    /// Gemini cevabinda metin su yolda: candidates[0].content.parts[0].text
    /// responseSchema kullandigimiz icin bu metin gecerli JSON.
    /// </summary>
    private LeadScore? CevabiAyristir(string ham)
    {
        using var doc = JsonDocument.Parse(ham);

        if (!doc.RootElement.TryGetProperty("candidates", out var adaylar)) return null;
        if (adaylar.GetArrayLength() == 0) return null;

        var ilk = adaylar[0];

        if (!ilk.TryGetProperty("content", out var icerik)) return null;
        if (!icerik.TryGetProperty("parts", out var parcalar)) return null;
        if (parcalar.GetArrayLength() == 0) return null;
        if (!parcalar[0].TryGetProperty("text", out var metin)) return null;

        var jsonMetin = metin.GetString();
        if (string.IsNullOrWhiteSpace(jsonMetin))
        {
            _logger.LogWarning("Gemini bos cevap dondu.");
            return null;
        }

        using var ic = JsonDocument.Parse(jsonMetin);
        var kok = ic.RootElement;

        var skor = kok.TryGetProperty("skor", out var s) ? s.GetInt32() : 0;
        var gerekce = kok.TryGetProperty("gerekce", out var g) ? g.GetString() : "";
        var oncelik = kok.TryGetProperty("oncelik", out var o) ? o.GetString() : "Orta";

        // Model semaya uysa bile siniri kendimiz de dogruluyoruz.
        skor = Math.Clamp(skor, 0, 100);

        _logger.LogInformation("Skor: {Skor} | Oncelik: {Oncelik} | {Gerekce}",
            skor, oncelik, gerekce);

        return new LeadScore(skor, gerekce ?? "", oncelik ?? "Orta");
    }
}
