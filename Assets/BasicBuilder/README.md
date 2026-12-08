# Basic Builder 1.0.0

Unity 6 için editör aracı: duvar, zemin, kapı, pencere, niş, kolon, sütun, merdiven ve korkuluğu temiz quad
mesh'lerden ve texel density'si doğru UV'lerle üretir. Her şey katlara ayrılmış binalarda düzenlenir, her işlem
Ctrl+Z ile geri alınır ve Bake ile kalıcı hale gelir (bake geri alınamaz). Basic Cutter kurulu olmadan da çalışır.

## Hızlı başlangıç

1. `Tools > Basic Builder > Create Building` ile bina oluşturun. Building inspector'ında katları ayarlayın.
2. `Draw Walls` ile duvarları çizin; oda kapanınca altına döşeme eklenir.
3. `Place Openings` ile duvarlara kapı ve pencere koyun.
4. `Place Columns`, `GameObject > Basic Builder > Stairs` ve `Draw Railing` ile kolon, merdiven ve korkuluk ekleyin.
5. Malzemeleri verin; doku ölçeğini `Project Settings > Basic Builder` içinden ayarlayın.
6. Bitince `Tools > Basic Builder > Bake...` ile bake edin.

Örnek için `Tools > Basic Builder > Create UV Test Scene`.

## Kat sistemi ve araçlar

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
  dokularıyla iki katlı bir sahne kurar. İçinde her parça türünden düzenlenebilir örnekler bulunur: duvarlar,
  döşemeler, dört tür açıklık, üç kolon, U ve L merdiven ve korkuluklar.

## Duvar ve zemin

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
- **Döşemeye korkuluk:** döşeme inspector'ındaki "Add Railing Along The Edge" düğmesi, döşemenin kenarından
  5 cm içeride kapalı bir korkuluk ekler (balkon, galeri).

## Açıklıklar (kapı, pencere, niş)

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

## Kolon ve sütun

- **Oluşturma:** `GameObject > Basic Builder > Column (Square)` ya da `Column (Round, Classical)`. Art arda
  yerleştirmek için `Tools > Basic Builder > Place Columns` kullanılır: aktif katın zeminine tıkladıkça kolon
  eklenir. Kolonlar ızgaraya oturur; Ctrl basılıyken serbestçe yerleşir. Araç açılırken seçili olan kolon
  şablon olarak kullanılır ve tüm ayarları ile halkaları kopyalanır.
- **Kesit:**
  - Dikdörtgen (kolon): genişlik, derinlik ve köşe yarıçapı. Yarıçap genişliğin yarısı olunca uçlar yuvarlanır.
  - Yuvarlak (sütun): çap ve çevredeki segment sayısı.
  - Çokgen: sekizgen gibi düzgün çokgenler.
- **Halkalar (profil):** kaide ve başlık, profil halkalarından oluşur.
  - Scene view'da turuncu halkaları sürükleyin: yukarı/aşağı yüksekliği, içeri/dışarı taşmayı değiştirir.
  - İki halka arasındaki noktaya Shift + tıklamak yeni halka ekler. Delete seçili halkayı siler.
  - Seçili halkanın yüksekliği, taşması, yuvarlatma yarıçapı ve segment sayısı inspector'da da düzenlenir.
    Yan yana iki halka, aralarındaki mesafenin yarısı kadar yuvarlatılırsa yarım yuvarlak bir silme (torus) oluşur.
  - Her işlem Ctrl+Z ile geri alınır.
- **Modüler esneme (9-slice):**
  - Alta bağlı (Bottom) halkalar kaideyi oluşturur ve tabandan yüksekliklerini korur.
  - Üste bağlı (Top) halkalar başlığı oluşturur ve tepeye olan mesafelerini korur.
  - Kolon uzayıp kısaldıkça yalnızca gövde esner. Kesit büyüyüp küçüldüğünde silmelerin derinliği aynı kalır,
    çünkü halka taşmaları ölçekle değil gerçek ofsetle uygulanır.
  - Kolon kaide ve başlıktan kısaysa ikisi orantılı olarak sıkıştırılır ve inspector'da uyarı çıkar.
- **Gövde:**
  - Taper, gövdeyi yukarı doğru inceltir; başlık da incelen gövdeyi takip eder.
  - Entasis, gövdeye hafif bir şişkinlik verir. Bunun için Bands değerinin 1'den büyük olması gerekir.
