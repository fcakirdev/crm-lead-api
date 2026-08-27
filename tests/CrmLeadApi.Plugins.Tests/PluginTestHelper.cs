using FakeXrmEasy;
using Microsoft.Xrm.Sdk;

namespace CrmLeadApi.Plugins.Tests
{
    /// <summary>
    /// Her testte tekrar eden context kurulumunu tek yerde toplar.
    ///
    /// Gercek pipeline'da platformun doldurdugu degerleri (MessageName, Stage,
    /// Depth, InputParameters) burada elle kuruyoruz. Plugin bunlarin nereden
    /// geldigini bilmez; IServiceProvider uzerinden okur. Testin calisma
    /// mantigi da tam olarak bu: platformun yerine biz geciyoruz.
    /// </summary>
    public static class PluginTestHelper
    {
        public const int PreValidation = 10;
        public const int PreOperation = 20;
        public const int PostOperation = 40;

        public const int Synchronous = 0;
        public const int Asynchronous = 1;

        /// <summary>
        /// Target'i Entity olan mesajlar icin (Create, Update).
        /// </summary>
        public static XrmFakedPluginExecutionContext Olustur(
            XrmFakedContext ctx,
            string message,
            Entity target,
            int stage = PreOperation,
            int mode = Synchronous,
            int depth = 1)
        {
            var pluginContext = ctx.GetDefaultPluginContext();

            pluginContext.MessageName = message;
            pluginContext.PrimaryEntityName = target.LogicalName;
            pluginContext.Stage = stage;
            pluginContext.Mode = mode;
            pluginContext.Depth = depth;
            pluginContext.InputParameters = new ParameterCollection
            {
                { "Target", target }
            };

            return pluginContext;
        }

        /// <summary>
        /// Target'i EntityReference olan mesajlar icin (Delete, Assign, SetState).
        /// </summary>
        public static XrmFakedPluginExecutionContext OlusturRef(
            XrmFakedContext ctx,
            string message,
            EntityReference target,
            int stage = PreValidation,
            int mode = Synchronous,
            int depth = 1)
        {
            var pluginContext = ctx.GetDefaultPluginContext();

            pluginContext.MessageName = message;
            pluginContext.PrimaryEntityName = target.LogicalName;
            pluginContext.Stage = stage;
            pluginContext.Mode = mode;
            pluginContext.Depth = depth;
            pluginContext.InputParameters = new ParameterCollection
            {
                { "Target", target }
            };

            return pluginContext;
        }

        /// <summary>
        /// Update pluginlerinde kaydin onceki halini temsil eden PreImage ekler.
        /// </summary>
        public static XrmFakedPluginExecutionContext PreImageEkle(
            this XrmFakedPluginExecutionContext pluginContext,
            Entity preImage,
            string ad = "PreImage")
        {
            if (pluginContext.PreEntityImages == null)
                pluginContext.PreEntityImages = new EntityImageCollection();

            pluginContext.PreEntityImages.Add(ad, preImage);
            return pluginContext;
        }

        public static XrmFakedPluginExecutionContext PostImageEkle(
            this XrmFakedPluginExecutionContext pluginContext,
            Entity postImage,
            string ad = "PostImage")
        {
            if (pluginContext.PostEntityImages == null)
                pluginContext.PostEntityImages = new EntityImageCollection();

            pluginContext.PostEntityImages.Add(ad, postImage);
            return pluginContext;
        }
    }
}
