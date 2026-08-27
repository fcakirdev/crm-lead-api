using CrmLeadApi.Models;
using CrmLeadApi.Services;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrmLeadApi.Repositories;

/// <summary>
/// Dataverse'e ozgu her sey bu sinifta hapsedilmistir: Entity, ColumnSet ve
/// sema adlari. Disaridaki hicbir katman bu alan adlarini bilmez.
///
/// Veri kaynagi degistiginde yalnizca bu sinifin yeni bir implementasyonu
/// yazilir; Controller ve Service'e dokunulmaz.
/// </summary>
public class DataverseContactRepository : IContactRepository
{
    private readonly IDataverseService _dataverse;

    public DataverseContactRepository(IDataverseService dataverse)
        => _dataverse = dataverse;

    public async Task<Guid> EkleAsync(Contact contact, CancellationToken ct = default)
    {
        var entity = new Entity("contact")
        {
            ["firstname"] = contact.Ad,
            ["lastname"] = contact.Soyad
        };

        if (!string.IsNullOrWhiteSpace(contact.Email))
            entity["emailaddress1"] = contact.Email;

        if (!string.IsNullOrWhiteSpace(contact.Telefon))
            entity["telephone1"] = contact.Telefon;

        return await _dataverse.Client.CreateAsync(entity, ct);
    }

    public async Task<Contact?> GetirAsync(Guid id, CancellationToken ct = default)
    {
        var cols = new ColumnSet("contactid", "firstname", "lastname",
                                 "emailaddress1", "telephone1");

        var e = await _dataverse.Client.RetrieveAsync("contact", id, cols, ct);
        if (e is null) return null;

        return new Contact
        {
            Id = e.Id,
            Ad = e.GetAttributeValue<string>("firstname"),
            Soyad = e.GetAttributeValue<string>("lastname"),
            Email = e.GetAttributeValue<string>("emailaddress1"),
            Telefon = e.GetAttributeValue<string>("telephone1")
        };
    }
}