- **Hazır profiller:** Plain, Pillar (pahlı kaide ve başlık bloğu) ve Classical (plinth, torus, apophyge,
  astragal, echinus, abacus). Profiller kolonun genişliğine göre ölçeklenir.
- **Yükseklik:** varsayılan olarak kattan gelir, bir üst katın döşemesinin altına kadar uzanır. Yeşil ok
  yüksekliği, yan oklar genişliği ve derinliği değiştirir.
- **UV:**
  - U çevre boyunca döner. Dikiş köşededir; yuvarlak sütunlarda arkada (+Z) durur.
  - V profil boyunca yukarı çıkar, böylece doku silmelerin üzerinden kesintisiz geçer.
  - Keskin köşelerin iki yanındaki yüzler gerçek ölçüsünü korur.
- **Malzemeler:** gövde, kaide/başlık ve üst/alt yüzler için ayrı ayrı.
- Mesh Collider otomatik eklenir. Bake, duvar ve zeminde olduğu gibi çalışır.

## Merdiven

- **Oluşturma:** `GameObject > Basic Builder > Stairs (Straight)`, `Stairs (L)` ya da `Stairs (U)`. Merdivenin
  orijini ilk basamağın ön kenarının ortasıdır ve merdiven +Z yönünde çıkar.
- **Modüller:** merdiven, sırayla dizilen kol (Flight) ve sahanlık (Landing) modüllerinden oluşur. Böylece düz,
  L, U ya da daha uzun dizilimler kurulur.
  - Sahanlık düz devam edebilir, sola ya da sağa 90° dönebilir veya U dönüşü yapabilir.
  - Inspector'daki "+ Flight" ve "+ Landing" düğmeleri modül ekler; ▲ ▼ sırayı değiştirir, ✕ siler.
    Merdivende en az bir kol kalır.
- **Yükseklik ve basamaklar:**
  - Toplam yükseklik varsayılan olarak kattan gelir: bir sonraki katın döşeme üstüne kadar uzanır.
  - Auto Steps açıkken basamak sayısı, toplam yükseklik ve tercih edilen rıht yüksekliğinden hesaplanır
    (3 m için 17 basamak). Kollar bu basamakları "Share" oranlarına göre paylaşır.
  - Tüm rıhtlar eşit yüksekliktedir. Rıht 21 cm'den yüksekse ya da 2 rıht + 1 basamak 60–66 cm aralığının
    dışında kalıyorsa inspector'da uyarı çıkar.
- **Stil:** Solid merdiven tabana kadar doludur. Slab merdivenin altında, eğime dik ölçülen eşit kalınlıkta bir
  plak bulunur. Nosing, basamağın alttaki rıhtın üzerine taşmasıdır.
- **Scene view:** yeşil ok toplam yüksekliği, küp genişliği değiştirir. Kolun sonundaki nokta basamak
  derinliğini, düz sahanlığın sonundaki nokta sahanlık derinliğini ayarlar.
- **UV:**
  - V profili takip eder: doku rıhttan yukarı çıkar, nosing'in üzerinden dönüp basamak boyunca dikişsiz ilerler.
  - U merdivenin genişliği boyunca uzanır.
  - Yan yüzler ilk rıhttan açılarak devam eder.
- **Malzemeler:** basamak/rıht, yanlar ve alt yüz için ayrı ayrı.
- **Collider:** Mesh basamakları birebir izler. Ramp, kolların üzerinde düz bir eğim oluşturur; karakter
  kontrolcüsü için daha uygundur. Bake, ramp collider'ı da korur.
- **Korkuluk:** inspector'daki "Add Railing: Left / Right / Both" düğmeleri merdivenin kenarını izleyen
  korkuluk ekler (bkz. Korkuluk).

## Korkuluk

- **Oluşturma:**
  - `Tools > Basic Builder > Draw Railing`: aktif katta köşelere tıklayarak çizilir (duvar çizimiyle aynı
    kısayollar). İlk köşeye tıklamak kapalı korkuluk yapar.
  - `GameObject > Basic Builder > Railing` 3 m'lik düz bir korkuluk ekler.
  - Merdiven inspector'ındaki "Add Railing" düğmeleri ve döşeme inspector'ındaki "Add Railing Along The Edge".
- **Düzenleme:** köşeler duvardaki gibi sürüklenir, eklenir, silinir ve yuvarlatılır. Yeşil ok yüksekliği
  değiştirir. Yuvarlatılmış köşelerde küpeşte ve barlar yayı izler; dikmeler yalnızca keskin köşelerde ve
  aralarda durur.
