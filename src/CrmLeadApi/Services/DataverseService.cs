using Azure.Core;
using Azure.Identity;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace CrmLeadApi.Services;

/// <summary>
/// Dataverse baglantisi - managed identity ile, secret kullanmadan.
///
/// DefaultAzureCredential bulundugu ortama gore kimlik kaynagi seciyor:
///   Azure'da  -> App Service'in system-assigned managed identity'si
///   Yerelde   -> Azure CLI / Visual Studio oturumu
/// Tek kod, iki ortam, hicbir yerde saklanan secret yok.
///
/// SCOPE NOTU:
/// ServiceClient'in token geri cagirma fonksiyonuna sorgu parametreli tam URL
/// geliyor. Oldugu gibi scope olarak kullanirsan "scope is not in expected
/// format" hatasi alirsin; scope temel adresten uretilmeli.
/// </summary>
public class DataverseService : IDataverseService, IDisposable
{
    private readonly ServiceClient _client;

    public DataverseService(IConfiguration config, ILogger<DataverseService> logger)
    {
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

        logger.LogInformation("Dataverse baglantisi hazir (managed identity): {Url}", url);
    }

    public IOrganizationServiceAsync2 Client => _client;

    public void Dispose() => _client?.Dispose();
}
