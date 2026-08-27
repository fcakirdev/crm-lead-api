namespace CrmLeadApi.DTOs;

public class YeniContactDto
{
    public string Ad { get; set; } = default!;
    public string Soyad { get; set; } = default!;
    public string? Email { get; set; }
    public string? Telefon { get; set; }
}