- **Merdiveni izleme:** Follow Stairs dolu olan korkuluk çizgisini merdivenden alır. Merdiven değişince
  (genişlik, basamak, modül) korkuluk da güncellenir.
  - Kollarda küpeşte nosing hattını izler, yani yükseklik her basamağın ucundan ölçülür.
  - Dönen sahanlıklarda dış taraf sahanlığın kenarlarını dolaşır. Sonraki kola bir basamak önce yükselmeye
    başlar, böylece eğim bozulmaz. İç tarafta küpeşte köşeyi çaprazlama keser.
  - Dikmeler ve (alt ray yoksa) balüsterler basamakların üzerine oturur.
- **Parçalar:**
  - Küpeşte: kare ya da yuvarlak. Alt ray isteğe bağlıdır.
  - Dikmeler: her keskin köşede ve en fazla "Max Post Spacing" aralıkla.
  - Dolgu: Balusters (aralık hiçbir yerde "Max Gap" değerini geçmez; varsayılan 11 cm), Panel (cam, ahşap
    ya da sac), Bars (yatay çubuklar) ya da None.
- **Malzemeler:** küpeşte/raylar, dikmeler ve dolgu için ayrı ayrı. Mesh Collider otomatik eklenir.

## Bake

- **Hızlı bake:** `Tools > Basic Builder > Bake Selection` / `Bake Building` ya da inspector'daki Bake düğmesi.
  Mesh olduğu gibi kalır, Basic Builder ayarları silinir. Pencere ve kapı modelleri yerinde kalır.
- **Bake kalıcıdır:** Ctrl+Z bake'i geri almaz. Bake edilen objelerin geri alma geçmişi de silinir, yani bake'ten
  önceki düzenlemelere de dönülemez. Basic Builder'daki diğer her işlem (çizim, tutamaç, inspector, kat,
  hazır ayar) Ctrl+Z ile geri alınır ve mesh'ler anında eski haline döner.
- **Bake penceresi:** `Tools > Basic Builder > Bake...`
  - **Combine:** None, Per Level ya da Per Building. Parçaların mesh'leri birleştirilir; her malzeme bir
    submesh olur ve lightmap UV'leri birleşik mesh için yeniden üretilir. Bina dışındaki parçalar
    birleştirilmez.
  - **Keep Part Colliders:** açıkken her parça kendi collider'ını korur (merdivenlerin ramp'ı dahil). Kapalıyken
    birleşik mesh tek bir collider alır.
  - **Mark Static:** batching, lightmap, occlusion ve reflection probe bayraklarını işaretler.
  - **Save Mesh Assets:** mesh'leri seçilen klasöre `.asset` olarak kaydeder. Prefab yapmak ya da mesh'i başka
    sahnede kullanmak için gereklidir.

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
- Kolon ve merdivenlerde V profil boyunca ilerler: doku silmelerin, nosing'in ve basamakların üzerinden
  kesintisiz geçer. Korkuluk küpeştesi ve barları yol boyunca, dikmeler ve balüsterler yukarı doğru eşlenir.
- Hiçbir yüzde doku aynalanmaz.

## Sınırlamalar

- Bake edilmemiş parçalar mesh'lerini sahnede tutar. Prefab asset'in içinde mesh saklanmaz; prefab sahneye
  konunca yeniden üretilir. Kalıcı bir prefab için Bake penceresinde "Save Mesh Assets" kullanın.
- Bir açıklık keskin bir duvar köşesinin üzerinden geçemez. Üst üste binen iki açıklıktan ikincisi yok sayılır.
- Slab merdivenin yan yüzlerinde her basamakta bir üçgen kalır (eğik plak ile basamak dişi). Solid
  merdivenler tamamen quad'dır.
- Merdiven korkuluğunda alt ray kapalıysa balüsterler basamağa oturur, ama küpeşte ile aralarındaki
  mesafe basamak boyunca değişir.
- Döner (spiral) merdiven henüz yok.

## Kurulum

`Window > Package Manager > + > Install package from git URL...`

```
https://github.com/klardac/BasicBuilder.git?path=/Assets/BasicBuilder
```

Unity 6 gerektirir (6000.3 ile test edildi). Built-in, URP ve HDRP ile çalışır; yalnızca mesh üretir.
