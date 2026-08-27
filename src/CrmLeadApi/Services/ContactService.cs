using CrmLeadApi.DTOs;
using CrmLeadApi.Models;
using CrmLeadApi.Repositories;

namespace CrmLeadApi.Services;

/// <summary>
/// Is kurallari ve DTO -> Model donusumu burada.
/// Verinin nerede durdugunu bilmez; Repository arayuzu uzerinden calisir.
/// </summary>
public class ContactService : IContactService
{
    private readonly IContactRepository _repo;

    public ContactService(IContactRepository repo) => _repo = repo;

    public async Task<Guid> OlusturAsync(YeniContactDto dto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Soyad))
            throw new ArgumentException("Soyad zorunludur.");

        var contact = new Contact
        {
            Ad = dto.Ad,
            Soyad = dto.Soyad,
            Email = dto.Email,
            Telefon = dto.Telefon
        };

        return await _repo.EkleAsync(contact, ct);
    }
}
