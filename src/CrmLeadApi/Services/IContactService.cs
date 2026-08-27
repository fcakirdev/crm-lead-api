using CrmLeadApi.DTOs;

namespace CrmLeadApi.Services;

public interface IContactService
{
    Task<Guid> OlusturAsync(YeniContactDto dto, CancellationToken ct = default);
}
