using System;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrmLeadApi.Plugins.Contact
{
    /// <summary>
    /// KAYIT: Message=RetrieveMultiple | Entity=contact | Stage=PreOperation (20) | Mode=Synchronous
    ///
    /// SORGU MANIPULASYONU:
    /// RetrieveMultiple plugininde InputParameters["Query"] uzerinden kullanicinin
    /// calistirdigi sorguya mudahale edebilirsin. Guvenlik rolleriyle ifade edilemeyen
    /// filtreleri burada uygulamak mumkun.
    ///
    /// DIKKAT: Bu plugin HER contact listesi/lookup/rapor sorgusunda calisir.
    /// Agir bir islem koyarsan tum sistemi yavaslatir. Bu yuzden:
    ///  - Sorgu tipini kontrol et (QueryExpression mi FetchExpression mi)
    ///  - Erken cik
    ///  - Icinde Retrieve/RetrieveMultiple cagirma
    ///
    /// Query iki tipten biri olabilir:
    ///   QueryExpression  -> nesne modeli, dogrudan Criteria'ya kosul eklenebilir
    ///   FetchExpression  -> XML string, degistirmek icin parse etmek gerekir
    /// </summary>
    public class PreContactRetrieveMultiple : PluginBase
    {
        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var context = local.Context;

            if (!context.InputParameters.Contains("Query"))
            {
                local.Trace("Query parametresi yok.");
                return;
            }

            var query = context.InputParameters["Query"] as QueryExpression;

            if (query == null)
            {
                // FetchExpression gelmis olabilir. XML'i parse edip degistirmek
                // mumkun ama maliyetli; bu ornekte mudahale etmiyoruz.
                local.Trace("Query bir QueryExpression degil ({0}), mudahale edilmiyor.",
                    context.InputParameters["Query"].GetType().Name);
                return;
            }

            if (query.EntityName != "contact")
            {
                local.Trace("Sorgu contact uzerinde degil: {0}", query.EntityName);
                return;
            }

            // Ornek kural: KVKK izni olmayan kayitlar listelerde gorunmesin.
            // donotbulkemail = true olanlari disari cikariyoruz.
            if (query.Criteria == null)
                query.Criteria = new FilterExpression(LogicalOperator.And);

            var filtre = new FilterExpression(LogicalOperator.Or);
            filtre.AddCondition("donotbulkemail", ConditionOperator.NotEqual, true);
            filtre.AddCondition("donotbulkemail", ConditionOperator.Null);

            query.Criteria.AddFilter(filtre);

            local.Trace("Sorguya KVKK filtresi eklendi.");
        }
    }

    /// <summary>
    /// KAYIT: Message=Associate | Entity=(bos birakilir) | Stage=PreOperation (20) | Mode=Synchronous
    ///
    /// ILISKI MESAJLARI:
    /// N-N iliski kurulup kaldirildiginda Associate / Disassociate mesajlari tetiklenir.
    /// Bu mesajlarda Primary Entity kaydi BOS birakilir; hangi iliski oldugunu
    /// kod icinde kontrol etmen gerekir.
    ///
    ///   InputParameters["Target"]         -> EntityReference (iliskinin bir ucu)
    ///   InputParameters["Relationship"]   -> Relationship (iliskinin sema adi)
    ///   InputParameters["RelatedEntities"]-> EntityReferenceCollection (diger uc)
    ///
    /// Target'in hangi tarafta oldugu, iliskinin nereden kuruldugunun degisiyor.
    /// Bu yuzden her iki tarafi da kontrol etmek gerekir.
    /// </summary>
    public class PreContactAssociate : PluginBase
    {
        // Kendi ortamindaki N-N iliskinin sema adiyla degistir
        private const string IzlenenIliski = "listcontact_association";

        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var context = local.Context;

            if (!context.InputParameters.Contains("Relationship"))
            {
                local.Trace("Relationship parametresi yok.");
                return;
            }

            var iliski = (Relationship)context.InputParameters["Relationship"];
            local.Trace("Iliski: {0}", iliski.SchemaName);

            if (!string.Equals(iliski.SchemaName, IzlenenIliski, StringComparison.OrdinalIgnoreCase))
            {
                local.Trace("Izlenmeyen iliski, cikiliyor.");
                return;
            }

            var target = (EntityReference)context.InputParameters["Target"];
            var bagliKayitlar = (EntityReferenceCollection)context.InputParameters["RelatedEntities"];

            local.Trace("Target: {0}/{1}, Bagli kayit sayisi: {2}",
                target.LogicalName, target.Id, bagliKayitlar.Count);

            foreach (var kayit in bagliKayitlar)
            {
                local.Trace("  -> {0}/{1}", kayit.LogicalName, kayit.Id);
            }

            // Ornek kural: bir marketing list'e en fazla 500 contact eklenebilir
            if (target.LogicalName == "list")
            {
                var mevcutSayi = ListedekiContactSayisi(local, target.Id);
                local.Trace("Listede mevcut contact sayisi: {0}", mevcutSayi);

                if (mevcutSayi + bagliKayitlar.Count > 500)
                {
                    throw new InvalidPluginExecutionException(
                        string.Format(
                            "Bir listeye en fazla 500 contact eklenebilir. " +
                            "Mevcut: {0}, eklenmek istenen: {1}.",
                            mevcutSayi, bagliKayitlar.Count));
                }
            }
        }

        private static int ListedekiContactSayisi(LocalPluginContext local, Guid listeId)
        {
            var query = new QueryExpression("listmember")
            {
                ColumnSet = new ColumnSet("listmemberid"),
                NoLock = true,
                Criteria = new FilterExpression()
            };

            query.Criteria.AddCondition("listid", ConditionOperator.Equal, listeId);

            return local.SystemService.RetrieveMultiple(query).Entities.Count;
        }
    }
}
