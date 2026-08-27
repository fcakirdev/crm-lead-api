using System;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Plugins.Core
{
    /// <summary>
    /// Tum pluginlerin turedigi taban sinif.
    ///
    /// Neden taban sinif:
    ///  - Servislerin cikarilmasi (context, service, tracing) her pluginde tekrar etmesin
    ///  - Sonsuz dongu korumasi tek yerde olsun
    ///  - Hata yonetimi tutarli olsun: is kurali hatasi kullaniciya, teknik hata loga
    ///  - Giris/cikis trace loglari standart olsun
    ///
    /// Plugin siniflari Execute yerine ExecutePlugin metodunu override eder.
    /// </summary>
    public abstract class PluginBase : IPlugin
    {
        /// <summary>Plugin step'ine kayit sirasinda girilen, sifrelenmemis yapilandirma.</summary>
        protected string UnsecureConfig { get; private set; }

        /// <summary>
        /// Sifrelenmis yapilandirma. API anahtari, endpoint gibi hassas degerler burada tutulur;
        /// solution export edildiginde disari cikmaz.
        /// </summary>
        protected string SecureConfig { get; private set; }

        protected PluginBase()
        {
        }

        /// <summary>
        /// Plugin Registration Tool bu constructor'i otomatik bulur ve
        /// step'e girilen yapilandirma degerlerini buraya gecer.
        /// </summary>
        protected PluginBase(string unsecureConfig, string secureConfig)
        {
            UnsecureConfig = unsecureConfig;
            SecureConfig = secureConfig;
        }

        /// <summary>
        /// Bu derinlikten sonra plugin calismaz. Depth, kullanici islemi icin 1'dir;
        /// plugin/workflow tarafindan tetiklenen her islemde bir artar.
        /// Kendi yazdigi kaydi tekrar tetikleyen pluginlerde sonsuz donguyu bu deger keser.
        /// </summary>
        protected virtual int MaxDepth
        {
            get { return 1; }
        }

        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
                throw new ArgumentNullException("serviceProvider");

            var local = new LocalPluginContext(serviceProvider, UnsecureConfig, SecureConfig);
            var pluginName = GetType().Name;

            local.Trace(
                "=== {0} BASLADI | Message={1} | Entity={2} | Stage={3} | Mode={4} | Depth={5} | IsInTransaction={6} ===",
                pluginName,
                local.MessageName,
                local.PrimaryEntityName,
                StageAdi(local.Context.Stage),
                local.Context.Mode == 0 ? "Synchronous" : "Asynchronous",
                local.Context.Depth,
                local.Context.IsInTransaction);

            try
            {
                if (local.Context.Depth > MaxDepth)
                {
                    local.Trace("Depth ({0}) > MaxDepth ({1}). Sonsuz dongu korumasi devrede, cikiliyor.",
                        local.Context.Depth, MaxDepth);
                    return;
                }

                ExecutePlugin(local);
            }
            catch (InvalidPluginExecutionException)
            {
                // Is kurali hatasi. Mesaji kullaniciya gostermek istiyoruz, oldugu gibi birak.
                throw;
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                local.Trace("PLATFORM HATASI: {0}", ex.ToString());
                throw new InvalidPluginExecutionException(
                    string.Format("{0} icinde platform hatasi olustu: {1}", pluginName, ex.Message), ex);
            }
            catch (Exception ex)
            {
                local.Trace("BEKLENMEYEN HATA: {0}", ex.ToString());
                throw new InvalidPluginExecutionException(
                    string.Format("{0} icinde beklenmeyen bir hata olustu. Detay trace logunda.", pluginName), ex);
            }
            finally
            {
                local.Trace("=== {0} BITTI ===", pluginName);
            }
        }

        protected abstract void ExecutePlugin(LocalPluginContext local);

        private static string StageAdi(int stage)
        {
            switch (stage)
            {
                case 10: return "PreValidation";
                case 20: return "PreOperation";
                case 30: return "MainOperation";
                case 40: return "PostOperation";
                default: return stage.ToString();
            }
        }
    }
}
