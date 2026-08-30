using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrmLeadApi.Webhooks.Services;

/// <summary>
/// Dataverse'ten musteri ve servis gecmisini toplar, sonuclari geri yazar.
///
/// LLM'e gonderilecek baglami burada kuruyoruz. Skorlamada tek kaydin
/// alanlarini gonderiyorduk; burada ILISKILI KAYITLARI topluyoruz -
/// RAG'in en basit hali.
///
/// Baglam kalitesi cikti kalitesini belirliyor. Model uydurmuyorsa ve
/// sonuc yanlissa, once "modele ne gonderdim" sorusuna bakilir.
/// </summary>
public interface IServisVeriServisi
{
    Task<MusteriDosyasi?> DosyaGetirAsync(Guid caseId, CancellationToken ct = default);
    Task SonucYazAsync(MusteriDosyasi dosya, ServisAnalizi analiz, CancellationToken ct = default);
}

public class ServisVeriServisi : IServisVeriServisi, IDisposable
{
    private readonly ServiceClient _client;
    private readonly ILogger<ServisVeriServisi> _logger;

    public ServisVeriServisi(IConfiguration config, ILogger<ServisVeriServisi> logger)
    {
        _logger = logger;

        var url = config["Dataverse:Url"]
            ?? throw new InvalidOperationException("Dataverse:Url tanimli degil.");

        var scope = $"{new Uri(url).GetLeftPart(UriPartial.Authority)}/.default";

        var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            TenantId = config["Dataverse:TenantId"]
        });

        _client = new ServiceClient(
            new Uri(url),
            async _ =>
            {
                var token = await credential.GetTokenAsync(
                    new TokenRequestContext(new[] { scope }));
                return token.Token;
            },
            useUniqueInstance: false,
            logger: null);

        if (!_client.IsReady)
            throw new InvalidOperationException(
                $"Dataverse baglantisi kurulamadi: {_client.LastError}");
    }

    public async Task<MusteriDosyasi?> DosyaGetirAsync(Guid caseId, CancellationToken ct = default)
    {
        // 1) Kapanan Case'i ve musterisini bul
        var kapananCase = await _client.RetrieveAsync("incident", caseId,
            new ColumnSet("title", "customerid", "createdon"), ct);

        var musteriRef = kapananCase.GetAttributeValue<EntityReference>("customerid");
        if (musteriRef is null || musteriRef.LogicalName != "contact")
        {
            _logger.LogWarning("Case {CaseId} bir contact'a bagli degil.", caseId);
            return null;
        }

        // 2) Musteri ve arac bilgileri
        var musteri = await _client.RetrieveAsync("contact", musteriRef.Id,
            new ColumnSet(
                "fullname", "emailaddress1", "mobilephone",
                "fc_aracplaka", "fc_aracmodel", "fc_aracyili",
                "fc_kilometre", "fc_garantibitis", "fc_oncekialimlar"), ct);

        // 3) Ayni musterinin son 12 aydaki tum Case'leri
        //
        // NoLock: raporlama amacli okuma, kilit almaya gerek yok.
        // TopCount: baglami sinirliyoruz - hem maliyet hem model dikkati icin.
        var sorgu = new QueryExpression("incident")
        {
            ColumnSet = new ColumnSet(
                "title", "description", "createdon", "modifiedon",
                "fc_islemtutari", "fc_servistipi", "statecode"),
            NoLock = true,
            TopCount = 20,
            Criteria = new FilterExpression(LogicalOperator.And)
        };

        sorgu.Criteria.AddCondition("customerid", ConditionOperator.Equal, musteriRef.Id);
        sorgu.Criteria.AddCondition("createdon", ConditionOperator.LastXMonths, 12);
        sorgu.AddOrder("createdon", OrderType.Descending);

        var sonuc = await _client.RetrieveMultipleAsync(sorgu, ct);

        var kayitlar = sonuc.Entities.Select(e => new ServisKaydi(
            Konu: e.GetAttributeValue<string>("title") ?? "",
            Aciklama: e.GetAttributeValue<string>("description") ?? "",
            Tarih: e.GetAttributeValue<DateTime>("createdon"),
            Tutar: e.GetAttributeValue<Money>("fc_islemtutari")?.Value ?? 0,
            Tip: e.FormattedValues.Contains("fc_servistipi")
                 ? e.FormattedValues["fc_servistipi"]
                 : "Belirtilmemis"
        )).ToList();

        _logger.LogInformation(
            "Dosya hazir: {Musteri} | {KayitSayisi} servis kaydi",
            musteri.GetAttributeValue<string>("fullname"), kayitlar.Count);

        return new MusteriDosyasi(
            CaseId: caseId,
            ContactId: musteriRef.Id,
            AdSoyad: musteri.GetAttributeValue<string>("fullname") ?? "",
            Plaka: musteri.GetAttributeValue<string>("fc_aracplaka"),
            Model: musteri.GetAttributeValue<string>("fc_aracmodel"),
            ModelYili: musteri.GetAttributeValue<int?>("fc_aracyili"),
            Kilometre: musteri.GetAttributeValue<int?>("fc_kilometre"),
            GarantiBitis: musteri.GetAttributeValue<DateTime?>("fc_garantibitis"),
            OncekiAlimlar: musteri.GetAttributeValue<string>("fc_oncekialimlar"),
            ServisGecmisi: kayitlar);
    }

    public async Task SonucYazAsync(
        MusteriDosyasi dosya, ServisAnalizi analiz, CancellationToken ct = default)
    {
        // Satis sinyali contact uzerine
        var contact = new Entity("contact", dosya.ContactId)
        {
            ["fc_yenilemeolasiligi"] = analiz.YenilemeOlasiligi,
            ["fc_yenilemegerekce"] = Kisalt(analiz.YenilemeGerekcesi, 500)
        };

        await _client.UpdateAsync(contact, ct);

        // Servis sinyali case uzerine
        var kayit = new Entity("incident", dosya.CaseId)
        {
            ["fc_dikkatgerektiren"] = analiz.DikkatGerektiren,
            ["fc_servisuyarisi"] = Kisalt(analiz.ServisUyarisi, 500)
        };

        await _client.UpdateAsync(kayit, ct);

        _logger.LogInformation(
            "Sonuclar yazildi. Contact {ContactId} | Case {CaseId}",
            dosya.ContactId, dosya.CaseId);
    }

    private static string Kisalt(string? metin, int uzunluk)
    {
        if (string.IsNullOrEmpty(metin)) return "";
        return metin.Length <= uzunluk ? metin : metin.Substring(0, uzunluk - 3) + "...";
    }

    public void Dispose() => _client?.Dispose();
}
