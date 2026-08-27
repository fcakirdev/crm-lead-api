using System;
using System.Collections.Generic;
using CrmLeadApi.Plugins.Lead;
using FakeXrmEasy;
using Microsoft.Xrm.Sdk;
using Xunit;

namespace CrmLeadApi.Plugins.Tests
{
    /// <summary>
    /// PreValidation asamasinda calisan silme kontrolu.
    ///
    /// Dikkat: burada Target bir Entity degil, EntityReference.
    /// Delete mesajinda platform yalnizca hangi kaydin silinecegini gonderir,
    /// alan degerlerini gondermez. Plugin kaydi kendisi Retrieve eder.
    /// Test de bu yuzden kaydi once context'e koymak zorunda.
    /// </summary>
    public class PreValidateLeadDeleteTests
    {
        [Fact]
        public void DonusturulmusLead_Silinemez()
        {
            var leadId = Guid.NewGuid();

            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>
            {
                new Entity("lead")
                {
                    Id = leadId,
                    ["subject"] = "Donusturulmus kayit",
                    ["statecode"] = new OptionSetValue(1)   // 1 = Qualified
                }
            });

            var pluginContext = PluginTestHelper.OlusturRef(
                ctx, "Delete", new EntityReference("lead", leadId));

            var hata = Assert.Throws<InvalidPluginExecutionException>(
                () => ctx.ExecutePluginWith<PreValidateLeadDelete>(pluginContext));

            Assert.Contains("Donusturulmus", hata.Message);
        }

        [Fact]
        public void AcikAktivitesiOlanLead_Silinemez()
        {
            var leadId = Guid.NewGuid();

            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>
            {
                new Entity("lead")
                {
                    Id = leadId,
                    ["statecode"] = new OptionSetValue(0)
                },
                new Entity("activitypointer")
                {
                    Id = Guid.NewGuid(),
                    ["regardingobjectid"] = new EntityReference("lead", leadId),
                    ["statecode"] = new OptionSetValue(0)   // 0 = Open
                }
            });

            var pluginContext = PluginTestHelper.OlusturRef(
                ctx, "Delete", new EntityReference("lead", leadId));

            var hata = Assert.Throws<InvalidPluginExecutionException>(
                () => ctx.ExecutePluginWith<PreValidateLeadDelete>(pluginContext));

            Assert.Contains("tamamlanmamis aktivite", hata.Message);
        }

        [Fact]
        public void TemizLead_Silinebilir()
        {
            var leadId = Guid.NewGuid();

            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>
            {
                new Entity("lead")
                {
                    Id = leadId,
                    ["statecode"] = new OptionSetValue(0)
                }
            });

            var pluginContext = PluginTestHelper.OlusturRef(
                ctx, "Delete", new EntityReference("lead", leadId));

            // Hata firlatmamali
            ctx.ExecutePluginWith<PreValidateLeadDelete>(pluginContext);
        }
    }

    /// <summary>
    /// Update pluginlerinin en kritik kavrami: PreImage.
    ///
    /// Update mesajinda Target SADECE degisen alanlari tasir. Kullanici
    /// yalnizca tutari degistirdiyse Target icinde statecode YOKTUR.
    /// Kaydin degismeyen degerlerine ulasmanin tek yolu PreImage'dir.
    ///
    /// Bu testler PreImage olmadan pluginin dogru calisamayacagini da gosteriyor.
    /// </summary>
    public class PreLeadUpdateTests
    {
        [Fact]
        public void TutarIkiKatindanFazlaArtarsa_HataFirlatir()
        {
            var leadId = Guid.NewGuid();
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            // Kullanici SADECE tutari degistirdi
            var target = new Entity("lead", leadId)
            {
                ["estimatedamount"] = new Money(300000m)
            };

            // Kaydin onceki hali
            var preImage = new Entity("lead", leadId)
            {
                ["estimatedamount"] = new Money(100000m),
                ["statecode"] = new OptionSetValue(0)
            };

            var pluginContext = PluginTestHelper
                .Olustur(ctx, "Update", target)
                .PreImageEkle(preImage);

            var hata = Assert.Throws<InvalidPluginExecutionException>(
                () => ctx.ExecutePluginWith<PreLeadUpdate>(pluginContext));

            Assert.Contains("yonetici onayi", hata.Message);
        }

        [Fact]
        public void TutarMakulArtarsa_HataFirlatmaz()
        {
            var leadId = Guid.NewGuid();
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead", leadId)
            {
                ["estimatedamount"] = new Money(150000m)
            };

            var preImage = new Entity("lead", leadId)
            {
                ["estimatedamount"] = new Money(100000m),
                ["statecode"] = new OptionSetValue(0)
            };

            var pluginContext = PluginTestHelper
                .Olustur(ctx, "Update", target)
                .PreImageEkle(preImage);

            ctx.ExecutePluginWith<PreLeadUpdate>(pluginContext);
        }

        [Fact]
        public void ElenmisLeadUzerindeDegisiklikYapilamaz()
        {
            var leadId = Guid.NewGuid();
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead", leadId)
            {
                ["telephone1"] = "5551112233"
            };

            var preImage = new Entity("lead", leadId)
            {
                ["statecode"] = new OptionSetValue(2)   // 2 = Disqualified
            };

            var pluginContext = PluginTestHelper
                .Olustur(ctx, "Update", target)
                .PreImageEkle(preImage);

            var hata = Assert.Throws<InvalidPluginExecutionException>(
                () => ctx.ExecutePluginWith<PreLeadUpdate>(pluginContext));

            Assert.Contains("Elenmis", hata.Message);
        }

        [Fact]
        public void ElenmisLeadYenidenAcilabilir()
        {
            // Kural: elenmis lead uzerinde degisiklik yapilamaz.
            // Istisna: kaydi yeniden acan islem serbest olmali,
            // yoksa elenen lead sonsuza kadar kilitli kalirdi.
            var leadId = Guid.NewGuid();
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead", leadId)
            {
                ["statecode"] = new OptionSetValue(0)
            };

            var preImage = new Entity("lead", leadId)
            {
                ["statecode"] = new OptionSetValue(2)
            };

            var pluginContext = PluginTestHelper
                .Olustur(ctx, "Update", target)
                .PreImageEkle(preImage);

            ctx.ExecutePluginWith<PreLeadUpdate>(pluginContext);
        }

        [Fact]
        public void PreImageYoksa_PluginSessizceCikar()
        {
            // Step kaydinda PreImage tanimlanmayi unutulursa plugin
            // patlamamali, karsilastirma yapamadigini loglayip cikmali.
            var leadId = Guid.NewGuid();
            var ctx = new XrmFakedContext();
            ctx.Initialize(new List<Entity>());

            var target = new Entity("lead", leadId)
            {
                ["estimatedamount"] = new Money(999999m)
            };

            var pluginContext = PluginTestHelper.Olustur(ctx, "Update", target);

            // PreImage eklemedik. Hata firlatmamali.
            ctx.ExecutePluginWith<PreLeadUpdate>(pluginContext);
        }
    }
}
