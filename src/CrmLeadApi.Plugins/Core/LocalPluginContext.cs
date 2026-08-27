using System;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Plugins.Core
{
    /// <summary>
    /// IServiceProvider'dan cikan her seyi tek bir nesnede toplar.
    /// Pluginler bu nesne uzerinden calisir, IServiceProvider'i hic gormez.
    /// </summary>
    public class LocalPluginContext
    {
        public IPluginExecutionContext Context { get; private set; }
        public ITracingService TracingService { get; private set; }
        public IOrganizationServiceFactory ServiceFactory { get; private set; }

        /// <summary>
        /// Islemi baslatan kullanicinin yetkileriyle calisan servis.
        /// Varsayilan olarak bunu kullan: kullanicinin gormemesi gereken kayda
        /// plugin uzerinden erisilmesini engeller.
        /// </summary>
        public IOrganizationService UserService { get; private set; }

        /// <summary>Yapilandirma degerleri (step kaydinda girilir).</summary>
        public string UnsecureConfig { get; private set; }
        public string SecureConfig { get; private set; }

        private IOrganizationService _systemService;

        /// <summary>
        /// SYSTEM yetkisiyle calisan servis. Kullanicinin yetkisi olmayan bir kayda
        /// yazmak gerektiginde kullanilir (ornegin audit/log kaydi).
        /// Dikkatli kullan: guvenlik modelini bypass eder.
        /// </summary>
        public IOrganizationService SystemService
        {
            get
            {
                if (_systemService == null)
                    _systemService = ServiceFactory.CreateOrganizationService(null);
                return _systemService;
            }
        }

        public LocalPluginContext(IServiceProvider serviceProvider, string unsecureConfig, string secureConfig)
        {
            Context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            TracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            ServiceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            UserService = ServiceFactory.CreateOrganizationService(Context.UserId);

            UnsecureConfig = unsecureConfig;
            SecureConfig = secureConfig;
        }

        public string MessageName { get { return Context.MessageName; } }
        public string PrimaryEntityName { get { return Context.PrimaryEntityName; } }

        /// <summary>Create/Update mesajlarinda gelen, sadece DEGISEN alanlari iceren entity.</summary>
        public Entity Target
        {
            get
            {
                if (Context.InputParameters.Contains("Target") &&
                    Context.InputParameters["Target"] is Entity)
                    return (Entity)Context.InputParameters["Target"];
                return null;
            }
        }

        /// <summary>Delete, SetState, Assign gibi mesajlarda Target bir EntityReference'tir.</summary>
        public EntityReference TargetRef
        {
            get
            {
                if (Context.InputParameters.Contains("Target") &&
                    Context.InputParameters["Target"] is EntityReference)
                    return (EntityReference)Context.InputParameters["Target"];
                return null;
            }
        }

        /// <summary>
        /// Islem oncesi kaydin hali. Update pluginlerinde kritik:
        /// Target sadece degisen alanlari tasir, degismeyenler icin PreImage gerekir.
        /// Step kaydinda tanimlanmis olmali.
        /// </summary>
        public Entity PreImage(string ad = "PreImage")
        {
            return Context.PreEntityImages.Contains(ad) ? Context.PreEntityImages[ad] : null;
        }

        /// <summary>Islem sonrasi kaydin hali. Sadece PostOperation asamasinda dolar.</summary>
        public Entity PostImage(string ad = "PostImage")
        {
            return Context.PostEntityImages.Contains(ad) ? Context.PostEntityImages[ad] : null;
        }

        /// <summary>
        /// Ayni islem icindeki pluginler arasi veri tasima kanali.
        /// Ornek: PreOperation'da hesaplanan bir degeri PostOperation'a gecirmek.
        /// </summary>
        public void PaylasilanDegerYaz(string anahtar, object deger)
        {
            Context.SharedVariables[anahtar] = deger;
        }

        public T PaylasilanDegerOku<T>(string anahtar)
        {
            // Alt asamalarda ParentContext uzerinden de bakilmasi gerekebilir.
            var ctx = Context;
            while (ctx != null)
            {
                if (ctx.SharedVariables.Contains(anahtar))
                    return (T)ctx.SharedVariables[anahtar];
                ctx = ctx.ParentContext;
            }
            return default(T);
        }

        public void Trace(string format, params object[] args)
        {
            if (TracingService == null) return;
            TracingService.Trace(args == null || args.Length == 0 ? format : string.Format(format, args));
        }
    }
}
