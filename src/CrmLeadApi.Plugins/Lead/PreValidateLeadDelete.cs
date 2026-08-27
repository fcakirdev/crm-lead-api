using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrmLeadApi.Plugins.Lead
{
    /// <summary>
    /// KAYIT: Message=Delete | Entity=lead | Stage=PreValidation (10) | Mode=Synchronous
    ///
    /// NEDEN PreValidation:
    /// PreValidation, veritabani transaction'i ACILMADAN once calisir.
    /// Islemi tamamen reddedecegimiz durumlarda dogru yer burasidir; gereksiz yere
    /// transaction acilip rollback edilmez.
    ///
    /// Ayrica PreValidation, ana kayit uzerinde calisirken cascade silme islemleri
    /// henuz baslamamistir. PreOperation'a gectiginde bagli kayitlar silinmeye
    /// baslamis olabilir ve kontrol anlamsizlasir.
    /// </summary>
    public class PreValidateLeadDelete : PluginBase
    {
        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var target = local.TargetRef;
            if (target == null || target.LogicalName != "lead")
            {
                local.Trace("Target bir lead referansi degil, cikiliyor.");
                return;
            }

            local.Trace("Silinmek istenen lead: {0}", target.Id);

            // Kaydin guncel halini oku. Delete mesajinda Target sadece referanstir,
            // alan degerleri gelmez.
            var lead = local.UserService.Retrieve("lead", target.Id,
                new ColumnSet("statecode", "subject", "leadqualitycode"));

            var statecode = lead.GetAttributeValue<OptionSetValue>("statecode");
            local.Trace("Lead statecode = {0}", statecode == null ? "(bos)" : statecode.Value.ToString());

            // Is kurali 1: donusturulmus (Qualified) lead silinemez.
            // statecode: 0=Open, 1=Qualified, 2=Disqualified
            if (statecode != null && statecode.Value == 1)
            {
                throw new InvalidPluginExecutionException(
                    "Donusturulmus bir lead silinemez. Once ilgili opportunity kaydini kontrol edin.");
            }

            // Is kurali 2: uzerinde tamamlanmamis aktivite varsa silme.
            var acikAktiviteSayisi = AcikAktiviteSayisi(local, target);
            local.Trace("Acik aktivite sayisi: {0}", acikAktiviteSayisi);

            if (acikAktiviteSayisi > 0)
            {
                throw new InvalidPluginExecutionException(
                    string.Format(
                        "Bu lead uzerinde {0} adet tamamlanmamis aktivite var. Once bunlari kapatin.",
                        acikAktiviteSayisi));
            }

            local.Trace("Silme islemine izin verildi.");
        }

        private static int AcikAktiviteSayisi(LocalPluginContext local, EntityReference lead)
        {
            var query = new QueryExpression("activitypointer")
            {
                ColumnSet = new ColumnSet("activityid"),
                Criteria = new FilterExpression(LogicalOperator.And)
            };

            query.Criteria.AddCondition("regardingobjectid", ConditionOperator.Equal, lead.Id);
            // statecode 0 = Open, 3 = Scheduled
            query.Criteria.AddCondition("statecode", ConditionOperator.In, 0, 3);

            return local.UserService.RetrieveMultiple(query).Entities.Count;
        }
    }
}
