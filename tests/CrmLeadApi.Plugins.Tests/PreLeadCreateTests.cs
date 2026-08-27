using System;
using System.Collections.Generic;
using CrmLeadApi.Plugins.Lead;
using FakeXrmEasy;
using Microsoft.Xrm.Sdk;
using Xunit;

namespace CrmLeadApi.Plugins.Tests
{
    /// <summary>
    /// PreLeadCreate testleri.
    ///
    /// FakeXrmEasy burada devreye giriyor: XrmFakedContext, bellekte calisan
    /// sahte bir Dataverse. Initialize ile icine kayit koyuyoruz, plugin
    /// RetrieveMultiple cagirdiginda gercekten o kayitlar donuyor.
    ///
    /// Hicbir ortama baglanmiyoruz. Testler milisaniyeler icinde calisiyor,
    /// internet gerekmiyor, trial suresi dolsa bile calismaya devam ediyor.
    /// </summary>
    public class PreLeadCreateTests
    {
        /// <summary>Testlerde tekrar eden acik lead kaydini uretir.</summary>
        private static Entity AcikLead(string email = null, string telefon = null)
        {
            var lead = new Entity("lead")
            {
                Id = Guid.NewGuid(),
                ["subject"] = "Mevcut kayit",
                ["statecode"] = new OptionSetValue(0)   // 0 = Open
            };

            if (email != null) lead["emailaddress1"] = email;
            if (telefon != null) lead["telephone1"] = telefon;

            return lead;
        }

        [Fact]
        public void AyniEpostaIleAcikLeadVarsa_HataFirlatir()
        {
            // Arrange
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>
            {
                AcikLead(email: "test@ornek.com")
            });

            var target = new Entity("lead")
            {
                ["lastname"] = "Deneme",
                ["emailaddress1"] = "test@ornek.com"
            };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Create", target);

            // Act + Assert
            var hata = Assert.Throws<InvalidPluginExecutionException>(
                () => ctx.ExecutePluginWith<PreLeadCreate>(pluginContext));

            Assert.Contains("test@ornek.com", hata.Message);
        }

        [Fact]
        public void KapaliLeadMukerrerSayilmaz_HataFirlatmaz()
        {
            // Elenmis (statecode = 2) bir lead ile ayni e-posta kullanilabilmeli.
            // Aksi halde bir musteri bir kez elendikten sonra bir daha
            // sisteme girilemezdi.
            var ctx = new XrmFakedContext();

            var kapaliLead = AcikLead(email: "test@ornek.com");
            kapaliLead["statecode"] = new OptionSetValue(2);   // 2 = Disqualified

            ctx.Initialize(new List<Entity> { kapaliLead });

            var target = new Entity("lead")
            {
                ["lastname"] = "Deneme",
                ["emailaddress1"] = "test@ornek.com"
            };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Create", target);

            // Hata firlatmamali
            ctx.ExecutePluginWith<PreLeadCreate>(pluginContext);
        }

        [Fact]
        public void TelefonNormalizeEdilerekTargetaYazilir()
        {
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead")
            {
                ["lastname"] = "Deneme",
                ["telephone1"] = "+90 555 111 22 33"
            };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Create", target);

            ctx.ExecutePluginWith<PreLeadCreate>(pluginContext);

            // PreOperation'da Target'a yazmak yeterli; ayrica Update cagrilmiyor.
            // Test de tam olarak bunu dogruluyor: ayni nesne uzerinde degisiklik.
            Assert.Equal("5551112233", target.GetAttributeValue<string>("telephone1"));
        }

        [Fact]
        public void EpostaKucukHarfeCevrilir()
        {
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead")
            {
                ["lastname"] = "Deneme",
                ["emailaddress1"] = "  TEST@Ornek.COM  "
            };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Create", target);

            ctx.ExecutePluginWith<PreLeadCreate>(pluginContext);

            Assert.Equal("test@ornek.com", target.GetAttributeValue<string>("emailaddress1"));
        }

        [Fact]
        public void KaynakKanalBosIse_VarsayilanAtanir()
        {
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead") { ["lastname"] = "Deneme" };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Create", target);

            ctx.ExecutePluginWith<PreLeadCreate>(pluginContext);

            Assert.True(target.Contains("leadsourcecode"));
            Assert.Equal(8, target.GetAttributeValue<OptionSetValue>("leadsourcecode").Value);
        }

        [Fact]
        public void SubjectBosIse_AdSoyaddanUretilir()
        {
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead")
            {
                ["firstname"] = "Ahmet",
                ["lastname"] = "Yilmaz"
            };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Create", target);

            ctx.ExecutePluginWith<PreLeadCreate>(pluginContext);

            Assert.Equal("Ahmet Yilmaz - Yeni Talep", target.GetAttributeValue<string>("subject"));
        }

        [Fact]
        public void DepthBirdenBuyukse_PluginErkenCikar()
        {
            // Sonsuz dongu korumasi. Mukerrer kayit VAR ama plugin
            // baska bir plugin tarafindan tetiklendigi icin calismamali.
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>
            {
                AcikLead(email: "test@ornek.com")
            });

            var target = new Entity("lead")
            {
                ["lastname"] = "Deneme",
                ["emailaddress1"] = "test@ornek.com"
            };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Create", target, depth: 2);

            // Depth = 2 oldugu icin PluginBase erken cikacak, hata firlamayacak
            ctx.ExecutePluginWith<PreLeadCreate>(pluginContext);

            // Normalizasyon da yapilmadi cunku plugin hic calismadi
            Assert.False(target.Contains("leadsourcecode"));
        }
    }
}
