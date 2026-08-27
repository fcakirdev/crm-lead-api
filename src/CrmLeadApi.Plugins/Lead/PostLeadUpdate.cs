using System;
using System.Text;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Plugins.Lead
{
    /// <summary>
    /// KAYIT: Message=Update | Entity=lead | Stage=PostOperation (40) | Mode=Asynchronous
    ///        PreImage  adi: "PreImage"  (statuscode, estimatedamount, ownerid)
    ///        PostImage adi: "PostImage" (statuscode, estimatedamount, ownerid, subject)
    ///
    /// NEDEN ASENKRON:
    /// Bu plugin sadece log/not yaziyor; kullanicinin islemini bekletmesine gerek yok.
    /// Asenkron pluginler ana transaction'in DISINDA, islem tamamlandiktan sonra calisir.
    ///
    /// Bunun iki sonucu var:
    ///  1. Burada firlatilan hata ana islemi geri almaz. Kayit kaydedilmis olur,
    ///     sadece System Job kaydinda hata gorunur.
    ///  2. Target uzerinde yapilan degisiklikler ETKISIZDIR. Kayit zaten yazilmistir.
    ///     Degisiklik icin acikca Update cagirmak gerekir.
    ///
    /// PRE + POST IMAGE BIRLIKTE:
    /// Ikisini karsilastirarak "neyin neye dondugunu" tam olarak cikarabiliriz.
    /// Denetim (audit) kaydi uretmenin standart yolu budur.
    /// </summary>
    public class PostLeadUpdate : PluginBase
    {
        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var preImage = local.PreImage();
            var postImage = local.PostImage();

            if (preImage == null || postImage == null)
            {
                local.Trace("PreImage veya PostImage eksik, karsilastirma yapilamiyor.");
                return;
            }

            var leadId = postImage.Id;
            var degisiklikler = new StringBuilder();

            // --- Durum degisikligi ---
            var eskiDurum = preImage.GetAttributeValue<OptionSetValue>("statuscode");
            var yeniDurum = postImage.GetAttributeValue<OptionSetValue>("statuscode");

            if (Farkli(eskiDurum, yeniDurum))
            {
                var satir = string.Format("Durum: {0} -> {1}",
                    DurumMetni(eskiDurum), DurumMetni(yeniDurum));
                degisiklikler.AppendLine(satir);
                local.Trace(satir);
            }

            // --- Tutar degisikligi ---
            var eskiTutar = preImage.GetAttributeValue<Money>("estimatedamount");
            var yeniTutar = postImage.GetAttributeValue<Money>("estimatedamount");

            if (Farkli(eskiTutar, yeniTutar))
            {
                var satir = string.Format("Tahmini tutar: {0:N2} -> {1:N2}",
                    eskiTutar == null ? 0m : eskiTutar.Value,
                    yeniTutar == null ? 0m : yeniTutar.Value);
                degisiklikler.AppendLine(satir);
                local.Trace(satir);
            }

            // --- Sahip degisikligi ---
            var eskiSahip = preImage.GetAttributeValue<EntityReference>("ownerid");
            var yeniSahip = postImage.GetAttributeValue<EntityReference>("ownerid");

            if (eskiSahip != null && yeniSahip != null && eskiSahip.Id != yeniSahip.Id)
            {
                var satir = string.Format("Sahip degisti: {0} -> {1}",
                    eskiSahip.Name ?? eskiSahip.Id.ToString(),
                    yeniSahip.Name ?? yeniSahip.Id.ToString());
                degisiklikler.AppendLine(satir);
                local.Trace(satir);
            }

            if (degisiklikler.Length == 0)
            {
                local.Trace("Izlenen alanlarda degisiklik yok, not olusturulmayacak.");
                return;
            }

            // --- Not (annotation) olustur ---
            // SystemService kullaniyoruz: islemi yapan kullanicinin not yazma yetkisi
            // olmasa bile denetim kaydi olusmali.
            var not = new Entity("annotation")
            {
                ["subject"] = "Otomatik degisiklik kaydi",
                ["notetext"] = string.Format("{0}\r\nIslemi yapan: {1}\r\nZaman (UTC): {2:yyyy-MM-dd HH:mm:ss}",
                    degisiklikler.ToString(),
                    local.Context.InitiatingUserId,
                    DateTime.UtcNow),
                ["objectid"] = new EntityReference("lead", leadId),
                ["objecttypecode"] = "lead"
            };

            var notId = local.SystemService.Create(not);
            local.Trace("Denetim notu olusturuldu: {0}", notId);
        }

        private static bool Farkli(OptionSetValue a, OptionSetValue b)
        {
            if (a == null && b == null) return false;
            if (a == null || b == null) return true;
            return a.Value != b.Value;
        }

        private static bool Farkli(Money a, Money b)
        {
            if (a == null && b == null) return false;
            if (a == null || b == null) return true;
            return a.Value != b.Value;
        }

        private static string DurumMetni(OptionSetValue durum)
        {
            if (durum == null) return "(bos)";

            switch (durum.Value)
            {
                case 1: return "Yeni";
                case 2: return "Iletisim Kuruldu";
                case 3: return "Nitelikli";
                case 4: return "Elendi";
                default: return durum.Value.ToString();
            }
        }
    }
}
