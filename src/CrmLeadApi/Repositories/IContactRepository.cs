using CrmLeadApi.Models;

namespace CrmLeadApi.Repositories;

public interface IContactRepository
{
    Task<Guid> EkleAsync(Contact contact, CancellationToken ct = default);
    Task<Contact?> GetirAsync(Guid id, CancellationToken ct = default);
}
