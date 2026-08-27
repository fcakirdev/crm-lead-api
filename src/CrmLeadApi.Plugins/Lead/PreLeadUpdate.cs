using System;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Plugins.Lead
{
    /// <summary>
    /// KAYIT: Message=Update | Entity=lead | Stage=PreOperation (20) | Mode=Synchronous
    ///        PreImage adi: "PreImage" (alanlar: statecode, statuscode, telephone1,
    ///                                   emailaddress1, estimatedamount, ownerid)
    ///        Filtering Attributes: telephone1, emailaddress1, estimatedamount, statuscode
    ///
    /// EN KRITIK KAVRAM:
    /// Update mesajinda Target SADECE DEGISEN alanlari tasir. Kullanici sadece telefonu
    /// degistirdiyse Target icinde e-posta YOKTUR. "target.GetAttributeValue<string>("emailaddress1")"
    /// null doner ve "e-posta silinmis" gibi yanlis yorumlanir.
    /// Degismeyen alanlarin degerine ulasmanin dogru yolu PreImage'dir.
    ///
    /// FILTERING ATTRIBUTES:
    /// Step kaydinda hangi alanlar degistiginde calisacagini belirtirsen, plugin
    /// gereksiz yere her Update'te calismaz. Performans acisindan onemli.
    /// </summary>
    public class PreLeadUpdate : PluginBase
    {
        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var target = local.Target;
            if (target == null || target.LogicalName != "lead") return;

            var preImage = local.PreImage();
            if (preImage == null)
            {
                local.Trace("UYARI: PreImage tanimli degil. Karsilastirma yapilamaz.");
                return;
            }

            local.Trace("Target icindeki alanlar: {0}", string.Join(", ", target.Attributes.Keys));

            // --- Alan bazli degisiklik tespiti ---
            if (Degisti<string>(target, preImage, "emailaddress1"))
            {
                var eski = preImage.GetAttributeValue<string>("emailaddress1");
                var yeni = target.GetAttributeValue<string>("emailaddress1");
                local.Trace("E-posta degisti: '{0}' -> '{1}'", eski, yeni);

                if (!string.IsNullOrWhiteSpace(yeni))
                    target["emailaddress1"] = yeni.Trim().ToLowerInvariant();
            }

            if (Degisti<string>(target, preImage, "telephone1"))
            {
                var yeni = PreLeadCreate.TelefonNormalize(target.GetAttributeValue<string>("telephone1"));
                if (!string.IsNullOrEmpty(yeni))
                    target["telephone1"] = yeni;
            }

            // --- Is kurali: tutar degisimi ---
            if (target.Contains("estimatedamount"))
            {
                var eskiTutar = preImage.GetAttributeValue<Money>("estimatedamount");
                var yeniTutar = target.GetAttributeValue<Money>("estimatedamount");

                var eskiDeger = eskiTutar == null ? 0m : eskiTutar.Value;
                var yeniDeger = yeniTutar == null ? 0m : yeniTutar.Value;

                local.Trace("Tahmini tutar: {0} -> {1}", eskiDeger, yeniDeger);

                // Tutar iki katindan fazla artiyorsa onay gerektir
                if (eskiDeger > 0 && yeniDeger > eskiDeger * 2)
                {
                    throw new InvalidPluginExecutionException(
                        string.Format(
                            "Tahmini tutar {0:N2} degerinden {1:N2} degerine cikarilamaz. " +
                            "Iki katindan fazla artis icin yonetici onayi gerekir.",
                            eskiDeger, yeniDeger));
                }
            }

            // --- Kapatilmis lead uzerinde degisiklige izin verme ---
            var mevcutState = preImage.GetAttributeValue<OptionSetValue>("statecode");
            if (mevcutState != null && mevcutState.Value == 2) // 2 = Disqualified
            {
                // Yalnizca statecode'u degistiren islem (yeniden acma) serbest
                if (!target.Contains("statecode"))
                {
                    throw new InvalidPluginExecutionException(
                        "Elenmis bir lead uzerinde degisiklik yapilamaz. Once kaydi yeniden acin.");
                }
            }

            // PostOperation icin not birak
            local.PaylasilanDegerYaz("PreLeadUpdate.DegisenAlanlar",
                string.Join(",", target.Attributes.Keys));
        }

        /// <summary>
        /// Alan gercekten degisti mi? Target'ta yoksa degismemistir.
        /// Target'ta varsa PreImage'daki degerle karsilastirilir.
        /// </summary>
        private static bool Degisti<T>(Entity target, Entity preImage, string alan)
        {
            if (!target.Contains(alan)) return false;

            var yeni = target.GetAttributeValue<T>(alan);
            var eski = preImage.GetAttributeValue<T>(alan);

            return !Equals(yeni, eski);
        }
    }
}
