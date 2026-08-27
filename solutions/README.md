# Dataverse Solution

Bu klasore Azure DevOps pipeline'inin unpack ettigi solution dosyalari gelecek.

## Nasil indirilir

Azure DevOps -> Repos -> Files -> `solutions/LeadManagement/` klasorune sag tik -> Download

Ya da repoyu klonlayip klasoru buraya kopyala.

## Beklenen yapi

```
solutions/LeadManagement/
  Entities/Lead/
    Entity.xml
    FormXml/
    SavedQueries/
  PluginAssemblies/
  SdkMessageProcessingSteps/
  ServiceEndpoints/
  Other/
    Solution.xml
    Customizations.xml
```

## Neden unpack edilmis hali tutuluyor

Dataverse'te yapilan her ozellestirme veritabanina kayit olarak yaziliyor - dosya olmadigi
icin Git takip edemiyor. `pac solution unpack` bu paketi XML dosyalarina aciyor ve her
bilesen ayri ayri surum kontrolune giriyor.

Boylece `git diff` ile bir plugin step'ine eklenen filtering attribute gorulebiliyor.

Paketlenmis `.zip` dosyalari `.gitignore`'da - kaynak olarak acilmis hali tutuluyor.
