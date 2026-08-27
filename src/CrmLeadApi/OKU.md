# CrmLeadApi — Web API

Bu klasörde **benim yazdığım** dosyalar var. Projenin geri kalanı senin makinendeki
`CrmLeadApi` projesinden gelecek.

## Buradaki dosyalar (hazır)

```
Services/
  IDataverseService.cs          Dataverse bağlantı arayüzü
  DataverseService.cs           Managed identity ile bağlantı
  IContactService.cs
  ContactService.cs             İş kuralları
Repositories/
  IContactRepository.cs
  DataverseContactRepository.cs Dataverse'e özgü veri erişimi
Models/
  Contact.cs
DTOs/
  YeniContactDto.cs
Controllers/
  ContactsController.cs
  HealthController.cs           Bağlantı doğrulama ucu
```

## Makinenden kopyalaman gerekenler

```
CrmLeadApi.csproj
Program.cs
Properties/launchSettings.json

Controllers/
  AuthController.cs
  LeadsController.cs

Services/
  ILeadService.cs
  LeadService.cs
  ITokenService.cs
  TokenService.cs

Repositories/
  ILeadRepository.cs
  InMemoryLeadRepository.cs

Models/
  Lead.cs
  LeadDurum.cs

DTOs/
  YeniLeadDto.cs
  GirisDto.cs
  DurumGuncelleDto.cs
```

Kopyalarken **alma:** `bin`, `obj`, `appsettings.json`, `packages`

`appsettings.json` yerine kökteki `appsettings.example.json` yeterli — içinde secret yok.

## NuGet paketleri

```
Microsoft.PowerPlatform.Dataverse.Client
Azure.Identity
Microsoft.AspNetCore.Authentication.JwtBearer
Swashbuckle.AspNetCore
```

## Program.cs'te olması gerekenler

```csharp
builder.Services.AddSingleton<IDataverseService, DataverseService>();

builder.Services.AddScoped<IContactRepository, DataverseContactRepository>();
builder.Services.AddScoped<IContactService, ContactService>();

// Lead tarafı: bellek içi ile Dataverse arasında geçiş tek satır
builder.Services.AddSingleton<ILeadRepository, InMemoryLeadRepository>();
// builder.Services.AddScoped<ILeadRepository, DataverseLeadRepository>();
```

`IDataverseService` **singleton** olmalı. Scoped yaparsan her HTTP isteğinde yeni bağlantı
açılır, her seferinde token alınır ve kısa sürede throttling'e girersin.
