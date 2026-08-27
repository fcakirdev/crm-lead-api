using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrmLeadApi.Webhooks.Models;

/// <summary>
/// Dataverse'in webhook uc noktasina POST ettigi govde.
///
/// ONEMLI: Dataverse bu JSON'u WCF'in DataContractJsonSerializer'i ile uretiyor.
/// Bunun uc gorunur sonucu var:
///
///  1. Sozlukler (InputParameters, Attributes) nesne degil, {key, value} DIZISI olarak gelir.
///  2. SDK tipleri "__type" alaniyla etiketlenir:
///        {"__type":"OptionSetValue:http://schemas.microsoft.com/xrm/2011/Contracts","Value":0}
///  3. Tarihler /Date(1787439173000)/ biciminde, epoch milisaniye olarak gelir.
///
/// Bu yuzden standart System.Text.Json esleme kurallari dogrudan islemiyor;
/// asagidaki yardimci metotlar bu bicimleri cozuyor.
/// </summary>
public class RemoteExecutionContext
{
    public string MessageName { get; set; } = "";
    public string PrimaryEntityName { get; set; } = "";
    public Guid PrimaryEntityId { get; set; }

    /// <summary>10=PreValidation, 20=PreOperation, 40=PostOperation</summary>
    public int Stage { get; set; }

    /// <summary>0=Synchronous, 1=Asynchronous</summary>
    public int Mode { get; set; }

    public int Depth { get; set; }
    public Guid UserId { get; set; }
    public Guid InitiatingUserId { get; set; }
    public Guid OrganizationId { get; set; }
    public string OrganizationName { get; set; } = "";
    public Guid BusinessUnitId { get; set; }
    public Guid CorrelationId { get; set; }

    public List<AnahtarDeger>? InputParameters { get; set; }
    public List<AnahtarDeger>? OutputParameters { get; set; }
    public List<AnahtarDeger>? PreEntityImages { get; set; }
    public List<AnahtarDeger>? PostEntityImages { get; set; }

    public JsonElement? Girdi(string ad) => InputParameters.Bul(ad);
    public JsonElement? Cikti(string ad) => OutputParameters.Bul(ad);
    public JsonElement? OncekiImaj(string ad = "PreImage") => PreEntityImages.Bul(ad);
    public JsonElement? SonrakiImaj(string ad = "PostImage") => PostEntityImages.Bul(ad);
}

/// <summary>
/// DataContractJsonSerializer sozlukleri bu sekilde serilestirir:
///   [ {"key":"Target","value":{...}}, {"key":"...","value":...} ]
/// </summary>
public class AnahtarDeger
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = "";

    [JsonPropertyName("value")]
    public JsonElement Value { get; set; }
}

public static class PayloadExtensions
{
    public static JsonElement? Bul(this List<AnahtarDeger>? liste, string anahtar)
    {
        if (liste is null) return null;

        foreach (var oge in liste)
            if (string.Equals(oge.Key, anahtar, StringComparison.OrdinalIgnoreCase))
                return oge.Value;

        return null;
    }

    /// <summary>
    /// Serilestirilmis Entity'nin bir alanini ham JsonElement olarak getirir.
    /// Entity yapisi:
    ///   { "__type":"Entity:...", "Attributes":[{"key":"...","value":...}],
    ///     "Id":"...", "LogicalName":"lead" }
    /// </summary>
    public static JsonElement? Alan(this JsonElement entity, string alanAdi)
    {
        if (entity.ValueKind != JsonValueKind.Object) return null;
        if (!entity.TryGetProperty("Attributes", out var attrs)) return null;
        if (attrs.ValueKind != JsonValueKind.Array) return null;

        foreach (var oge in attrs.EnumerateArray())
        {
            if (!oge.TryGetProperty("key", out var key)) continue;
            if (!string.Equals(key.GetString(), alanAdi, StringComparison.OrdinalIgnoreCase)) continue;

            return oge.TryGetProperty("value", out var deger) ? deger : null;
        }

        return null;
    }

