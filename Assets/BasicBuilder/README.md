# Basic Builder (0.3.0 — önizleme)

Unity 6 için editör aracı: duvar, zemin, kapı, pencere, kolon, sütun, korkuluk ve merdiveni temiz quad
mesh'lerden ve texel density'si doğru UV'lerle üretir. Basic Cutter kurulu olmadan da çalışır.

## Duvar ve zemin (Faz 2)

- **Çizim:** `Tools > Basic Builder > Draw Walls` / `Draw Floor`. Seçili binanın aktif katına tıklayarak
  köşe koyarsınız. İlk köşeye tıklamak ya da Enter çizimi bitirir; Backspace son köşeyi siler, Esc iptal eder.
  Köşeler ızgaraya oturur; Shift basılıyken 45°'lik adımlarla, Ctrl basılıyken serbestçe yerleşir.
  Duvarlar oda gibi kapanırsa altına isteğe bağlı olarak döşeme de eklenir.
- **Düzenleme (Scene view):**
  - Köşeyi sürükleyerek taşıyın; kenarın ortasındaki noktayı sürükleyerek tüm kenarı kaydırın.
  - Shift + kenar ortasına tıklamak yeni köşe ekler. Delete seçili köşeyi siler.
  - Bir köşeye tıklayıp mavi tutamacı çekerek köşeyi yuvarlatın. Yarıçap genişliğin yarısı olunca yarım
    daire oluşur; segment sayısı 1 ise köşe pah kırılır.
  - Yeşil ok duvar yüksekliğini değiştirir.
  - Her işlem Ctrl+Z ile geri alınır.
- **Duvar ayarları:**
  - Kalınlık ve hizalama: çizilen çizgi duvarın ortasında, önünde ya da arkasında olabilir.
  - Yükseklik varsayılan olarak kattan gelir: bir üst katın döşemesinin altına kadar uzanır.
  - Malzemeler: ön, arka, üst/uçlar ve açıklık iç yüzleri için ayrı ayrı.
  - Mesh Collider otomatik eklenir.
  - "Reverse Direction" duvarın ön ve arka yüzünü değiştirir. "Add Floor Under Loop", kapalı duvarın dış
    yüzüne kadar uzanan bir döşeme ekler.
- **Döşeme:** kalınlık varsayılan olarak katın döşeme kalınlığıdır; üst, alt ve kenar malzemeleri ayrı ayrı verilir.
- **Bake:** `Tools > Basic Builder > Bake Selection` / `Bake Building` ya da inspector'daki Bake düğmesi.
  Mesh olduğu gibi kalır, Basic Builder ayarları silinir. Pencere ve kapı modelleri yerinde kalır. Bake'in
  hemen ardından Ctrl+Z ayarları geri getirir.

## Açıklıklar (Faz 3)

- `Tools > Basic Builder > Place Openings`: duvara tıklayarak pencere, kapı ya da niş eklenir. Şekil
  dikdörtgen, kemer ya da daire olabilir. İsteğe bağlı olarak bir prefab da seçilebilir; delik prefab'ın
  modeline göre boyutlanır.
  Basic Cutter için hazırlanmış prefab'larda Mesh Cutter kapatılır, böylece duvar iki kez kesilmez.
- Açıklık duvarın alt objesidir. Taşındıkça duvarın üzerinde kalır: kalınlığın ortasına oturur, dışa bakar,
  kapı her zaman duvarın tabanında durur.
- Delikler duvarın quad ızgarasına örülür: dikdörtgen açıklıkların etrafı tamamen quad'dır, kemer ve dairenin
  etrafında bir quad halkası oluşur. İç yüzlerin UV'si ön yüzden kenarı dönerek devam eder. Kemerin iç yüzü
  tek bir şerit halinde kesintisiz döner.
- Çoklu seçimde hizalama yapılabilir: alt, orta ya da üst kenarlar hizalanır, ortak denizlik yüksekliği
  verilir, açıklıklar eşit aralıklarla dağıtılır ya da sabit bir boşlukla dizilir.
