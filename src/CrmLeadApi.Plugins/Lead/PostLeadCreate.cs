using System;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Plugins.Lead
{
    /// <summary>
    /// KAYIT: Message=Create | Entity=lead | Stage=PostOperation (40) | Mode=Synchronous
    ///        PostImage adi: "PostImage" (alanlar: subject, firstname, lastname, ownerid, telephone1)
    ///
    /// NEDEN PostOperation:
    /// Kayit artik veritabaninda ve bir Id'si var. Bagli kayit olusturmak icin
    /// bu Id'ye ihtiyacimiz oldugundan PreOperation'da bu is yapilamaz.
    ///
    /// NEDEN PostImage:
    /// Create mesajinda Target zaten tum girilen alanlari tasir. Ama platformun
    /// atadigi degerler (ownerid, createdon, autonumber alanlari) Target'ta yoktur.
    /// Bunlara erismek icin PostImage gerekir.
    /// </summary>
    public class PostLeadCreate : PluginBase
    {
        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var target = local.Target;
            if (target == null || target.LogicalName != "lead") return;

            var leadId = target.Id;
            local.Trace("Olusturulan lead Id: {0}", leadId);

            // Onceki asamadan gelen not
            var preCalisti = local.PaylasilanDegerOku<bool>("PreLeadCreate.Calisti");
            local.Trace("PreLeadCreate calismis miydi: {0}", preCalisti);

            // PostImage: platformun atadigi degerlere buradan ulasiyoruz
            var postImage = local.PostImage();
            if (postImage == null)
            {
                local.Trace("UYARI: PostImage tanimli degil. Step kaydinda ekleyin.");
            }

            var sahip = postImage != null
                ? postImage.GetAttributeValue<EntityReference>("ownerid")
                : null;

            var konu = postImage != null
                ? postImage.GetAttributeValue<string>("subject")
                : target.GetAttributeValue<string>("subject");

            local.Trace("Sahip: {0}, Konu: {1}",
                sahip == null ? "(bos)" : sahip.Id.ToString(), konu);

            // --- Otomatik takip gorevi olustur ---
            var gorev = new Entity("task")
            {
                ["subject"] = string.Format("Ilk temas: {0}", konu),
                ["description"] = "Yeni lead olusturuldu. 24 saat icinde ilk temas kurulmalidir.",
                ["scheduledend"] = DateTime.UtcNow.AddDays(1),
                ["regardingobjectid"] = new EntityReference("lead", leadId),
                // 2 = High
                ["prioritycode"] = new OptionSetValue(2)
            };

            if (sahip != null)
                gorev["ownerid"] = sahip;

            var gorevId = local.UserService.Create(gorev);
            local.Trace("Takip gorevi olusturuldu: {0}", gorevId);

            // Bu Create islemi pluginin kendisini tetiklemez cunku farkli bir tablo (task).
            // Ama ayni tabloya yazsaydik Depth artacak ve PluginBase'deki koruma devreye girecekti.
        }
    }
}
