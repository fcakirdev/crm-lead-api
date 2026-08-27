using CrmLeadApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Crm.Sdk.Messages;

namespace CrmLeadApi.Controllers;

/// <summary>
/// Baglanti dogrulama ucu.
///
/// Donen UserId, oturum acan kisinin degil Dataverse'teki uygulama
/// kullanicisinin kimligidir - servis-servis kimlik dogrulamanin calistiginin
/// en hizli kaniti.
/// </summary>
[ApiController]
[Route("[controller]")]
public class HealthController : ControllerBase
{
    private readonly IDataverseService _dataverse;

    public HealthController(IDataverseService dataverse) => _dataverse = dataverse;

    [HttpGet("dataverse")]
    [AllowAnonymous]
    public async Task<IActionResult> Dataverse(CancellationToken ct)
    {
        var resp = (WhoAmIResponse)await _dataverse.Client
            .ExecuteAsync(new WhoAmIRequest(), ct);

        return Ok(new
        {
            resp.UserId,
            resp.OrganizationId,
            resp.BusinessUnitId
        });
    }
}
