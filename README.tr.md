<p align="center">
  <img src="icon.png" width="112" alt="DiskPilot simgesi">
</p>

<h1 align="center">DiskPilot: Windows ve Linux için taşınabilir disk temizleme ve disk alanı analiz aracı</h1>

<p align="center">
  C sürücünüzde neyin yer kapladığını görün, gereksiz dosyaları temizleyin, yinelenen dosyaları bulun<br>
  ve büyük önbellekleri başka bir sürücüye taşıyın. Windows 10 ve 11 ile Linux'ta kurulum gerektirmeden çalışır.
</p>

<p align="center">
  <a href="README.md">English</a> · <a href="README.fa.md">فارسی</a> · <a href="README.es.md">Español</a> · <b>Türkçe</b>
</p>

---

## İndirin ve çalıştırın, kurulum gerekmez

DiskPilot, 1 MB'tan küçük tek bir `.exe` dosyasıdır.

1. `DiskPilot.exe` dosyasını [Releases sayfasından](https://github.com/rezakm/diskpilot/releases) indirin.
2. Dosyaya çift tıklayın.

Dosyayı istediğiniz klasörde veya bir USB bellekte tutabilirsiniz. Kaldırmak için dosyayı silin ([Bilgisayarınızda neleri saklar](#bilgisayarınızda-neleri-saklar) bölümüne bakın).

**Windows gereksinimleri:** 64 bit Windows 11 ya da 64 bit Windows 10 sürüm 1903 veya üzeri. DiskPilot'un ihtiyaç duyduğu tek şey olan .NET Framework 4.8 bu sürümlerde hazır gelir.

> **Windows SmartScreen:** dosya henüz dijital olarak imzalanmadığı için Windows ilk açılışta "Windows kişisel bilgisayarınızı korudu" uyarısını gösterebilir. Dosyayı yalnızca bu depodan indirin. Ardından **Ek bilgi → Yine de çalıştır** seçeneğini kullanın veya programı kaynak koddan kendiniz derleyin.

Normal bir kurulum isterseniz `DiskPilot-Setup.exe` dosyasını kullanın. Programı yönetici izni gerektirmeden geçerli kullanıcı için kurar, Başlat menüsü ve masaüstü kısayollarıyla birlikte bir kaldırma programı ekler.

## Linux (Ubuntu ve diğer masaüstleri), beta

> Linux sürümü yenidir ve hâlâ beta aşamasındadır. Ubuntu 24.04 üzerinde denendi, ancak henüz pek çok masaüstünde denenmedi. *Pre-release* olarak işaretlenmiş sürümü seçin ve lütfen [sorunları bildirin](https://github.com/rezakm/diskpilot/issues).

Linux sürümü aynı sayfalara ve dillere sahiptir; Ubuntu Desktop ile GNOME, KDE veya başka bir masaüstü kullanan diğer 64 bit Intel/AMD dağıtımları için hazırlanmıştır. .NET programın içindedir, başka bir şey kurmanız gerekmez.

- **Taşınabilir:** `DiskPilot-x86_64.AppImage` dosyasını [Releases sayfasından](https://github.com/rezakm/diskpilot/releases) indirin, çalışmasına izin verin ve başlatın:

  ```bash
  chmod +x DiskPilot-x86_64.AppImage
  ./DiskPilot-x86_64.AppImage
  ```

- **Ubuntu, Debian, Mint:** `.deb` dosyasını `sudo apt install ./diskpilot_*_amd64.deb` ile kurun.

Linux'ta farklı olanlar:

- Temizlik; APT veya DNF paketlerini, systemd günlüklerini, eski günlükleri, Snap sürümlerini, Flatpak önbelleklerini ve çöp kutusunu tanır.
- DiskPilot normal kullanıcı olarak çalışır. Sistem dosyaları için parolanızı sistemin kendisi sorar.
- Açık olan programların önbelleğine dokunulmaz.
- Taşınan klasörün yerinde bir sembolik bağlantı kalır; hedef sürücü ext4 veya Btrfs gibi bir Linux dosya sistemi kullanmalıdır.
- Arama dizinini yeniden oluşturmak gibi yalnızca Windows'a özgü araçlar bulunmaz.

## Özellikler

| Sayfa | Neler yapabilirsiniz |
|---|---|
| **Pano** | Sürücüleri, belleği ve işlemciyi tek bakışta görün; disk sağlığını izleyin: sıcaklık, çalışma saati ve kalan SSD ömrü |
| **Alan analizi** | Bütün bir sürücüyü hızlıca tarayın, en büyük klasör ve dosyalara göz atın, bunları ağaç haritasında görün ve son zamanlarda nelerin büyüdüğünü bulun |
| **Temizlik** | Geçici dosyaları, Windows Update kalıntılarını, kilitlenme dökümlerini ve tarayıcı, uygulama ve geliştirici aracı önbelleklerini silin. Her öğe *Güvenli* veya *Dikkat* olarak işaretlidir |
| **Yinelenen dosyalar** | İçeriği birebir aynı olan dosyaları bulun ve fazla kopyaları Geri Dönüşüm Kutusu'na gönderin |
| **Proje temizliği** | Bir süredir dokunmadığınız projelerde yeniden oluşturulabilen klasörleri (`node_modules`, `.venv`, `bin`/`obj`, `target`, `build`…) bulun; Docker kullanımını görün ve WSL/Docker sanal disklerini sıkıştırın |
| **Başka sürücüye taşı** | Önbellekleri ve SDK'ları (npm, pip, uv, Gradle, NuGet, Android SDK, LM Studio modelleri…) başka bir sürücüye taşıyın. Eski yolda bir bağlantı (junction) kalır, böylece programlar çalışmaya devam eder; her şeyi geri de taşıyabilirsiniz |
| **Performans** | Başlangıç programlarını açıp kapatın, bellek boşaltın, güç planını değiştirin ve Windows bakım araçlarını çalıştırın |
| **Yüklü programlar** | Programları diskteki gerçek boyutlarına göre görün ve kendi kaldırma programlarını başlatın |
| **Ayarlar ve günlük** | Koyu veya açık temayı seçin, otomatik temizliği zamanlayın, temizlenen dosyaları Geri Dönüşüm Kutusu'na gönderin ve uygulamanın yaptıklarını günlükten inceleyin |

İsteğe bağlı sistem tepsisi simgesi; sürücüde yer azaldığında, boş alan aniden düştüğünde veya gereksiz dosyalar biriktiğinde sizi uyarabilir.

**Diller:** Türkçe, İngilizce, Farsça ve İspanyolca hazır gelir. Uygulamayı yeniden derlemeden [başka bir dil ekleyebilirsiniz](#dil-ekleme).

## Güvenlik

- Siz seçip temizliği başlatmadan hiçbir şey silinmez. Otomatik temizlik varsayılan olarak kapalıdır ve yalnızca *Güvenli* öğelere dokunur.
- Temizlik, bağlantıları (junction) ve sembolik bağlantıları hiçbir zaman izlemez; kullanımdaki dosyaları atlar.
- **Temizlenen dosyalar varsayılan olarak kalıcı silinir.** Bunları Geri Dönüşüm Kutusu'na göndermek için ayarlardan *Geri alınabilir silme* seçeneğini açın.
- Bir program kullanırken klasör taşınmaz. Kopyalama başarısız olursa özgün klasör yerine geri konur.
- Başlangıç programlarını kapatmak, Görev Yöneticisi ile aynı yöntemi kullanır. Hiçbir şey silinmez.
- DiskPilot yönetici izni olmadan açılır. Windows geçici dosyaları ve TRIM gibi birkaç öğe bu izni gerektirir; bunlar için **Yönetici olarak çalıştır** düğmesini kullanın.

Bazı bakım araçları Windows'un kendisini değiştirir; örneğin hazırda bekletmeyi kapatır veya geri yükleme noktalarının alanını sınırlar. Çalıştırmadan önce açıklamayı okuyun ve önemli dosyalarınızı yedekleyin.

## Gizlilik

DiskPilot'ta reklam, hesap ve telemetri yoktur. Uygulama yalnızca **Yeni sürümü denetle** düğmesine bastığınızda internete bağlanır ve GitHub'dan son sürüm numarasını sorar.

## Bilgisayarınızda neleri saklar

- Ayarlar: `HKEY_CURRENT_USER\Software\DiskPilot`
- Tarama geçmişi ve günlükler: `%LOCALAPPDATA%\DiskPilot`

Otomatik temizliği veya Windows ile başlatmayı açtıysanız, uygulamayı silmeden önce bunları kapatın.

## Sık sorulan sorular

### C sürücümde neyin yer kapladığını nasıl görürüm?

**Alan analizi** sayfasını açın, sürücüyü seçin ve **Taramayı başlat** düğmesine basın. DiskPilot en büyük klasör ve dosyaları listeler ve ağaç haritasında gösterir. İkinci taramadan sonra hangi klasörlerin büyüdüğünü de görebilirsiniz.

### Windows'ta disk alanını nasıl boşaltırım?

**Temizlik** sayfasındaki *Güvenli* öğelerle başlayın, ardından **Yinelenen dosyalar** ve **Yüklü programlar** sayfalarına bakın. Yazılım geliştiriyorsanız en çok alanı genellikle **Proje temizliği** açar.

### npm, pip, Gradle veya NuGet önbelleğini başka bir sürücüye taşıyabilir miyim?

Evet. **Başka sürücüye taşı** sayfasını açın, hedef sürücüyü seçin ve **Taşı** düğmesine basın. Hedef sürücü NTFS olmalıdır. Eski yol yeni konumu gösterdiği için araçlarınız çalışmaya devam eder.

### WSL veya Docker sanal diskini (VHDX) nasıl küçültürüm?

Bu dosyalar, içlerindeki verileri sildiğinizde küçülmez. DiskPilot'u yönetici olarak çalıştırın, **Proje temizliği** sayfasını açın ve **Sıkıştır** düğmesine basın. İşlem sırasında WSL ve Docker Desktop kapatılır.

## Kaynak koddan derleme

Windows ve [.NET SDK](https://dotnet.microsoft.com/download) 6 veya üzeri gerekir.

```powershell
git clone https://github.com/rezakm/diskpilot.git
cd diskpilot
powershell -ExecutionPolicy Bypass -File .\tools\build.ps1
```

Betik, `dist\DiskPilot.exe` (taşınabilir uygulama) ve `dist\DiskPilot-Setup.exe` (kurulum programı) dosyalarını oluşturur.

| Yol | İçerik |
|---|---|
| `Core/` | Tarama, temizlik, klasör taşıma, yinelenen dosyalar, disk sağlığı, zamanlama ve diğer mantık |
| `Pages/` | WPF sayfaları |
| `setup/` | Geçerli kullanıcı için kurulum programı |
| `tools/` | Derleme, imzalama, simge ve çeviri betikleri |
| `linux/` | Kendi `build.sh` betiği ve testleriyle Linux sürümü (.NET 10 ve Avalonia) |

Linux paketlerini Linux üzerinde .NET SDK 10 ve [appimagetool](https://github.com/AppImage/appimagetool/releases) ile derlemek için:

```bash
cd linux
APPIMAGETOOL=/path/to/appimagetool-x86_64.AppImage ./build.sh
```

## Dil ekleme

1. **Hakkında ve geri bildirim** penceresinde **Başka bir dile çeviri için şablon dosyası oluştur** seçeneğine tıklayın. Uygulamanın yanında `lang\template.txt` oluşturulur.
2. Dosyayı kopyalayın ve kopyaya dil kodunu ad olarak verin, örneğin `de.txt`.
3. `@name` ve `@rtl` değerlerini ayarlayın, `<` ile başlayan satırları çevirin.
4. DiskPilot'u yeniden başlatın. Çevirmediğiniz metinler İngilizce gösterilir.

Bir çeviriyi uygulamanın içine eklemek için dosyayı `fa.txt` ile aynı satır sırasında `tools/strings/` klasörüne koyun, `tools/make-strings.ps1` betiğini çalıştırın ve dili `Core/Loc.cs` içinde kaydedin.

## Katkıda bulunma

Hata bildirimlerinizi, fikirlerinizi ve çevirilerinizi [Issues](https://github.com/rezakm/diskpilot/issues) sayfasında bekliyoruz. Katkılar aşağıdaki lisansla kabul edilir.

## Lisans

Copyright (c) 2026 Reza Kane

DiskPilot, [GNU General Public License v3.0](LICENSE) ile sunulan özgür ve açık kaynaklı bir yazılımdır. Yazılımı kullanabilir, inceleyebilir, değiştirebilir ve paylaşabilirsiniz. DiskPilot'u veya değiştirilmiş bir sürümünü dağıtırsanız telif hakkı ve lisans bildirimlerini korumalı, kaynak kodunu sağlamalı ve aynı lisansı kullanmalısınız.

Yazılım hiçbir garanti olmadan sunulur.
