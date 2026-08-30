using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text;
using System.Text.Json;

namespace CrmLeadApi.Webhooks.Services;

/// <summary>
/// Servis gecmisinden iki ayri sinyal uretir.
///
/// Bu, lead skorlamadan farkli bir is: orada tek kaydin alanlarina bakiyorduk,
/// burada bir ZAMAN CIZGISI okuyoruz. Tekrarlayan sikayet, teshis tutarsizligi
/// ve harcama egilimi ancak kayitlar arasindaki iliskiye bakarak gorulebiliyor.
///
/// Kural motoruyla yazmak mumkun ama kirilgan: "ayni sikayet" tanimi metin
/// benzerligi gerektiriyor, "ayni islem yapilmis" tespiti cozum notlarini
/// okumayi gerektiriyor. Model bu iki isi dogal olarak yapiyor.
/// </summary>
public interface IServisAnalizServisi
{
    Task<ServisAnalizi?> AnalizEtAsync(MusteriDosyasi dosya, CancellationToken ct = default);
}

public class GeminiServisAnalizServisi : IServisAnalizServisi
{
    private readonly HttpClient _http;
    private readonly ILogger<GeminiServisAnalizServisi> _logger;
    private readonly string _model;

    private const string SistemTalimati = """
        Sen bir otomotiv bayisinin veri analistisin. Sana bir musterinin arac
        bilgileri ve servis gecmisi veriliyor. Iki ayri degerlendirme uretiyorsun.

        1) SATIS TARAFI - yenileme olasiligi (0-100)

        Bakacagin isaretler:
        - Arac yasi ve kilometre: yenileme donemi geldi mi
        - Garanti durumu: bittiyse ozel servise kacma riski var, ayni zamanda
          takas icin uygun donem
        - Onceki alim yillari: bu musterinin yenileme ritmi ne kadar
        - Son 12 ay onarim toplami: onarim maliyeti araca yatirim yapmayi
          anlamsiz kilacak seviyede mi
        - Servis sikligi: duzenli gelen musteri sadik musteridir

        2) SERVIS TARAFI - dikkat gerektiren durum var mi

        Bakacagin isaretler:
        - Ayni veya benzer sikayetin tekrar etmesi
        - Kisa araliklarla donus: ilk seferde cozulmemis is
        - Ayni semptoma ayni islemin tekrar yapilmasi: teshis yetersizligi
        - Ust uste yuksek faturalar: memnuniyetsizlik riski

        Kurallar:
        - Gerekceleri somut ver: rakam, tarih ve konu adi kullan.
        - Her gerekce en fazla iki cumle ve 200 karakter olsun.
        - Tahminde bulunma. Verilmeyen bir bilgiyi varsayma.
        - Periyodik bakimin tekrar etmesi normaldir, sorun degildir.
          Ariza onariminin tekrari sorundur.
        - Dikkat gerektiren durum yoksa bunu acikca belirt, sorun uydurma.
        - Skor 0 verme. Yenileme sinyali yoksa bile 5-15 arasi bir taban deger ver;
          hicbir musteri sifir olasilikla degildir.
        - Yeni arac, dusuk kilometre ve devam eden garanti dusuk skor gerektirir,
          sifir degil.
        """;

    public GeminiServisAnalizServisi(
        HttpClient http,
        IConfiguration config,
        ILogger<GeminiServisAnalizServisi> logger)
    {
        _logger = logger;
        _model = config["Gemini:Model"] ?? "gemini-3.6-flash";

        var apiKey = config["Gemini:ApiKey"]
            ?? throw new InvalidOperationException("Gemini:ApiKey tanimli degil.");

        _http = http;
        _http.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");

        // Anahtar header'da. Query parametresinde olsaydi HttpClient'in kendi
        // logu tam URL'i yazacak ve anahtar Application Insights'a dusecekti.
        _http.DefaultRequestHeaders.Add("x-goog-api-key", apiKey);
        _http.Timeout = TimeSpan.FromSeconds(45);
    }

