using CrmLeadApi.Plugins.Lead;
using Xunit;

namespace CrmLeadApi.Plugins.Tests
{
    /// <summary>
    /// En basit test turu: saf fonksiyon.
    ///
    /// TelefonNormalize hicbir dis bagimliliga sahip degil - ne Dataverse,
    /// ne context, ne servis. Girdi alir, cikti verir. Bu tur metotlari
    /// test etmek icin FakeXrmEasy'ye bile ihtiyac yok.
    ///
    /// Plugin yazarken is mantigini bu sekilde ayirmak, test edilebilirligin
    /// temel kurali: platformdan bagimsiz olan her sey ayri bir metoda cikar.
    ///
    /// [Theory] + [InlineData]: ayni testi farkli girdilerle calistirir.
    /// Her satir ayri bir test olarak raporlanir; hangisinin patladigini
    /// dogrudan gorursun.
    /// </summary>
    public class TelefonNormalizeTests
    {
        [Theory]
        [InlineData("+90 555 111 22 33", "5551112233")]  // ulke kodu + bosluklar
        [InlineData("0555 111 22 33", "5551112233")]     // bastaki sifir
        [InlineData("5551112233", "5551112233")]          // zaten dogru format
        [InlineData("905551112233", "5551112233")]        // bosluksuz ulke kodu
        [InlineData("(0555) 111-22-33", "5551112233")]    // parantez ve tire
        public void GecerliFormatlar_OnHaneyeIndirgenir(string girdi, string beklenen)
        {
            var sonuc = PreLeadCreate.TelefonNormalize(girdi);

            Assert.Equal(beklenen, sonuc);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public void BosDegerler_NullDoner(string girdi)
        {
            var sonuc = PreLeadCreate.TelefonNormalize(girdi);

            Assert.Null(sonuc);
        }

        [Fact]
        public void TaninmayanFormat_OrijinalDegeriBozmaz()
        {
            // 10 haneye indirgenemeyen bir girdi geldiginde veriyi
            // bozmak yerine oldugu gibi birakiyoruz. Yanlis normalize etmektense
            // dokunmamak daha az zararli.
            const string girdi = "444 1 234";

            var sonuc = PreLeadCreate.TelefonNormalize(girdi);

            Assert.Equal(girdi, sonuc);
        }
    }
}