- Sınırlamalar:
  - Bir açıklık keskin bir duvar köşesinin üzerinden geçemez; yuvarlatılmış köşede açıklık olabilir.
  - Üst üste binen iki açıklıktan ikincisi yok sayılır. Her iki durumda da inspector'da uyarı çıkar.

## Kat sistemi ve çekirdek (Faz 0–1)

- **Kat sistemi:** `Tools > Basic Builder > Create Building` (ya da Hierarchy'de sağ tık > Basic Builder > Building).
  Building inspector'ında katlar listelenir: yükseklik, döşeme kalınlığı, aktif kat, `Add Level Above` /
  `Add Basement` / `Remove Active Level`. Katlar otomatik üst üste dizilir; bir katın yüksekliğini değiştirince
  üstündeki katlar, üzerlerindeki her şeyle birlikte kayar. Scene view'da yalnızca aktif kat ya da aktif kat ve
  altı gösterilebilir (oyunu etkilemez). Seçili binanın aktif katının ızgarası Scene view'da çizilir.
  `Move Selection To Active Level`, seçili objeleri kattaki yüksekliklerini koruyarak aktif kata taşır.
- **Mesh ve UV çekirdeği:** düzenli quad'lar, metrik UV'ler, malzeme başına doku ölçeği, kenarlardan ve
  yuvarlatılmış köşelerden kesintisiz geçen UV'ler, isteğe bağlı lightmap UV'leri.
- **Texel Density Checker:** `Tools > Basic Builder > Texel Density Checker`. Bina mesh'lerini ve seçili objeleri
  dama tahtası deseniyle gösterir: her kare dokunun 64 pikseli, her doku karosu ayrı renk tonundadır. Karonun ilk
  satırı kırmızı, ilk sütunu yeşildir. Seçili objenin ölçülen texel density'si sol üstte yazar.
- **UV test sahnesi:** `Tools > Basic Builder > Create UV Test Scene`. Üzerinde "F" harfi olan plank ve fayans test
  dokularıyla iki katlı bir sahne kurar. İçinde düzenlenebilir duvarlar, döşemeler ve dört tür açıklık bulunur.
  Kolon ve sütun şimdilik düz mesh; Faz 4'te düzenlenebilir parçaya dönüşecek.

## Texel density ve doku ölçeği

`Project Settings > Basic Builder`:

- **Texel Density (px/m):** varsayılan 512. Bir doku karosunun dünyada kapladığı alan şöyle hesaplanır:
  doku çözünürlüğü / texel density. Örneğin 1024 px'lik bir doku 2 m'yi kaplar.
- **Material Rules:** malzeme başına ayar. *Texel Density* modunda isteğe bağlı olarak o malzemeye özel bir
  density verilebilir. *Real World Size* modunda doku, belirtilen gerçek ölçüyü (ör. 2 × 2 m tuğla) kaplar.
  Dönüş değeri dokuyu çevirir, örneğin plank'leri dikey yapmak için 90 girin. Offset dokuyu kaydırır.

UV kuralları:

- Duvarlarda U duvar boyunca, V profil boyunca ilerler. V aşağıdan yukarı ön yüzden başlar, üst yüzden
  geçerek arka yüze devam eder. Böylece plank'ler kenarı kesintisiz döner.
- U, her yüzün kendi uzunluğuyla ölçülür. Bu yüzden keskin ve yuvarlatılmış köşelerde doku kopmaz ve hiçbir
  yüzde sünmez.
- Duvar uçlarındaki kapaklar ön yüzden açılır; doku köşeden kapağa devam eder.
- Döşeme üstleri X/Z düzleminde planar eşlenir. Böylece komşu döşemeler aynı hizada birleşir.
- Hiçbir yüzde doku aynalanmaz.

## Kurulum

```
https://github.com/klardac/BasicBuilder.git?path=/Assets/BasicBuilder
```

Unity 6 gerektirir (6000.3 ile test edildi).
