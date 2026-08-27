using System;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Plugins.Lead
{
    /// <summary>
    /// KAYIT: Message=QualifyLead | Entity=lead | Stage=PostOperation (40) | Mode=Synchronous
    ///
    /// OZEL MESAJLAR:
    /// Create/Update/Delete disinda da mesajlar vardir. QualifyLead, Assign, SetState,
    /// Merge, Win/Lose, Close bunlardan bazilari. Her birinin kendi InputParameters
    /// ve OutputParameters yapisi vardir; Target her zaman Entity olmaz.
    ///
    /// QualifyLead icin:
    ///   InputParameters["LeadId"]              -> EntityReference
    ///   InputParameters["CreateAccount"]       -> bool
    ///   InputParameters["CreateContact"]       -> bool
    ///   InputParameters["CreateOpportunity"]   -> bool
    ///   InputParameters["Status"]              -> OptionSetValue
    ///   OutputParameters["CreatedEntities"]    -> EntityReferenceCollection
    ///
    /// OutputParameters yalnizca PostOperation'da doludur. PreOperation'da
    /// islem henuz gerceklesmedigi icin olusturulan kayitlar bilinmez.
    /// </summary>
    public class PostLeadQualify : PluginBase
    {
        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var context = local.Context;

            // QualifyLead'de Target degil, LeadId parametresi kullanilir
            if (!context.InputParameters.Contains("LeadId"))
            {
                local.Trace("LeadId parametresi yok, cikiliyor.");
                return;
            }

            var leadRef = (EntityReference)context.InputParameters["LeadId"];
            local.Trace("Nitelendirilen lead: {0}", leadRef.Id);

            var opportunityOlustur = context.InputParameters.Contains("CreateOpportunity") &&
                                     (bool)context.InputParameters["CreateOpportunity"];

            local.Trace("Opportunity olusturulacak mi: {0}", opportunityOlustur);

            // --- Olusturulan kayitlari OutputParameters'tan al ---
            if (!context.OutputParameters.Contains("CreatedEntities"))
            {
                local.Trace("CreatedEntities cikti parametresi yok.");
                return;
            }

            var olusanlar = (EntityReferenceCollection)context.OutputParameters["CreatedEntities"];
            local.Trace("Olusturulan kayit sayisi: {0}", olusanlar.Count);

            EntityReference opportunity = null;

            foreach (var kayit in olusanlar)
            {
                local.Trace("  -> {0} : {1}", kayit.LogicalName, kayit.Id);

                if (kayit.LogicalName == "opportunity")
                    opportunity = kayit;
            }

            if (opportunity == null)
            {
                local.Trace("Opportunity olusmamis, ek islem yapilmayacak.");
                return;
            }

            // --- Olusan opportunity uzerinde takip aktivitesi ac ---
            var gorev = new Entity("task")
            {
                ["subject"] = "Teklif hazirla",
                ["description"] = string.Format(
                    "Lead {0} nitelendirildi ve firsata donusturuldu. Teklif hazirlanmasi bekleniyor.",
                    leadRef.Id),
                ["scheduledend"] = DateTime.UtcNow.AddDays(3),
                ["regardingobjectid"] = opportunity,
                ["prioritycode"] = new OptionSetValue(2)
            };

            var gorevId = local.UserService.Create(gorev);
            local.Trace("Teklif gorevi olusturuldu: {0} (Opportunity: {1})", gorevId, opportunity.Id);
        }
    }

    /// <summary>
    /// KAYIT: Message=Assign | Entity=lead | Stage=PostOperation (40) | Mode=Asynchronous
    ///
    /// Assign mesajinda:
    ///   InputParameters["Target"]   -> EntityReference (atanan kayit)
    ///   InputParameters["Assignee"] -> EntityReference (yeni sahip: systemuser veya team)
    /// </summary>
    public class PostLeadAssign : PluginBase
    {
        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var context = local.Context;

            var hedef = local.TargetRef;
            if (hedef == null || hedef.LogicalName != "lead") return;

            if (!context.InputParameters.Contains("Assignee"))
            {
                local.Trace("Assignee parametresi yok.");
                return;
            }

            var yeniSahip = (EntityReference)context.InputParameters["Assignee"];

            local.Trace("Lead {0} -> {1} ({2}) kullanicisina atandi",
                hedef.Id, yeniSahip.Id, yeniSahip.LogicalName);

            // Yeni sahibe bilgilendirme gorevi
            var gorev = new Entity("task")
            {
                ["subject"] = "Size yeni bir lead atandi",
                ["description"] = "Atanan lead'i inceleyip ilk temasi planlayin.",
                ["scheduledend"] = DateTime.UtcNow.AddHours(4),
                ["regardingobjectid"] = hedef,
                ["ownerid"] = yeniSahip
            };

            local.SystemService.Create(gorev);
            local.Trace("Bilgilendirme gorevi olusturuldu.");
        }
    }
}
