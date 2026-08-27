using CrmLeadApi.DTOs;
using CrmLeadApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace CrmLeadApi.Controllers;

/// <summary>
/// HTTP katmani. Istegi alir, servise devreder, sonucu doner.
/// Is mantigi ve veri erisimi burada yer almaz.
/// </summary>
[ApiController]
[Route("[controller]")]
public class ContactsController : ControllerBase
{
    private readonly IContactService _service;

    public ContactsController(IContactService service) => _service = service;

    [HttpPost]
    public async Task<IActionResult> Olustur(YeniContactDto dto, CancellationToken ct)
    {
        var id = await _service.OlusturAsync(dto, ct);
        return CreatedAtAction(nameof(Olustur), new { id }, new { id });
    }
}
