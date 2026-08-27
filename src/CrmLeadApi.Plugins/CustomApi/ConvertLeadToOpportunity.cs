using System;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrmLeadApi.Plugins.CustomApi
{
    /// <summary>
    /// KAYIT: Custom API kaydi uzerinden baglanir, ayri bir step kaydi YAPILMAZ.
    ///        Stage = MainOperation (30)
    ///
    /// CUSTOM API NEDIR:
    /// Dataverse'in mesajlasma altyapisina kendi mesajini eklemektir.
    /// Sonuc olarak platform seviyesinde, her yerden cagrilabilen bir islem elde edersin:
    ///   - Web API uzerinden:  POST /api/data/v9.2/fc_ConvertLeadToOpportunity
    ///   - SDK uzerinden:      service.Execute(new OrganizationRequest("fc_ConvertLeadToOpportunity"))
    ///   - Power Automate'ten: "Perform an unbound action"
    ///   - JavaScript'ten:     Xrm.WebApi.online.execute
    ///
    /// CUSTOM ACTION'DAN FARKI:
    /// Custom Action (process) daha eskidir ve workflow motoru uzerinde calisir.
    /// Custom API daha hizlidir, kod-oncelikli tanimlanir, private isaretlenebilir ve
    /// solution icinde daha temiz tasinir. Yeni gelistirmede Custom API tercih edilir.
    ///
    /// KURULUM (Power Apps > Solution icinde):
    ///   Custom API:
    ///     Unique Name        : fc_ConvertLeadToOpportunity
    ///     Binding Type       : Global
    ///     Is Function        : No   (veri degistirdigi icin Action olmali)
    ///     Allowed Custom Processing Step Type : Async Only  (ustune baska plugin baglanabilsin)
    ///     Plugin Type        : bu sinif
    ///
    ///   Request Parameters:
    ///     LeadId          (EntityReference, lead)  Zorunlu
    ///     EstimatedAmount (Decimal)                Opsiyonel
    ///     CloseLead       (Boolean)                Opsiyonel
    ///
    ///   Response Properties:
    ///     OpportunityId   (Guid)
    ///     Message         (String)
    /// </summary>
    public class ConvertLeadToOpportunity : PluginBase
    {
        // Custom API kendi icinde baska pluginleri tetikleyecegi icin
        // varsayilan derinlik sinirini biraz genisletiyoruz.
        protected override int MaxDepth
        {
            get { return 2; }
        }

        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var context = local.Context;

            // --- Girdi parametrelerini oku ---
            if (!context.InputParameters.Contains("LeadId"))
                throw new InvalidPluginExecutionException("LeadId parametresi zorunludur.");

            var leadRef = (EntityReference)context.InputParameters["LeadId"];

            var tutar = context.InputParameters.Contains("EstimatedAmount")
                ? Convert.ToDecimal(context.InputParameters["EstimatedAmount"])
                : 0m;

            var leadKapat = context.InputParameters.Contains("CloseLead") &&
                            Convert.ToBoolean(context.InputParameters["CloseLead"]);

            local.Trace("LeadId={0}, Tutar={1}, LeadKapat={2}", leadRef.Id, tutar, leadKapat);

            // --- Lead'i oku ve dogrula ---
            var lead = local.UserService.Retrieve("lead", leadRef.Id,
                new ColumnSet("subject", "firstname", "lastname", "emailaddress1",
                              "telephone1", "statecode", "parentaccountid",
                              "parentcontactid", "ownerid"));

            var state = lead.GetAttributeValue<OptionSetValue>("statecode");
            if (state != null && state.Value != 0)
                throw new InvalidPluginExecutionException(
                    "Yalnizca acik durumdaki lead'ler firsata donusturulebilir.");

            // --- Opportunity olustur ---
            var opportunity = new Entity("opportunity")
            {
                ["name"] = lead.GetAttributeValue<string>("subject") ?? "Yeni Firsat",
                ["originatingleadid"] = leadRef,
                ["ownerid"] = lead.GetAttributeValue<EntityReference>("ownerid"),
                ["estimatedclosedate"] = DateTime.UtcNow.AddDays(30)
            };

            if (tutar > 0)
            {
                opportunity["estimatedvalue"] = new Money(tutar);
                // Tutari elle girdigimiz icin otomatik hesaplamayi kapatiyoruz
                opportunity["isrevenuesystemcalculated"] = false;
            }

            var musteri = lead.GetAttributeValue<EntityReference>("parentaccountid")
                          ?? lead.GetAttributeValue<EntityReference>("parentcontactid");

            if (musteri != null)
                opportunity["customerid"] = musteri;

            var opportunityId = local.UserService.Create(opportunity);
            local.Trace("Opportunity olusturuldu: {0}", opportunityId);

            // --- Istege bagli: lead'i kapat ---
            if (leadKapat)
            {
                // Modern yaklasim: SetStateRequest yerine dogrudan Update.
                // SetStateRequest hala calisir ama Microsoft tarafindan deprecated edilmistir.
                var kapat = new Entity("lead", leadRef.Id)
                {
                    ["statecode"] = new OptionSetValue(1),   // Qualified
                    ["statuscode"] = new OptionSetValue(3)   // Qualified
                };

                local.UserService.Update(kapat);
                local.Trace("Lead kapatildi.");
            }

            // --- Cikti parametrelerini doldur ---
            context.OutputParameters["OpportunityId"] = opportunityId;
            context.OutputParameters["Message"] = string.Format(
                "Lead basariyla firsata donusturuldu. Opportunity: {0}", opportunityId);

            // TRANSACTION NOTU:
            // Bu kod ana transaction icinde calisir (IsInTransaction = true).
            // Burada firlatilan bir hata, olusturulan opportunity dahil TUM islemleri
            // geri alir. Yari islenmis veri kalmaz. Bu nedenle:
            //  - Harici sisteme HTTP cagrisi buraya KONULMAZ (rollback edilemez)
            //  - Uzun suren islemler buraya konulmaz (kilit suresi uzar)
            // Bu tur isler asenkron plugin veya Power Automate'e birakilir.
            local.Trace("IsInTransaction: {0}", context.IsInTransaction);
        }
    }
}
