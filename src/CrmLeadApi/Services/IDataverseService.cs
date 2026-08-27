using Microsoft.PowerPlatform.Dataverse.Client;

namespace CrmLeadApi.Services;

/// <summary>
/// Dataverse baglantisini saglar. Sorgu yazmaz, is mantigi tasimaz -
/// yalnizca hazir bir ServiceClient dondurur.
/// Veri erisimi Repository katmanina aittir; bu sinif altyapidir.
/// </summary>
public interface IDataverseService
{
    IOrganizationServiceAsync2 Client { get; }
}
