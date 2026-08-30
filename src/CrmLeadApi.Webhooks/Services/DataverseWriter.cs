using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Webhooks.Services;

/// <summary>
/// Function icinden Dataverse'e geri yazmak icin baglanti.
///
/// Webhook tek yonlu: Dataverse bize mesaj gonderiyor ama cevabimizi kayda
/// yazmiyor. Skoru alana yazmak icin ayri bir baglanti kurmak gerekiyor.
///
/// Kimlik dogrulama yine managed identity ile - Function App'e system-assigned
/// identity verilip Dataverse'te uygulama kullanicisi olusturulmali.
///
/// DIKKAT: Bu guncelleme Lead uzerinde Update tetikleyecek. Update pluginleri
/// varsa onlar da calisacak; sonsuz donguye dikkat etmek gerekiyor. Plugin
/// tarafinda Depth kontrolu bu yuzden var.
/// </summary>
public interface IDataverseWriter
{
    Task SkorYazAsync(Guid leadId, int skor, string gerekce, CancellationToken ct = default);
}

public class DataverseWriter : IDataverseWriter, IDisposable
{
    private readonly ServiceClient _client;
    private readonly ILogger<DataverseWriter> _logger;

    // Kendi ortamindaki alan mantiksal adlariyla degistir
    private const string SkorAlani = "fc_leadskoru";
    private const string GerekceAlani = "fc_skorgerekcesi";

    public DataverseWriter(IConfiguration config, ILogger<DataverseWriter> logger)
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

    public async Task SkorYazAsync(
        Guid leadId, int skor, string gerekce, CancellationToken ct = default)
    {
        var guncelleme = new Entity("lead", leadId)
        {
            [SkorAlani] = skor
        };

        if (!string.IsNullOrWhiteSpace(gerekce))
            guncelleme[GerekceAlani] = gerekce;

        await _client.UpdateAsync(guncelleme, ct);

        _logger.LogInformation("Lead {LeadId} skoru guncellendi: {Skor}", leadId, skor);
    }

    public void Dispose() => _client?.Dispose();
}
