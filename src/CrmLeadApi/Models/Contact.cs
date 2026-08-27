namespace CrmLeadApi.Models;

/// <summary>
/// Uygulama modeli. Dataverse sema adlarindan (firstname, emailaddress1)
/// bagimsizdir; esleme Repository katmaninda yapilir.
/// </summary>
public class Contact
{
    public Guid Id { get; set; }
    public string Ad { get; set; } = default!;
    public string Soyad { get; set; } = default!;
    public string? Email { get; set; }
    public string? Telefon { get; set; }
}