    public async Task<ServisAnalizi?> AnalizEtAsync(
        MusteriDosyasi dosya, CancellationToken ct = default)
    {
        var istek = new
        {
            system_instruction = new { parts = new[] { new { text = SistemTalimati } } },

            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = DosyaMetni(dosya) } }
                }
            },

            generationConfig = new
            {
                temperature = 0.2,
                maxOutputTokens = 2048,
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        yenilemeOlasiligi = new
                        {
                            type = "INTEGER",
                            description = "0-100 arasi yeni arac alma olasiligi"
                        },
                        yenilemeGerekcesi = new
                        {
                            type = "STRING",
                            description = "Somut rakamlarla, en fazla iki cumle"
                        },
                        dikkatGerektiren = new
                        {
                            type = "BOOLEAN",
                            description = "Servis tarafinda mudahale gerektiren durum var mi"
                        },
                        servisUyarisi = new
                        {
                            type = "STRING",
                            description = "Tekrarlayan sorun veya risk aciklamasi; yoksa durumu belirt"
                        }
                    },
                    required = new[]
                    {
                        "yenilemeOlasiligi", "yenilemeGerekcesi",
                        "dikkatGerektiren", "servisUyarisi"
                    }
                }
            }
        };

        var govde = new StringContent(
            JsonSerializer.Serialize(istek), Encoding.UTF8, "application/json");

        try
        {
            var cevap = await _http.PostAsync(
                $"v1beta/models/{_model}:generateContent", govde, ct);

            var metin = await cevap.Content.ReadAsStringAsync(ct);

            if (!cevap.IsSuccessStatusCode)
            {
                _logger.LogError("Gemini hatasi {Kod}: {Govde}", cevap.StatusCode, metin);
                return null;
            }

            return Ayristir(metin);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gemini cagrisi basarisiz: {Mesaj}", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Baglami modele okunabilir bicimde veriyoruz.
    ///
    /// Ham JSON gondermek yerine duz metin tercih edildi: model icin okunmasi
    /// daha kolay ve token maliyeti daha dusuk. Ayrica hesaplanabilir degerleri
    /// (arac yasi, toplam harcama, gun farki) kendimiz hesaplayip veriyoruz -
    /// modelin aritmetik yapmasina guvenmek gereksiz risk.
    /// </summary>
    private static string DosyaMetni(MusteriDosyasi d)
    {
        var sb = new StringBuilder();

        sb.AppendLine("MUSTERI VE ARAC");
        sb.AppendLine($"Ad soyad: {d.AdSoyad}");
        sb.AppendLine($"Arac: {d.Model ?? "belirtilmemis"} ({d.Plaka ?? "-"})");

        if (d.ModelYili.HasValue)
        {
            var yas = DateTime.UtcNow.Year - d.ModelYili.Value;
            sb.AppendLine($"Model yili: {d.ModelYili} (yaklasik {yas} yasinda)");
        }
        else sb.AppendLine("Model yili: belirtilmemis");

        sb.AppendLine($"Kilometre: {(d.Kilometre.HasValue ? d.Kilometre.Value.ToString("N0") : "belirtilmemis")}");

        if (d.GarantiBitis.HasValue)
        {
            var gecti = d.GarantiBitis.Value < DateTime.UtcNow;
            var ay = Math.Abs((int)((DateTime.UtcNow - d.GarantiBitis.Value).TotalDays / 30));
            sb.AppendLine(gecti
                ? $"Garanti: {ay} ay once bitti ({d.GarantiBitis:dd.MM.yyyy})"
                : $"Garanti: {ay} ay sonra bitecek ({d.GarantiBitis:dd.MM.yyyy})");
        }
        else sb.AppendLine("Garanti: belirtilmemis");

        sb.AppendLine($"Onceki alim yillari: {d.OncekiAlimlar ?? "belirtilmemis"}");

        sb.AppendLine();
        sb.AppendLine("SERVIS GECMISI (son 12 ay, yeniden eskiye)");

        if (d.ServisGecmisi.Count == 0)
        {
            sb.AppendLine("Kayit yok.");
        }
        else
        {
            var toplam = d.ServisGecmisi.Sum(x => x.Tutar);
            sb.AppendLine($"Toplam {d.ServisGecmisi.Count} kayit, toplam tutar {toplam:N0} TL");
            sb.AppendLine();

            foreach (var k in d.ServisGecmisi)
            {
                sb.AppendLine($"- {k.Tarih:dd.MM.yyyy} | {k.Tip} | {k.Tutar:N0} TL");
                sb.AppendLine($"  Konu: {k.Konu}");
                if (!string.IsNullOrWhiteSpace(k.Aciklama))
                    sb.AppendLine($"  Yapilan islem: {k.Aciklama}");
            }
        }

        return sb.ToString();
    }

    private ServisAnalizi? Ayristir(string ham)
    {
        using var doc = JsonDocument.Parse(ham);

        if (!doc.RootElement.TryGetProperty("candidates", out var adaylar)) return null;
        var ilkAday = adaylar[0];

        if (ilkAday.TryGetProperty("finishReason", out var sebep))
        {
            var s = sebep.GetString();
            if (s != "STOP")
                _logger.LogWarning("Cevap tamamlanmadi. finishReason: {Sebep}", s);
        }
        if (adaylar.GetArrayLength() == 0) return null;
        if (!adaylar[0].TryGetProperty("content", out var icerik)) return null;
        if (!icerik.TryGetProperty("parts", out var parcalar)) return null;
        if (parcalar.GetArrayLength() == 0) return null;
        if (!parcalar[0].TryGetProperty("text", out var metin)) return null;

        var jsonMetin = metin.GetString();
        if (string.IsNullOrWhiteSpace(jsonMetin)) return null;

        using var ic = JsonDocument.Parse(jsonMetin);
        var kok = ic.RootElement;

        var olasilik = kok.TryGetProperty("yenilemeOlasiligi", out var o) ? o.GetInt32() : 0;
        var yGerekce = kok.TryGetProperty("yenilemeGerekcesi", out var yg) ? yg.GetString() : "";
        var dikkat = kok.TryGetProperty("dikkatGerektiren", out var dg) && dg.GetBoolean();
        var sUyari = kok.TryGetProperty("servisUyarisi", out var su) ? su.GetString() : "";

        olasilik = Math.Clamp(olasilik, 0, 100);

        _logger.LogInformation(
            "Analiz | Yenileme: {Olasilik} | Dikkat: {Dikkat}", olasilik, dikkat);
        _logger.LogInformation("Satis: {Gerekce}", yGerekce);
        _logger.LogInformation("Servis: {Uyari}", sUyari);

        return new ServisAnalizi(olasilik, yGerekce ?? "", dikkat, sUyari ?? "");
    }
}
