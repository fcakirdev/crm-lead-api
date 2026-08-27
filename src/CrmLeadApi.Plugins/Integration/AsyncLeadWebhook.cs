using System;
using System.IO;
using System.Net;
using System.Text;
using CrmLeadApi.Plugins.Core;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace CrmLeadApi.Plugins.Integration
{
    /// <summary>
    /// KAYIT: Message=Create | Entity=lead | Stage=PostOperation (40) | Mode=ASYNCHRONOUS
    ///        Secure Configuration alanina hedef URL ve API anahtari girilir.
    ///
    /// NEDEN ASENKRON VE NEDEN TRANSACTION DISINDA:
    /// Harici bir sisteme HTTP cagrisi yapiyoruz. Bu islem:
    ///  - Yavas olabilir (kullaniciyi bekletmemeli)
    ///  - Basarisiz olabilir (CRM kaydinin kaydedilmesini engellememeli)
    ///  - GERI ALINAMAZ (rollback olursa CRM'de kayit yok ama karsi sistemde var olur)
    ///
    /// Bu ucu birden, senkron plugin icinde HTTP cagrisi yapmamak icin yeterli sebeptir.
    /// Asenkron plugin ana transaction tamamlandiktan SONRA calisir.
    ///
    /// SANDBOX KISITLARI:
    ///  - Yalnizca HTTPS. HTTP cagrisi engellenir.
    ///  - Dosya sistemine, registry'ye, event log'a erisim yok.
    ///  - 2 dakika calisma suresi siniri.
    ///  - TLS 1.2 acikca ayarlanmali; varsayilan protokol yetersiz kalabilir.
    ///
    /// ALTERNATIF: Bu is icin Webhook veya Azure Service Bus kaydi da yapilabilir
    /// (Plugin Registration Tool > Register New Web Hook). Kod yazmadan, daha
    /// dayanikli bir kuyruk mekanizmasi elde edilir. Ureim ortaminda tercih edilen budur.
    /// </summary>
    public class AsyncLeadWebhook : PluginBase
    {
        public AsyncLeadWebhook(string unsecureConfig, string secureConfig)
            : base(unsecureConfig, secureConfig)
        {
        }

        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var target = local.Target;
            if (target == null || target.LogicalName != "lead") return;

            // --- Yapilandirmayi oku ---
            // SecureConfig ornegi:
            // {"url":"https://ornek.azurewebsites.net/hooks/lead","apiKey":"..."}
            if (string.IsNullOrWhiteSpace(local.SecureConfig))
            {
                local.Trace("Secure configuration bos. Step kaydinda tanimlayin.");
                return;
            }

            var url = DegerAl(local.SecureConfig, "url");
            var apiKey = DegerAl(local.SecureConfig, "apiKey");

            if (string.IsNullOrWhiteSpace(url))
            {
                local.Trace("Yapilandirmada url bulunamadi.");
                return;
            }

            local.Trace("Hedef URL: {0}", url);

            // --- Gonderilecek veriyi hazirla ---
            // Asenkron calistigimiz icin kayit artik veritabaninda; guncel halini okuyabiliriz.
            var lead = local.SystemService.Retrieve("lead", target.Id,
                new ColumnSet("subject", "firstname", "lastname",
                              "emailaddress1", "telephone1", "createdon"));

            var govde = new StringBuilder();
            govde.Append("{");
            govde.AppendFormat("\"leadId\":\"{0}\",", lead.Id);
            govde.AppendFormat("\"subject\":\"{0}\",", JsonKacis(lead.GetAttributeValue<string>("subject")));
            govde.AppendFormat("\"firstName\":\"{0}\",", JsonKacis(lead.GetAttributeValue<string>("firstname")));
            govde.AppendFormat("\"lastName\":\"{0}\",", JsonKacis(lead.GetAttributeValue<string>("lastname")));
            govde.AppendFormat("\"email\":\"{0}\",", JsonKacis(lead.GetAttributeValue<string>("emailaddress1")));
            govde.AppendFormat("\"phone\":\"{0}\",", JsonKacis(lead.GetAttributeValue<string>("telephone1")));
            govde.AppendFormat("\"createdOn\":\"{0:yyyy-MM-ddTHH:mm:ssZ}\"", lead.GetAttributeValue<DateTime>("createdon"));
            govde.Append("}");

            // --- HTTP cagrisi ---
            try
            {
                // Sandbox'ta bu satir olmadan TLS el sikismasi basarisiz olabilir.
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

                var istek = (HttpWebRequest)WebRequest.Create(url);
                istek.Method = "POST";
                istek.ContentType = "application/json";
                istek.Timeout = 30000;

                if (!string.IsNullOrWhiteSpace(apiKey))
                    istek.Headers.Add("X-API-KEY", apiKey);

                var veri = Encoding.UTF8.GetBytes(govde.ToString());
                istek.ContentLength = veri.Length;

                using (var akis = istek.GetRequestStream())
                    akis.Write(veri, 0, veri.Length);

                using (var cevap = (HttpWebResponse)istek.GetResponse())
                using (var okuyucu = new StreamReader(cevap.GetResponseStream()))
                {
                    var icerik = okuyucu.ReadToEnd();
                    local.Trace("Webhook cevabi: {0} - {1}", (int)cevap.StatusCode, icerik);
                }
            }
            catch (WebException ex)
            {
                // Asenkron pluginde firlatilan hata ana islemi geri ALMAZ.
                // Hata System Jobs listesinde gorunur ve yeniden denenebilir.
                local.Trace("Webhook cagrisi basarisiz: {0}", ex.Message);
                throw new InvalidPluginExecutionException(
                    "Harici sisteme bildirim gonderilemedi: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Cok basit JSON deger okuyucu. Sandbox'ta Newtonsoft.Json gibi harici
        /// kutuphaneler kullanilamadigi icin (assembly'nin kendi kendine yeterli
        /// olmasi gerekir) elle ayristiriyoruz.
        ///
        /// Alternatif: DataContractJsonSerializer (System.Runtime.Serialization)
        /// kullanmak. .NET Framework'un parcasi oldugu icin sandbox'ta calisir.
        /// </summary>
        private static string DegerAl(string json, string anahtar)
        {
            var arama = "\"" + anahtar + "\"";
            var i = json.IndexOf(arama, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;

            i = json.IndexOf(':', i);
            if (i < 0) return null;

            var basla = json.IndexOf('"', i);
            if (basla < 0) return null;

            var bitir = json.IndexOf('"', basla + 1);
            if (bitir < 0) return null;

            return json.Substring(basla + 1, bitir - basla - 1);
        }

        private static string JsonKacis(string deger)
        {
            if (string.IsNullOrEmpty(deger)) return string.Empty;
            return deger.Replace("\\", "\\\\").Replace("\"", "\\\"")
                        .Replace("\r", " ").Replace("\n", " ");
        }
    }

    /// <summary>
    /// KAYIT: Custom API veya zamanlanmis is uzerinden cagrilir.
    ///
    /// TOPLU ISLEM (ExecuteMultiple):
    /// Tek tek Update cagirmak yerine istekleri paketleyip tek seferde gondermek,
    /// yuzlerce kayitta ciddi fark yaratir. Sinir: istek basina 1000 kayit.
    ///
    /// ContinueOnError = true ise bir kayittaki hata digerlerini durdurmaz;
    /// hangi isteklerin patladigini Responses koleksiyonundan cikarirsin.
    /// </summary>
    public class TopluLeadGuncelle : PluginBase
    {
        private const int ParcaBoyutu = 200;

        protected override void ExecutePlugin(LocalPluginContext local)
        {
            var eskiLeadler = BayatLeadleriGetir(local);
            local.Trace("Islenecek kayit sayisi: {0}", eskiLeadler.Entities.Count);

            if (eskiLeadler.Entities.Count == 0) return;

            var istek = YeniToplu();
            var toplamHata = 0;

            foreach (var lead in eskiLeadler.Entities)
            {
                var guncelleme = new Entity("lead", lead.Id)
                {
                    ["statecode"] = new OptionSetValue(2),  // Disqualified
                    ["statuscode"] = new OptionSetValue(4)  // Lost / Elendi
                };

                istek.Requests.Add(new UpdateRequest { Target = guncelleme });

                if (istek.Requests.Count >= ParcaBoyutu)
                {
                    toplamHata += Calistir(local, istek);
                    istek = YeniToplu();
                }
            }

            if (istek.Requests.Count > 0)
                toplamHata += Calistir(local, istek);

            local.Trace("Toplu islem bitti. Hatali kayit sayisi: {0}", toplamHata);
        }

        private static ExecuteMultipleRequest YeniToplu()
        {
            return new ExecuteMultipleRequest
            {
                Settings = new ExecuteMultipleSettings
                {
                    ContinueOnError = true,
                    ReturnResponses = true
                },
                Requests = new OrganizationRequestCollection()
            };
        }

        private static int Calistir(LocalPluginContext local, ExecuteMultipleRequest istek)
        {
            local.Trace("Paket gonderiliyor: {0} istek", istek.Requests.Count);

            var cevap = (ExecuteMultipleResponse)local.SystemService.Execute(istek);
            var hata = 0;

            foreach (var sonuc in cevap.Responses)
            {
                if (sonuc.Fault == null) continue;

                hata++;
                local.Trace("  Istek #{0} basarisiz: {1}", sonuc.RequestIndex, sonuc.Fault.Message);
            }

            return hata;
        }

        private static EntityCollection BayatLeadleriGetir(LocalPluginContext local)
        {
            var query = new QueryExpression("lead")
            {
                ColumnSet = new ColumnSet("leadid"),
                NoLock = true,
                TopCount = 1000,
                Criteria = new FilterExpression(LogicalOperator.And)
            };

            query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0);
            query.Criteria.AddCondition("createdon", ConditionOperator.OlderThanXDays, 180);

            return local.SystemService.RetrieveMultiple(query);
        }
    }
}
