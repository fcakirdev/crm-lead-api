namespace CrmLeadApi.Webhooks.Services;

/// <summary>
/// LLM'e gonderilecek baglam. Musteri, arac ve servis gecmisi bir arada.
/// </summary>
public record MusteriDosyasi(
    Guid CaseId,
    Guid ContactId,
    string AdSoyad,
    string? Plaka,
    string? Model,
    int? ModelYili,
    int? Kilometre,
    DateTime? GarantiBitis,
    string? OncekiAlimlar,
    List<ServisKaydi> ServisGecmisi);

public record ServisKaydi(
    string Konu,
    string Aciklama,
    DateTime Tarih,
    decimal Tutar,
    string Tip);

/// <summary>
/// Modelin urettigi iki ayri degerlendirme.
///
/// Ayni veriye iki farkli paydas iki farkli soruyla bakiyor:
///   Satisci  -> "Bu musteri yeni arac alir mi?"
///   Servisci -> "Bu aracta cozulmemis bir sorun mu var?"
///
/// Tek bir skor ikisine de hizmet etmiyor; bu yuzden iki ayri cikti.
/// </summary>
public record ServisAnalizi(
    int YenilemeOlasiligi,
    string YenilemeGerekcesi,
    bool DikkatGerektiren,
    string ServisUyarisi);