    /// <summary>
    /// Kullaniciya gosterilen bicimli deger (optionset etiketi, para birimi vb.).
    /// Optionset'in metin karsiligini almanin en kolay yolu budur.
    /// </summary>
    public static string? BicimliDeger(this JsonElement entity, string alanAdi)
    {
        if (!entity.TryGetProperty("FormattedValues", out var fv)) return null;
        if (fv.ValueKind != JsonValueKind.Array) return null;

        foreach (var oge in fv.EnumerateArray())
        {
            if (!oge.TryGetProperty("key", out var key)) continue;
            if (!string.Equals(key.GetString(), alanAdi, StringComparison.OrdinalIgnoreCase)) continue;

            return oge.TryGetProperty("value", out var deger) ? deger.GetString() : null;
        }

        return null;
    }

    public static string? Metin(this JsonElement entity, string alanAdi)
    {
        var deger = entity.Alan(alanAdi);
        return deger?.ValueKind == JsonValueKind.String ? deger.Value.GetString() : null;
    }

    public static bool? Mantiksal(this JsonElement entity, string alanAdi)
    {
        var deger = entity.Alan(alanAdi);
        if (deger is null) return null;

        return deger.Value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }

    /// <summary>
    /// OptionSetValue ve Money icin: sarmalayicinin icindeki Value alanini okur.
    /// Duz sayi gelirse dogrudan doner.
    /// </summary>
    public static decimal? Sayi(this JsonElement entity, string alanAdi)
    {
        var deger = entity.Alan(alanAdi);
        if (deger is null) return null;

        if (deger.Value.ValueKind == JsonValueKind.Number)
            return deger.Value.GetDecimal();

        if (deger.Value.ValueKind == JsonValueKind.Object &&
            deger.Value.TryGetProperty("Value", out var ic) &&
            ic.ValueKind == JsonValueKind.Number)
            return ic.GetDecimal();

        return null;
    }

    /// <summary>EntityReference alaninin Id ve LogicalName degerlerini cikarir.</summary>
    public static (Guid Id, string LogicalName, string? Name)? Referans(
        this JsonElement entity, string alanAdi)
    {
        var deger = entity.Alan(alanAdi);
        if (deger?.ValueKind != JsonValueKind.Object) return null;

        if (!deger.Value.TryGetProperty("Id", out var id)) return null;
        if (!deger.Value.TryGetProperty("LogicalName", out var logicalName)) return null;

        var ad = deger.Value.TryGetProperty("Name", out var n) && n.ValueKind == JsonValueKind.String
            ? n.GetString()
            : null;

        return (Guid.Parse(id.GetString()!), logicalName.GetString()!, ad);
    }

    /// <summary>
    /// WCF tarih bicimini cozer: /Date(1787439173000)/ -> DateTime (UTC)
    /// Saat dilimi ekiyle de gelebilir: /Date(1787439173000+0300)/
    /// </summary>
    public static DateTime? Tarih(this JsonElement entity, string alanAdi)
    {
        var deger = entity.Alan(alanAdi);
        if (deger?.ValueKind != JsonValueKind.String) return null;

        var ham = deger.Value.GetString();
        if (string.IsNullOrEmpty(ham)) return null;

        var basla = ham.IndexOf('(');
        var bitir = ham.IndexOf(')');
        if (basla < 0 || bitir < 0) return null;

        var ic = ham.Substring(basla + 1, bitir - basla - 1);

        var isaret = ic.IndexOfAny(new[] { '+', '-' }, 1);
        if (isaret > 0) ic = ic.Substring(0, isaret);

        return long.TryParse(ic, NumberStyles.Any, CultureInfo.InvariantCulture, out var ms)
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime
            : null;
    }

    public static Guid? Kimlik(this JsonElement entity)
    {
        return entity.TryGetProperty("Id", out var id) && id.ValueKind == JsonValueKind.String
            ? Guid.Parse(id.GetString()!)
            : null;
    }

    public static string? TabloAdi(this JsonElement entity)
    {
        return entity.TryGetProperty("LogicalName", out var ln) && ln.ValueKind == JsonValueKind.String
            ? ln.GetString()
            : null;
    }
}
