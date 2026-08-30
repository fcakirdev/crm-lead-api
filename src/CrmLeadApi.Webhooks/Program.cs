using CrmLeadApi.Webhooks.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

// Lead skorlama — mevcut
builder.Services.AddHttpClient<ILeadScoringService, GeminiLeadScoringService>();
builder.Services.AddSingleton<IDataverseWriter, DataverseWriter>();

// Servis analizi — yeni
builder.Services.AddHttpClient<IServisAnalizServisi, GeminiServisAnalizServisi>();
builder.Services.AddSingleton<IServisVeriServisi, ServisVeriServisi>();

builder.Build().Run();