# Basic Builder 3.0 | Opus için Unity doğrulaması

Önce lisanslı Unity 6000.3.11f1 ile doğrudan duvar düzenlemeyi doğrula. Kullanıcı binayı önceden seçmeden duvara basıp aynı hareketle sürükleyebilmeli. Geometri fare bırakılmadan güncellenmeli. Bu davranış ve aşağıdaki kabul ölçütleri doğrulanırsa ayrı bir 3.0 alfa dalında uygulamaya geç.

## Kurulum

1. Mevcut çalışma dizinini, `main` dalını ve kullanıcının sahnelerini koru. Boş bir deneme dizininde şu komutu çalıştır.

   ```sh
   git clone --depth 1 --branch bb3-prototype https://github.com/klardac/BasicBuilder.git BB3-lab
   ```

2. `BB3-lab` dalının temel projesi 2.43.0, kaynak commit `7fb8c77`. Kökteki `BB3-Unity.zip` arşivinin SHA-256 özeti `361a8810bc6e8f53fc10c22625157b275354502e9f34ac0a56f06462378a4ff1`. ZIP'i klonun dışında yeni bir klasöre çıkar. Bu talimat ZIP içindeki ilk Opus.md metnini günceller.
3. Unity Hub'dan önce çıkardığın `BasicBuilder3` projesini aç. Ardından karşılaştırma için ayrı `BB3-lab` klonunda değişiklik yapmadan 2.43.0 referansını ölç. Sonra yalnız bu deneme klonuna `BasicBuilder3.unitypackage` dosyasını bir kez aktar ve aynı doğrulamaları tekrarla. Paket ile aynı kaynakları iki defa ekleme.

## Ölçüm

- Her iki prototip kurulumunda Console derleme durumunu kontrol et. **Window → General → Test Runner → EditMode** içinde `BB3Prototype.Tests` grubundaki dokuz testi çalıştır ve XML sonuçlarını sakla. Entegrasyon kopyasında mevcut BasicBuilder testlerini de çalıştır.
- **Tools → Basic Builder 3 Lab → Create two-room sample** ile boş bir sahnede örneği oluştur. Pencereli Scene View'da W aracı açıkken bina seçili olmadan dört dış duvarın ve bölmenin her birini ayrı ayrı sürükle. Hem 10 cm adımı hem Ctrl veya Cmd ile serbest hareketi dene. İlk anlamlı harekette duvar ve ilişkili açıklıklar güncellenmeli. Bina seçimi, ikinci tıklama veya mod geçişi gerekmemeli.
- Esc ile iptali, yalnız tıklamanın Undo oluşturmamasını, uzun bir sürüklemenin tek Undo ve tek Redo ile geri alınıp yinelenmesini, döndürülmüş ve farklı eksenlerde farklı ölçeklenmiş binayı, açıklıktan ve önünde başka nesne varken seçimi doğrula. Kaydet, kapat, yeniden aç. Tek GameObject ve tek MeshRenderer korunmalı. Sürüklerken aynı geçici mesh kullanılmalı. Tekrar açıldığında mesh plandan yeniden oluşmalı.
- **Tools → Basic Builder 3 Lab → Measure drag latency** ile ölçümü başlat. Aynı komutla bitir ve Console raporunu sakla. İlk hareketi ayrı ölç. Isınmadan sonra en az 30 sürükleme yap. Değişen MouseDrag olayından mesh güncellemesine ve bekleyen ilk değişiklikten Scene GUI Repaint çağrısına kadar medyan, P95, maksimum, örnek sayısı ve tamamlanmayan örnekleri ayrı yaz. Bunlar CPU süreleridir. Ekrana sunum süresi için ayrıca eş koşullarda görüntü kaydı kullan.
- 2.43.0 ve prototipi aynı kamera, çözünürlük, render ayarları ve benzer iki odalı geometriyle karşılaştır. 2.43.0'da prototip ölçüm menüsü yoktur. Karşılaştırılabilir olayları Profiler veya geçici ölçüm koduyla kaydet. Karşılaştırılamayan değerleri açıkça işaretle. EditMode ve tarayıcı testleri gerçek Scene View etkileşimini kanıtlamaz.

## Karar

İki kurulumda 9/9 prototip testi, entegrasyonda yeni regresyon olmaması, 5/5 duvarda ilk basışla düzenleme, kayıt ve Undo bütünlüğü, sıcak mesh güncellemesinde P95 değerinin 16,7 ms altında kalması ve 2.43.0'a göre görünür tepkide gerileme olmaması gerekiyor. Sonuçları kısa bir tablo, test kanıtları ve geçti, kaldı veya doğrulanamadı kararıyla raporla. Eksik ölçümü geçti sayma. Hata varsa deneme kopyasında düzeltip yeniden ölç.

Koşullar sağlanırsa temiz 2.43.0 tabanından ayrı bir alfa dalı aç. Kalıcı bina verisi, kararlı duvar ve açıklık kimlikleri, veriden üretilen geçici geometri, doğrudan yüz seçimi ve bırakınca tek Undo yaklaşımını genelleştir. Örneğin sabit beş duvar sınırını kaldır. Büyük sahnelerde uzamsal indeks kullan. Harici referansları ve 2.x uyumluluğunu koruyacak yedekli, kullanıcı tarafından başlatılan geçişi tasarla. Mevcut sahneleri otomatik dönüştürme. Tek ev sonucundan 3.000 ev FPS tahmini çıkarma.
