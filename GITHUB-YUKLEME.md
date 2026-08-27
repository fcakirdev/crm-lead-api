# GitHub'a Yükleme — Adım Adım

Daha önce GitHub kullanmadıysan bu rehber baştan sona götürür.

---

## 1. Klasör yapısını kur

Şu ana kadar projeler farklı yerlerde duruyor. Tek bir klasörde toplayalım:

```
C:\GitHub\crm-lead-api\
```

Klasörü oluştur, sonra mevcut projeleri şu yapıya kopyala:

```
crm-lead-api/
├── .github/
│   └── workflows/
│       └── build.yml
├── docs/
│   └── architecture.md
├── src/
│   ├── CrmLeadApi/                    ← Web API projesi
│   ├── CrmLeadApi.Plugins/            ← Plugin projesi
│   ├── CrmLeadApi.Webhooks/           ← Azure Function projesi
│   └── LeadScoreControl/              ← PCF kontrolü
├── tests/
│   └── CrmLeadApi.Plugins.Tests/      ← Test projesi
├── solutions/
│   └── LeadManagement/                ← DevOps'tan unpack edilmiş solution
├── .gitignore
├── appsettings.example.json
├── LICENSE
└── README.md
```

**Kopyalarken şunları alma:**
- `bin`, `obj`, `out` klasörleri
- `node_modules` klasörü
- `packages` klasörü
- `.vs` klasörü

Bunlar zaten `.gitignore`'da ama baştan kopyalamamak daha temiz.

**Solution dosyalarını** DevOps'taki `solutions/LeadManagement/` klasöründen indirebilirsin:
Repos → Files → klasöre sağ tık → Download.

---

## 2. Gizli bilgileri temizle — bu adımı atlama

Push etmeden önce mutlaka kontrol et.

**`appsettings.json` dosyalarını sil.** `.gitignore` bunları zaten dışlıyor ama klasörde
durmaları gereksiz risk. `appsettings.example.json` yeterli.

**Plugin imza anahtarını kontrol et.** `PluginKey.snk` dosyası varsa `.gitignore`'da —
kalabilir ama repoya gitmeyecek. Başkasının derleyebilmesi için kendi anahtarını üretmesi
gerekecek, bu normal.

**Klasörü tarayarak son kontrol:**

```cmd
cd C:\GitHub\crm-lead-api
findstr /s /i /m "ClientSecret" *.json *.cs *.config
findstr /s /i /m "SharedAccessKey" *.json *.cs *.config
```

Bir şey bulursa temizle.

---

## 3. Git kur

Kurulu mu kontrol et:

```cmd
git --version
```

Sürüm dönmüyorsa `git-scm.com` adresinden indir, varsayılan ayarlarla kur.

Kimliğini tanımla (bir kez yeterli):

```cmd
git config --global user.name "Furkan Cakir"
git config --global user.email "frkncakiir@gmail.com"
```

---

## 4. GitHub hesabı ve depo

`github.com` → hesabın yoksa **Sign up**.

Sonra sağ üstteki **+** → **New repository**:

| Alan | Değer |
|---|---|
| Repository name | `crm-lead-api` |
| Description | `Dynamics 365 / Dataverse: plugins, unit tests, webhooks, PCF and ALM` |
| Visibility | **Public** |
| Initialize with README | **işaretleme** — bizim README hazır |
| .gitignore | **None** — bizimki hazır |
| License | **None** — bizimki hazır |

**Create repository**.

Açılan sayfada komutlar gösterilecek; bir sonraki adımda kullanacağız.

---

## 5. Yükle

```cmd
cd C:\GitHub\crm-lead-api

git init
git add .
git status
```

`git status` çıktısını **oku**. Yüklenecek dosyaların listesi burada. İçinde
`appsettings.json`, `node_modules` ya da `bin` görüyorsan dur — `.gitignore` doğru yerde
değil demektir.

Temizse devam:

```cmd
git commit -m "Dynamics 365 entegrasyon ve ozellestirme calismasi"
git branch -M main
git remote add origin https://github.com/<kullanici-adin>/crm-lead-api.git
git push -u origin main
```

İlk push'ta GitHub kimlik doğrulaması isteyecek. Tarayıcı açılır, oradan onaylarsın.

---

## 6. Depoyu düzenle

Push bittikten sonra GitHub'da depo sayfasına git.

**Sağdaki About bölümüne** (dişli ikonu) açıklama ve etiket ekle:

```
dynamics-365, dataverse, power-platform, csharp, dotnet,
azure-functions, pcf, xunit, plugin-development
```

Etiketler GitHub aramasında bulunmanı sağlıyor.

**README'yi kontrol et** — tablolar ve kod blokları düzgün görünüyor mu?

---

## 7. CV ve LinkedIn'e ekle

**CV'ye** proje satırının altına repo linkini koy.

**LinkedIn'de** Öne Çıkanlar bölümüne link olarak ekle:

- Başlık: `CRM Lead API — Dynamics 365 entegrasyon çalışması`
- Açıklama: `11 plugin, 24 birim testi, Dataverse webhook + Azure Function, PCF kontrolü ve Azure DevOps ile ALM.`

---

## Sonrası

**Küçük commit'ler yap.** Tek seferde her şeyi atıp bırakmak yerine, yeni bir şey
eklediğinde commit'le. Katkı grafiği ve commit geçmişi, kodun kendisi kadar bakılan bir şey.

**Commit mesajlarını anlamlı yaz.** "update" değil, "PreLeadUpdate icin PreImage
karsilastirmasi eklendi" gibi.

**GitHub Actions'ı izle.** `.github/workflows/build.yml` her push'ta testleri çalıştıracak.
README'ye durum rozeti eklemek istersen:

```markdown
![Build](https://github.com/<kullanici-adin>/crm-lead-api/actions/workflows/build.yml/badge.svg)
```

Yeşil bir rozet, "bu kod gerçekten derleniyor ve testleri geçiyor" demenin en kısa yolu.
