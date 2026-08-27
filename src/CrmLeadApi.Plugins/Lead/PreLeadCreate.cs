using System;
using System.Text.RegularExpressions;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrmLeadApi.Plugins.Lead
{
    /// <summary>
    /// KAYIT: Message=Create | Entity=lead | Stage=PreOperation (20) | Mode=Synchronous
    ///
    /// NEDEN PreOperation:
    /// Kayit henuz veritabanina yazilmadi. Target uzerinde yaptigimiz her degisiklik
    /// dogrudan yazilacak degere donusur; ayrica bir Update cagirmaya gerek yoktur.
    /// PostOperation'da ayni isi yapmak icin ek bir Update gerekirdi ve o Update
    /// Depth'i artirip pluginin kendini tetiklemesine yol acardi.
    ///
    /// YAPTIKLARI:
    ///  - Telefon numarasini normalize eder
    ///  - Acik lead'ler icinde mukerrer kayit arar
    ///  - Kaynak kanal bos ise varsayilan atar
    ///  - PostOperation'da kullanilmak uzere SharedVariables'a not birakir
    /// </summary>
    public class PreLeadCreate : PluginBase
    {
        public const string MukerrerBulunduAnahtari = "PreLeadCreate.MukerrerAdayId";

        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var target = local.Target;
            if (target == null || target.LogicalName != "lead")
            {
                local.Trace("Target bir lead degil, cikiliyor.");
                return;
            }

            // --- 1. Telefon normalizasyonu ---
            var telefonHam = target.GetAttributeValue<string>("telephone1");
            var telefon = TelefonNormalize(telefonHam);

            if (!string.IsNullOrEmpty(telefon) && telefon != telefonHam)
            {
                local.Trace("Telefon normalize edildi: '{0}' -> '{1}'", telefonHam, telefon);
                // PreOperation'da Target'a yazmak yeterli. Ayrica Update cagirmiyoruz.
                target["telephone1"] = telefon;
            }

            // --- 2. E-posta kucuk harfe ---
            var email = target.GetAttributeValue<string>("emailaddress1");
            if (!string.IsNullOrWhiteSpace(email))
            {
                email = email.Trim().ToLowerInvariant();
                target["emailaddress1"] = email;
            }

            // --- 3. Mukerrer kontrolu ---
            if (!string.IsNullOrWhiteSpace(email))
            {
                var mevcut = MukerrerBul(local, "emailaddress1", email);
                if (mevcut != Guid.Empty)
                {
                    throw new InvalidPluginExecutionException(
                        string.Format("Bu e-posta ile acik bir lead zaten mevcut: {0}", email));
                }
            }

            if (!string.IsNullOrEmpty(telefon))
            {
                var mevcut = MukerrerBul(local, "telephone1", telefon);
                if (mevcut != Guid.Empty)
                {
                    throw new InvalidPluginExecutionException(
                        string.Format("Bu telefon ile acik bir lead zaten mevcut: {0}", telefon));
                }
            }

            // --- 4. Varsayilan deger atama ---
            if (!target.Contains("leadsourcecode"))
            {
                // 8 = Web (varsayilan optionset degeri; kendi ortaminizda dogrulayin)
                target["leadsourcecode"] = new OptionSetValue(8);
                local.Trace("Kaynak kanal bos geldi, varsayilan 'Web' atandi.");
            }

            // Subject bos ise ad-soyaddan uret
            if (!target.Contains("subject"))
            {
                var ad = target.GetAttributeValue<string>("firstname");
                var soyad = target.GetAttributeValue<string>("lastname");
                target["subject"] = string.Format("{0} {1} - Yeni Talep", ad, soyad).Trim();
            }

            // --- 5. Sonraki asamaya not birak ---
            // PostOperation plugini bu degeri okuyup ona gore davranacak.
            local.PaylasilanDegerYaz("PreLeadCreate.Calisti", true);
            local.PaylasilanDegerYaz("PreLeadCreate.NormalizeTelefon", telefon ?? string.Empty);

            local.Trace("PreLeadCreate tamamlandi.");
        }

        /// <summary>
        /// Acik (statecode=0) lead'ler icinde verilen alanda esitlik arar.
        /// Kapali ve donusturulmus lead'ler mukerrer sayilmaz.
        /// </summary>
        private static Guid MukerrerBul(LocalPluginContext local, string alan, string deger)
        {
            var query = new QueryExpression("lead")
            {
                ColumnSet = new ColumnSet("leadid", "subject"),
                TopCount = 1,
                NoLock = true,
                Criteria = new FilterExpression(LogicalOperator.And)
            };

            query.Criteria.AddCondition(alan, ConditionOperator.Equal, deger);
            query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0);

            var sonuc = local.UserService.RetrieveMultiple(query);

            if (sonuc.Entities.Count > 0)
            {
                local.Trace("Mukerrer bulundu. Alan={0}, Deger={1}, MevcutId={2}",
                    alan, deger, sonuc.Entities[0].Id);
                return sonuc.Entities[0].Id;
            }

            return Guid.Empty;
        }

        /// <summary>
        /// Turkiye cep telefonu formatini 10 haneye indirger.
        /// +90 555 111 22 33 / 0555 111 22 33 / 5551112233 -> 5551112233
        /// </summary>
        public static string TelefonNormalize(string telefon)
        {
            if (string.IsNullOrWhiteSpace(telefon)) return null;

            var rakamlar = Regex.Replace(telefon, @"\D", string.Empty);

            if (rakamlar.StartsWith("90") && rakamlar.Length == 12)
                rakamlar = rakamlar.Substring(2);

            if (rakamlar.StartsWith("0") && rakamlar.Length == 11)
                rakamlar = rakamlar.Substring(1);

            // Beklenen formata uymuyorsa orijinali bozma, oldugu gibi birak.
            return rakamlar.Length == 10 ? rakamlar : telefon;
        }
    }
}
