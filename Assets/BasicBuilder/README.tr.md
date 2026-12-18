# Basic Builder 2.43.1

*English: [README.md](README.md)*

Unity 6 için editör aracı: duvar, zemin, kapı, pencere, niş, kolon, sütun, merdiven ve korkuluğu temiz quad
mesh'lerden ve texel density'si doğru UV'lerle üretir. Her şey katlara ayrılmış binalarda düzenlenir. Bake, sonucu
normal Unity objelerine dönüştürür; Ctrl+Z ile geri alınabilir ve işlemden önce bina yedeklenir.
Basic Cutter kurulu olmadan da çalışır.

## Araç çubuğu, kısayollar ve hızlı başlangıç

- **Basic Builder araç çubuğu:** Scene view'da (Overlays menüsü > Basic Builder) bütün araçlar tek yerde:
  - aktif kat seçici (kat ekleme, odalara döşeme ekleme);
  - Walls, Floor, Railing, Openings, Columns, Stairs (düz, L, U, spiral) ve Roof;
  - Styles, Bake ve ? (hızlı başlangıç).
- **Kısayollar** (Edit > Shortcuts > Basic Builder): Alt+Shift+W duvar, F döşeme, R korkuluk, O açıklık, C kolon,
  S stiller.
- **Hızlı başlangıç penceresi** paket ilk kullanıldığında bir kez açılır; `Tools > Basic Builder > Quick Start` ile
  her zaman açılabilir.
- **Sayıyla ölçü:** çizerken bir uzunluk yazıp (ör. `3.5`) Enter'a basınca sonraki köşe farenin yönünde tam o
  uzaklığa konur. Seçili köşenin yanındaki kenar uzunluğu etiketine tıklayınca uzunluk elle girilir.
  `Project Settings > Basic Builder > Lengths In Centimetres` etiketleri santimetre gösterir.
- **Malzemeyi sürükle-bırak:** Project penceresinden bir malzemeyi Scene view'da bir parçanın yüzüne bırakınca
  malzeme o yüzün alanına gider. Örneğin duvarın ön, arka, üst ya da pervaz yüzü, açıklığın sövesi, merdivenin
  yanları. Sürüklerken farenin yanında hangi alanın değişeceği yazar.
- **Sahnede uyarılar:** duvarın eklemediği bir açıklık kırmızı çerçeve ve nedeniyle gösterilir. Seçili parçanın
  uyarıları yanında yazar.
- **Sade inspector'lar:** sık kullanılan ayarlar üstte, diğerleri "Advanced" altında.

## Stiller

- **Pencere/kapı stili (Opening Style)** boyutu, şekli, denizlik yüksekliğini, söveyi, denizliği, malzemeleri ve
  modeli (üretilen kasa ve cam ya da prefab) bir arada saklar. **Duvar stili (Wall Style)** kalınlığı,
  hizalamayı, yüksekliği, malzemeleri ya da dokuyu (Texture: malzemesi otomatik yapılır) ve silmeleri (süpürgelik,
  korniş) saklar. Çizim panelindeki **Material / Texture** alanı stil olmadan çizilen duvar, döşeme ve korkuluğa
  malzeme verir.
- `Tools > Basic Builder > Styles` penceresi projedeki tüm stilleri listeler:
  - **Place:** stille tıklayarak açıklık yerleştirir.
  - **Draw:** stille duvar çizer.
  - **Apply:** seçili açıklık ya da duvarlara stili uygular.
  - **New From Selected:** seçili parçayı yeni bir stil olarak kaydeder.
- Stiller `Assets > Create > Basic Builder` ile de oluşturulur. Place Openings ve Draw Walls panellerinde Style
  alanı bulunur.

## Hızlı başlangıç

1. `Tools > Basic Builder > Create Building` ile bina oluşturun. Building inspector'ında katları ayarlayın.
2. `Draw Walls` ile duvarları çizin; oda kapanınca altına döşeme eklenir.
3. `Place Openings` ile duvarlara kapı ve pencere koyun.
4. `Place Columns`, `GameObject > Basic Builder > Stairs` ve `Draw Railing` ile kolon, merdiven ve korkuluk ekleyin.
5. Malzemeleri verin; doku ölçeğini `Project Settings > Basic Builder` içinden ayarlayın.
6. Bitince `Tools > Basic Builder > Bake...` ile bake edin.

Hazır bir bina görmek için `Tools > Basic Builder > Create Sample Scene`.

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
- **Örnek sahne:** `Tools > Basic Builder > Create Sample Scene`. L planlı, iki katlı, düzenlenebilir hazır bir ev ve
  yanında UV test binasını kurar (kütüphane kurulu değilse önce onu kurar). Test binası iki katlıdır; üzerinde "F"
  harfi olan plank ve fayans test dokularını kullanır. İçinde her parça türünden düzenlenebilir örnekler bulunur: duvarlar,
  döşemeler, dört tür açıklık, üç kolon, U ve L merdiven ve korkuluklar.

- **Bina teması:** bütün binanın malzemelerini tutan bir dosya (`Create > Basic Builder > Building Theme`; kütüphanede
  Brick, Modern ve Rustic hazır). Building inspector'ında seçilir; kendi malzemesi olmayan her parça temayı kullanır.
  **Use The Theme Everywhere** elle verilen malzemeleri kaldırır, bütün bina temaya uyar.

## Duvar ve zemin

- **Halı:** zeminde **Add Rug** ya da sağ tık. Zeminin üstüne yatar; kenar şeridi ve yuvarlak köşe verilebilir.
- **Taşıma ve boyutlandırma:** kolon, merdiven, zemin deliği, halı ve çatının üstündekilerin turuncu karesi onları ızgarada
  taşır; kolon ve merdiven duvarların köşe ve çizgilerine de yapışır (Ctrl: serbest). Boyut küplerinden biri çekilince yalnızca
  o taraf esner, karşı taraf yerinde kalır; Ctrl ile iki taraf birlikte esner. Eğimli çatının köşe ve kenarları da öyle.
- **Lower Part:** duvarın alt kısmına ayrı malzeme ve yükseklik (fayans, lambri, taş subasman), tek yüze ya da iki yüze.
- **Çizim:** `Tools > Basic Builder > Draw Walls` / `Draw Floor`. Seçili binanın aktif katına tıklayarak
  köşe koyarsınız. İlk köşeye tıklamak ya da Enter çizimi bitirir; Backspace son köşeyi siler, Esc iptal eder. Sağ tık (görüntüyü sürüklemeden) çizimi bitirip araçtan çıkar; Place Openings ve Place Columns'tan da sağ tıkla çıkılır.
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
  - Collider: Simple (açıklıkları açık bırakan en az sayıda box), Mesh ya da None; her duvarın kendi seçimi.
  - Seçili köşenin yanındaki yeşil "+" ile yeni kenar çekilir: uç köşede duvar uzar, ara köşede o köşeden yeni
    bir duvar başlar ve kendiliğinden birleşir. Her kenarın ortasındaki turuncu düğme oraya köşe ekler (T için).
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
- **Yüzeyler (Surfaces):**
  - **Jamb Material:** deliğin iç yüzlerine (ve nişin arkasına) açıklığa özel bir malzeme verir. Boşsa duvarın
    Openings malzemesi kullanılır.
  - **Trim (söve):** deliğin çevresinde, duvar yüzüne oturan bir çerçeve. Sides (Outside: açıklığın baktığı yüz,
    Inside ya da Both), genişlik, duvardan taşma kalınlığı ve malzeme ayarlanır; malzeme boşsa pervaz malzemesi
    kullanılır. Kemerli ve yuvarlak açıklıklarda çerçeve eğriyi izler, kapılarda alt kenarı açıktır, nişlerde yalnızca
    açık yüzde olur. Eğri duvarda da yüzeyi takip eder.
  - **Sill (denizlik):** pencerenin baktığı yüzde, deliğin altında, sövedeki daha fazla taşan ve yanlardan daha
    geniş bir denizlik. Depth sövenin ötesine ne kadar taşacağını, Overhang yanlardan taşmayı, Thickness kalınlığı
    belirler. Denizlik varken söve alt kenarı olmadan denizliğin üstüne oturur.
  - Söve ve denizlik duvar mesh'inin parçasıdır; doku çerçevenin etrafında döner. Duvarın ucuna, üstüne ya da keskin
    bir köşeye taşacaklarsa eklenmezler ve inspector'da uyarı çıkar.
  - `Place Openings` panelindeki Trim ve Sill kutuları yeni açıklıklara söve ve denizlik ekler.
- Sınırlamalar:
  - Bir açıklık keskin bir duvar köşesinin üzerinden geçemez; yuvarlatılmış köşede açıklık olabilir. Köşenin iç
    tarafı daha kısa olduğu için açıklık köşeye çok yaklaşırsa da eklenmez ve uyarı çıkar.
  - Açıklıklar duvarı her zaman dik geçer; keskin köşeye komşu parçalarda da pervaz eğilmez.
  - Üst üste binen iki açıklıktan ikincisi yok sayılır. Her iki durumda da inspector'da uyarı çıkar.

## Pencere ve kapı modeli

- Açıklık inspector'ındaki **Add Generated Model** ya da Place Openings panelindeki **Model** kutusu, deliğe
  uyan bir model üretir:
  - kasa (delik şeklini izler: dikdörtgen, kemer, daire);
  - pencerede kayıtlar ve cam (dikdörtgende Panes Across / Up, kemerde kemer altına kadar dikey kayıtlar);
  - kapıda kanat.
- Model deliğin boyuna uyar: açıklık büyüyünce model de büyür. Kasa genişliği ve derinliği, duvar kalınlığı
  içindeki konumu ve kasa, cam ve kanat malzemeleri ayarlanır.

- **Pencere ekleri:** **Shutters** (panjur), **Flower Box** (çiçeklik), **Open Sash** (açık kanat).
- **Kapı kanadı:** **Leaf Design** düz, 1–6 göbekli ya da üstü camlı; **Handle** kapı kolu ekler.

## İçe aktarılmış mesh'leri kesme

- `Tools > Basic Builder > Cut Opening Into Selected Mesh` seçili düz mesh'e (içe aktarılmış model, ProBuilder vb.)
  bir pencere ekler. Objeye **Cut Target** bileşeni eklenir; orijinal mesh saklanır, kesik kopya gösterilir.
- Mesh'in altına konan her Basic Builder açıklığı onu keser (Basic Cutter'ın kesim motorunun paket içindeki
  kopyası). Açıklıklar kaldırılınca orijinal mesh geri gelir. Mesh kapalı olmalı ve Read/Write açık olmalıdır.

## 2.26 eklemeleri (büyük ölçek)

- **Repeat** (Building inspector, katların altında): bir katı ya da bir kat aralığını, üstündekilerle, istenen sayıda hemen
  üstüne kopyalar; üstteki katlar yukarı kayar. Aralık binanın en üstüyse çatılar yalnızca yeni en üstte kalır. Tek undo.
- **Buildings ve Room Templates** (Library > Buildings): seçili binayı ya da seçili odaları (bir veya birkaç) resmiyle
  `Assets/Basic Builder Presets` altına kaydeder. Tıklayınca Scene view'un ortasına koyar: bina tek başına, odalar seçili
  kata (değdikleri odalarla birleşir). Her kopya bağımsızdır.
- **Building Manager** (`Tools > Basic Builder > Building Manager`): açık sahnelerdeki binalar; kat, oda, üçgen, collider ve
  durum. Arama, filtre, Ctrl/Shift ile çoklu seçim, toplamlar. Select/Frame, Rename, Hide, Show, Isolate, Lock, Duplicate;
  seçili (hiçbiri seçili değilse görünen) her bina için Bake (ayrı ayrı, Bake penceresinin ayarlarıyla), Validate, Export OBJ
  (her biri ayrı dosya), Save Prefab, Save As Preset, Probes & Portals, Restore (son yedeği), Set Theme, Set Colliders.
  İlerleme çubuğu durdurulabilir; başarısız olanlar sonda listelenir.
- **Exterior Only** (Bake penceresi): dışarıdan hiç görünmeyenleri bırakır: tamamen içeride (bir zemin üstünde, üst katın ya
  da bir çatının altında) olan duvar, kapı, merdiven, kolon, korkuluk ve halılar; iki odanın paylaştığı duvarın yüzleri;
  reflection probe ve portal'lar. Zeminler ve dış duvarların iç yüzleri pencereden görünmek için kalır. **Keep Inside
  Colliders** collider'ları tutar. **Bake Scope** bileşeni (Auto, Exterior, Interior) bir nesne ve çocukları için kararı
  değiştirir. Pencere öncesi/sonrası üçgen ve collider sayısını gösterir.
- **Generate LODs** (Bake penceresi, Separate, bütün bina): binaya yeni mesh üretmeden LOD Group: LOD0 hepsi, LOD1 silme ve
  halısız, LOD2 ayrıca içeridekiler ve korkuluklar olmadan. Collider'lara dokunmaz.

## Büyük sahneler

- **Forward+ ile GPU Resident Drawer kullanın.** URP asset'inde *GPU Resident Drawer: Instanced Drawing*, renderer'ında
  *Rendering Path: Forward+*, Project Settings > Graphics'te *BatchRendererGroup Variants: Keep All*. 3000 evde (171.000
  renderer) Scene View bütün kasabayı 10 yerine 60 FPS, bir semti 27 yerine 113, sokak yürüyüşünü 18 yerine 89 FPS çizdi.
  Forward+ tek başına kazandırmaz. *GPU Occlusion Culling* kapalı kalsın: burada %10-15 yavaştı. Basic Builder bu ayarları
  sizin yerinize değiştirmez.
- **GPU Resident Drawer açıkken Scene View görünürlüğüyle (Hierarchy'deki göz) nesne gizlemeyin:** tek gizli nesne kasabayı
  60'tan 26 FPS'ye düşürdü.
- **Performance Mode** (Settings > Large Scenes, varsayılan kapalı; GPU Resident Drawer kullanılamıyorsa): hiçbir Scene View
  kamerasına yakın olmayan ve seçili olmayan binaların içi çizilmez. Tüm editör kameralarını, Game View dahil, etkiler;
  Play Mode'a girerken kendiliğinden kapanır. 3000 ev, Forward: kasaba 10.7 yerine 16.6 FPS, semt 26.6 yerine 39.4, sokak
  yürüyüşü 17.3 yerine 26.3. Hiçbir şey kaydedilmez, undo'ya girmez; bake ve export her şeyi görür.
- **Performance Diagnostics** (altında) projenin nasıl çizdiğini ve neyin değişmesi gerektiğini gösterir.
- **City Preview** (Tools > Basic Builder > City Preview) kasabayı kendi penceresinde çizer: yakın binalar tam, uzaklar proxy,
  kutu ya da birleşik bölge olarak. 3000 ev, 100 m bölge: kasaba 82 FPS, semt 117, sokak 47 (Forward ile Scene View: 10.7,
  26.6, 17.3). Sahnede hiçbir şeyi değiştirmez; tıklayınca bina seçilir. Proxy'ler Library/BasicBuilderCache'te tutulur
  (silinebilir).
- **Mesh Cache In Library** (Settings > Large Scenes, varsayılan kapalı) parça mesh'lerini Library'de tutar.
- **Compact Building Storage** (varsayılan kapalı) geometriyi bina tanımlarından ve yerel önbellekten yeniden üreterek
  sahneye yazılan mesh verisini azaltır. Gerçek kazanç sahnenin yapısına bağlıdır. 3.000 evlik ölçümümüzde sahne boyutu
  %3,5 küçüldü. Önbelleği olmayan bir projeyi açmak belirgin şekilde uzun sürebilir.
- **Box Colliders: Optimized** bir parçanın kutularını her yön için tek nesneye toplar: 3000 evde 591.000 yerine 384.000
  nesne, 1280 yerine 1113 MB sahne dosyası (%13 küçük), kayıt 24,5 yerine 22 s, açılış 25,4 yerine 21,7 s. Kutular parçanın
  altında, onun layer'ında ve Rigidbody'sinde kalır; bir parçanın tek bir kutu nesnesine verilen referans geçişten sonra
  kalmaz. Geçiş parçaları bir kez yeniden kurar (3000 evde 156 s).
- Düzenlemeler yerel kalır: 3000 ev arasında duvar sürüklemek kare başına 16 ms; undo ve redo 70-90 ms; hiçbir şey
  değişmemişken her şeyin refresh'i (bir ayar ya da üst düzeyde bir silme sonrası) 1,1 s; Rebuild All 48 s; hepsinin bake'i 3,3 dk
  (44 dk idi).

## 2.33 eklemeleri (büyük sahne)

- **Insides Of Selected Buildings Only** (Settings, varsayılan kapalı): editörde exterior-only bake'in bırakacağı parçalar
  (iç duvarlar ve kapıları, iç merdivenler, korkuluklar, halılar) yalnızca seçili binalarda çizilir. 3000 evde Scene View
  karesi 178 ms yerine yaklaşık 104 ms sürdü. Collider'lar, kaydedilen sahne, Play mode ve build etkilenmez. Sınırlar:
  `Renderer.forceRenderingOff` kameraya özel değildir; edit modda Game view ve kamera önizlemeleri de içleri göstermez.
  Başka bir şeyin böyle kapattığı renderer'a dokunulmaz.

## 2.11 eklemeleri (optimizasyon)

- **Remove Hidden Faces** (Bake penceresi, varsayılan açık): başka bir parçaya yapışık, görünmeyen yüzler silinir
  (zemine oturan duvar altı, birleşen iki duvarın uçları, duvar üstüne oturan döşeme altı). Daha az üçgen, görüntü
  aynı.
- **Share Identical Meshes** (Bake penceresi, yalnızca Separate, varsayılan açık): aynı mesh'e sahip parçalar (bir sıra
  pencere, kapı kanatları) tek mesh kullanır: daha az bellek, daha az dosya.
- **Small Parts Cast Shadows** (Settings): kapatınca korkuluk, silme ve pencere/kapı modelleri gölge düşürmez; gölge
  geçişi ucuzlar.
- **Occlusion:** Mark Static ile bake'te cam, pencere/kapı modeli ve korkuluklar artık occluder değil (arkalarındaki
  gizlenmez), yalnızca occludee.
- **Editör hızı:** köşe ya da kaydırıcı sürüklerken lightmap UV'leri bekler, bırakınca üretilir; yapışma ve ölçü,
  duvarları sahne değişene kadar önbellekte tutar.
- **Bake birleştirme:** yeterince az köşesi olan mesh'ler 16-bit indeks kullanır.

## 2.10 eklemeleri

- **Açılan kapılar:** kapı modelinde **Openable** (varsayılan açık): kanat kendi menteşesinde dönen ayrı bir parça
  olur, kapalıyken box collider'ı geçişi kapatır. **Leaves:** solda menteşeli, sağda menteşeli ya da çift kanat;
  **Swings To The Front** ve **Open Angle**. Scene view'da açılma yayı görünür. Play modda **Door** bileşeni açar:
  `Open()`, `Close()`, `Toggle()`, `opened`/`closed` olayları; ya da **Open When Near** (Player tag'li biri ya da
  bir CharacterController/Rigidbody yaklaşınca açılır, uzaklaşınca kapanır). Bake'ten sonra da çalışır.
- **Duvarlara yapışma:** çizerken (ve ölçerken) fare duvarların köşelerine, kenar ortalarına ve çizgilerine
  yapışır; başka bir köşeyle aynı hizaya gelince kesikli kılavuz çıkar. Ctrl: serbest.
- **Plan görseli:** `Tools > Basic Builder > Add Plan Image` (ya da kat menüsü): bir kat planını katın üstüne serer,
  üzerinden çizilir. **Set Scale From Two Points:** iki noktaya tıkla, gerçek uzunluğu yaz. Editöre özel; bina
  dışında durur, bake'e ve export'a girmez, Scene view'da tıklanınca seçilmez.
- **Rooms:** araç çubuğundan aç: her odanın adı (içindeki zeminin adı) ve net alanı (m²) Scene view'da.
- **Measure:** araç çubuğunda: iki noktaya tıkla, aradaki mesafe; bir odada gezin, iki duvar yüzü arası net genişlik
  (Shift: duvar boyunca).
- **Mesh kontrolü:** her mesh üretildiği anda (Boolean Cutter kesikleri dahil) kontrol edilir: açık kenarlar, ikiden fazla
  yüzün paylaştığı kenarlar (non-manifold), ters yüzler, bozuk üçgenler, bozuk ya da aynalanmış UV'ler, eksik materyaller.
  Seçili parçanın sorunları Scene view'da kırmızıyla işaretlenir; Problems listesinde tıklanınca oraya gidilir. **Check All**
  farklı parçaların üst üste binen yüzlerini de bulur. Ayarlardaki **Check Meshes** ile kapatılır.
- **Problems:** `Tools > Basic Builder > Problems` (ya da kat menüsü): sahnedeki bütün uyarılar tek listede;
  satıra tıkla, parça seçilsin ve görünsün.

## 2.8 eklemeleri

- **Yeni inspector'lar:** üstte parçanın türü, tek satır özet ve uyarı rozeti; ayarlar başlıklı kartlarda;
  malzemeler kartela olarak (tıkla seç, materyal bırak, sağ tıkla temizle); tür/biçim/çatı tipi/kesit/merdiven
  stili/dolgu ikonlu düğmelerle; uzunluklar birimli kaydırıcılarla; yardım "?" ipuçlarında; açıklığın önden
  görünüşü, çatının kesiti, kolonun profili, merdivenin yandan görünüşü küçük çizimlerle. Katlar tablo halinde.
- **Sağ tık menüsü (Scene view):** duvarda buraya pencere/kapı/niş ekle, köşe ekle/sil, duvarı burada böl (ya da
  döngüyü aç); zeminde buraya delik ekle, kenar boyunca korkuluk; katı seç, bake.
- **Paint** (Scene view'da I): ilk tık yüzeyin materyalini alır, sonraki tıklar o materyalle boyar; Ctrl + tık yenisini alır,
  Shift + tık odanın duvarlarının iç yüzünü boyar. I ya da Esc çıkar.
- **Kir maskeleri** (Settings > Dirt Masks): duvar, zemin, kolon ve merdivenlere vertex color yazılır; kırmızı dipte (Dirt
  Height), yeşil köşelerde ve zemin kenarlarında (Corner Width). Örnek `Basic Builder/Lit Dirt` shader'ı (Runtime/Shaders
  içindeki materyaliyle) bunları koyulaştırır.
- **Quick Actions**: bir parça seçince Scene view'ın sağında ona uyan düğmeler çıkar (duvar: Add Opening, Add Moulding,
  Add Floor, Materials, Reverse, Bake; zemin, açıklık, merdiven, kolon, çatı, oda, ev için kendilerininki). Ayarlardan kapanır.
- **Toolbar**: Settings > Basic Builder > Toolbar ile düğmeler gösterilir, gizlenir, sıralanır; yalnız ikon da seçilebilir.
- **Sayılar**: Building inspector'ı tris, quad, collider, materyal ve mesh sayısını canlı gösterir.
- **Command Palette**: Ctrl+K ve `bb:` (ya da Alt+Shift+Space): bütün araçlar, pencereler, seçimin işlemleri ve kütüphane
  öğeleri adıyla. **Library**'de her öğede yıldız ve bir Favorites sekmesi var.
- **Select Similar** (parçaya sağ tık): aynı türdeki bütün parçalar, aynı kattakiler, tıklanan yüzün malzemesini
  kullananlar, aynı ölçüdekiler ya da temel ayarları (Quick Actions'takiler) aynı olanlar.
- **Probe, portal, temel** (Building inspector): Add Reflection Probes her odaya box-projected probe koyar; Add Occlusion
  Portals her kapı ve pencereye portal koyar (kapınınki kanatla kapanır); Foundation Depth zemin katın dışına aşağı uzayan
  bir etek ekler (Foundation Material, boşsa dış duvarınki). Yeni merdivenler Ramp collider ile gelir.
- **History** (`Tools > Basic Builder > History`): bake, ev yeniden kurma, kat silme, Array Apply ve çok objeli Mirror
  sahneyle birlikte listelenir. Her işlemden önce bina yedeklenir (`Assets/Basic Builder Backups`; varsayılan olarak bina
  başına son 10 yedek tutulur: Settings > Backups To Keep). Aynı adı taşısalar bile binaların yedekleri ayrıdır.
  **Undo To Here**, geri alma adımları açık Unity oturumunda duruyorsa o işlemi ve sonrasını geri alır. **Restore**, yedeği
  bina anahtarıyla doğru binaya uygular (2.43 öncesi yedeklerde ada bakar) ve önce o binanın mevcut hâlini yedekler.
  **Save Checkpoint** ile oluşturulan yedekler saklama sınırına tabi değildir.
- **Mirror / Array** (araç çubuğu): seçimi binanın X, Y ya da Z'sinde, ortasından ya da sürüklenen bir düzlemden (ızgara ve
  duvarlara yapışır; Ctrl: serbest) yerinde ya da kopya olarak aynalar; sağ tık menüsünde de var. Basic Builder parçaları
  ayarlarıyla (köşeler, merdiven dönüşleri, kapı menteşesi) aynalanır, eksi ölçek olmaz; diğer objeler eksi ölçek alır. Bina
  parçaları baş aşağı aynalanmaz; başka duvara düşen pencere o duvara geçer. **Add Array** seçime canlı bir dizi ekler: çizgi
  (sayı + aralık), iki uç arasına yayma, kendi yolu boyunca ya da ızgara; eksenler seçilir, aralık pivottan pivota ya da boşluk.
  Kopyalar aslını izler (prefab prefab kalır); pencere/kapı duvarı boyunca ve köşeden dönerek kopyalanır, sığmayanlar konmaz.
  **Fill Wall** pencereyi düz duvar parçasına, baş ve bitiş mesafesi içinde, sayıyla ya da aralıkla, ortalayarak dizer.
  **Apply** kopyaları bırakıp diziyi kaldırır.
- **House:** duvar çizer gibi köşelerine tıkla (yalnızca dik köşeler; L, T ya da U plan olur; iki köşe ve Enter dikdörtgen
  yapar): içinde (dış duvarlar alanın içinde) 1-3 katlı, odaların açıldığı ön kapıdan başlayan bir holü, iç kapıları,
  pencereleri, holden çıkan korkuluklu merdiveni ve tek çatısı olan hazır bir ev; Brick, Modern ya da Rustic temada. Ön cephe
  kameraya bakar; Scene görünümünde köşe tutamaçlarını sürükleyince ya da **House** bileşeninde ön cepheyi, kat sayısını,
  duvar kalınlığını veya temayı değiştirince ev yeniden kurulur (elle değiştirdiysen önce sorar).
- **Room:** iki karşı köşeye tıkla: duvarları (köşelerin içinde), zemini ve istersen çatısı alt nesnesi olan bir **Room**.
  Boyutu inspector'da ya da küplerle, taşıma zeminin ortasındaki mavi kareyle (başka odaların duvarına ve ızgaraya yapışır;
  Ctrl: serbest). Önce taşınmış ya da yapılmış bir odaya değince ikisi tek duvarı paylaşır; üst üste gelince yeninin eskinin
  içinde kalan kısmı (zemini de) kesilir. Kesilen duvardaki açıklıklar saklanır, oda çıkınca geri gelir. **Room Above** aynı odayı üst kata koyar. Üst katın odalarının dışına taşan oda, taşan
  kısmında tek eğimli bir çatı alır. Ortak duvarın iki
  yüzü de iç malzemeyi alır. Çatılı ve birbirine değen odalar tek çatıyı paylaşır (L, T...). Odalar yalnız kenarları
  paralelse birleşir.
- **Library:** arama kutusu ve **Recent** (son kullanılan materyaller).
- **Lengths:** araç çubuğundan aç: bütün duvarların kenar uzunlukları Scene view'da.

## 2.7 eklemeleri

- **Bake birleştirme:** Bake penceresindeki **Merge** seçenekleri mesh'leri materyale, kata ya da odaya göre birleştirir
  (oda modunda duvarlar katın kabuğunda kalır).
  Birleşen parçaların renderer'ı kalkar; boş kalan objeler silinir, senin eklediğin alt objeler kalır.
- **Export:** `Tools > Basic Builder > Export Selection As OBJ...` (.mtl ve dokularla, quad'lar quad olarak) ve
  `As FBX...` (Unity FBX Exporter paketiyle; kurulu değilse eklemeyi önerir).
- **Kat kopyala/taşı:** Binanın inspector'ında her katta **+** (üstüne kopya) ve **▲ ▼** (yukarı/aşağı taşı).
- **Preset dışa/içe aktarma:** My Presets'te **Export... / Import...** (.unitypackage, materyalleriyle).
- **Kendi materyallerin:** Library > Materials > **Mine**: materyal ya da doku sürükle (doku materyal olur, yanındaki
  _Normal dokusu normal map olur).
- **Hizalama:** `Tools > Basic Builder > Align`: seçili objeleri X/Z'de hizala ya da eşit aralıkla dağıt.
- Bake, boş kalan objeleri (modelsiz açıklıklar, zemin delikleri) siler.

## 2.6 eklemeleri

- **Duvar birleşimleri:** Farklı kalınlıktaki duvarlar L köşede dış ve iç köşeden kesilir. Bir noktada 3+ duvar
  bitince (Y, X) her biri komşularının arasından kesilir, ortası doldurulur. Çok dar V'de uçlar dik kalır.
- **Bake kontrolü:** Bake'ten önce üst üste binen yüzler, açık kenarlar ve bozuk üçgenler listelenir.
- **Katlar:** Binanın inspector'ında her kat için göz (gizle), G (soluk: gizli, çizgiyle çizilir) ve L (kilit).
- **Presetler:** Library > My Presets: seçili parçayı preset olarak kaydet, seçili parçalara uygula (köşeler
  kopyalanmaz). Bileşen başlığındaki Unity preset düğmesi de çalışır.
- **Doku döşemesi:** Parçaya **Texture Tiling (UV)** bileşeni ekle: ölçek, dönüş, kaydırma.
- **Kendi pencere/kapı modelin:** Modele **Opening Frame** ekle (konumu kasanın alt ortası, Size dış ölçüsü).
  Fit To Model deliği kasaya uydurur; Scale To Hole açıksa model deliğe ölçeklenir ve onu izler. Script'ler bozulmaz.
- **Materyal bölgeleri:** Duvar > Advanced > Material Zones: yüzün bir kısmına başka materyal. Döşemede
  **Paint The Room's Walls**: odanın bütün duvar yüzleri tek tıkla boyanır.
- **Rampa:** Merdiven Style = Ramp (her kol tek eğim). Eğim inspector'da görünür; **Make It 1:12** düğmesi.
- **Collider:** her duvar, zemin, kolon ve korkuluğun kendi Collider seçimi var: Simple (duvar: açıklıkları açık
  bırakan en az sayıda box; zemin: dik açılıysa en az sayıda box, eğik ya da yuvarlak kenarlıysa kenarı birebir izleyen birkaç dışbükey parça
  (dikdörtgen olanlar box, diğerleri ince convex mesh collider), delikler açık; kolon: yuvarlak/çokgen için capsule,
  kare için box; korkuluk: her kenar için bir box), Mesh ya da None. Yeni parçalar Simple başlar; eski parçalar
  önceki ayarlarını korur.

## Kütüphane (hazır materyaller, pencere ve kapılar)

- `Tools > Basic Builder > Library` ya da araç çubuğundaki **Library**. İlk açılışta **Install Library** her şeyi
  `Assets/Basic Builder Library` içine, projenin render pipeline'ına (Built-in / URP / HDRP) uygun üretir.
- **Materyaller** (2K doku + normal map, 512 px/m, 4 m'de bir tekrar): zemin (fayans, parke tipleri, mermer, beton),
  duvar (fayans, tuğla, beton, alçıpan, ahşap, kerpiç, boya), çatı (kiremit, sac, metal kiremit, kenet, arduvaz),
  pencere/kapı (kasa, kapı kanadı, taş söve, cam). Boyalı duvarlarda Base Color değiştirilerek renk verilir.
  Materyali sahnedeki yüzeye ya da inspector'daki alana sürükle.
- **Pencere, kapı, niş** (prefab + stil): farklı biçim, pervaz, denizlik ve modellerle 26 tip. Kütüphaneden ya da
  Project penceresinden bir duvara sürükle: o duvarın açıklığı olur (pencere kendi yüksekliğinde, kapı zeminde).
  Tıklayınca Place Openings aracıyla yerleştirilir; Styles penceresinde de görünürler.
- **Update Library** her şeyi yeniden üretir (kütüphane dosyalarındaki değişiklikler gider; kendi kopyanı yap).
  Kütüphane eski bir sürümle üretildiyse pencere bunu uyarıyla söyler.

## Boolean Cutter

- `GameObject > Basic Builder > Boolean Cutter (Box / Cylinder / Sphere)` bir kesici ekler. Kesici kendi mesh'inin
  (MeshFilter) şeklini dokunduğu duvar, zemin, çatı, diğer parçalar ve Cut Target'lardan çıkarır. Taşı, döndür,
  ölçekle: parçalar anında güncellenir, Ctrl+Z ile geri alınır. Kendi mesh'in de olabilir (kapalı ve Read/Write açık).
- **Mode:**
  - **Auto** (varsayılan): duvardan ya da zeminden dik geçen prizmalar (kutu, döndürülmüş kutu, silindir, herhangi
    bir ekstrüzyon) **örülür**; gerisi **boolean** olur.
  - **Woven:** her zaman örülür. Duvar ya da zemine dik bakıldığında görünen siluet açıklık olur: pencere, kapı
    (alta değince), niş (bir yüze değince) ve zemin deliği. Etrafında quad halkası oluşur, quad düzeni bozulmaz.
  - **Boolean:** gerçek boolean. Küre, eğik kutu, köşe, çatı, kolon ve içe aktarılmış mesh'ler için. Kesilen düz
    yüzler yeniden quad'larla doldurulur; kesiğin iç yüzleri parçanın reveal (jamb/kenar) malzemesini alır.
- **Cuts:** hangi parçaları keseceği (Walls, Floors, Roofs, Other Parts, Imported Meshes).
- **Reveal Material:** örülen kesiğin iç yüzlerinin malzemesi (boşsa parçanınki).
- Inspector, kesicinin hangi parçayı nasıl kestiğini listeler (woven / boolean / değmiyor). Izgaranın alamadığı
  örülü kesik (köşe, başka açıklıkla çakışma) otomatik olarak boolean'a düşer.
- Bake kesikleri korur, bake edilen objelerin altındaki kesicileri siler.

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
  - İki halka arasındaki noktaya tıklamak yeni halka ekler (nokta üzerine gelince beyazlaşır). Delete seçili halkayı siler.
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
- Collider: Simple (yuvarlak/çokgen kolona capsule, kareye box), Mesh ya da None. Bake, duvar ve zeminde olduğu gibi çalışır.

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

## Spiral merdiven

- `GameObject > Basic Builder > Spiral Stairs` ya da araç çubuğundaki Stairs > Spiral. Orta direk etrafında kama
  basamaklar ve dış tarafta helis korkuluk (balüsterli) oluşur.
- Yarıçap, direk yarıçapı, dönüş (derece), yön (saat yönü), basamak kalınlığı ayarlanır. Yükseklik kattan gelir,
  basamak sayısı tercih edilen rıht yüksekliğinden hesaplanır. Yürüme çizgisindeki basamak derinliği ve konfor
  uyarısı inspector'da görünür.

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
- **Post Caps:** dikme başlıkları (düz, piramit, küre). **Turned:** torna balüster (her biri yaklaşık 200 üçgen).
- **Malzemeler:** küpeşte/raylar, dikmeler ve dolgu için ayrı ayrı. Collider: Simple (her kenar için bir box), Mesh ya da None.

## Döşeme boşlukları ve odalar

- **Merdiven boşluğu:** bir katın döşemesine ulaşan merdiven (düz, L, U ya da spiral), döşemede kendi boşluğunu
  açar. Boşluk, basamakların üstünde baş yüksekliği (Headroom, varsayılan 2.1 m) kalacak kadar büyüktür ve
  merdivenin vardığı kenar döşemenin kenarı olarak kalır. Döşeme inspector'ında Stairwells ile kapatılabilir.
- **Elle delik:** döşeme inspector'ındaki **Add Hole** düğmesi, döşemenin altına taşınıp döndürülebilen bir delik
  ekler (şaft, çatı penceresi). Boyutu Scene view'daki küplerle ya da inspector'dan değişir; köşeleri
  yuvarlatılabilir. Döşemenin dışına taşan ya da başka bir delikle çakışan delik eklenmez ve uyarı çıkar.
- **Odalar:** `Tools > Basic Builder > Add Floors To Rooms` (ya da araç çubuğundaki kat menüsü), aktif kattaki
  duvarların çevrelediği her odaya döşeme ekler. Ayrı duvarlar birbirine değiyor ya da kesişiyorsa da oda
  bulunur. Zaten döşemesi olan odalar atlanır.

## Duvar birleşimleri ve silmeler

- **Birleşimler:** uçları buluşan iki ayrı duvar köşede gönyeyle birleşir (L). Ucu başka bir duvarın ortasına
  gelen duvar, o duvarın yüzünde biter (T). Duvarın kendi köşe noktaları değişmez. Duvar inspector'ında
  Join Other Walls ile kapatılabilir.
- **Silmeler:** duvar inspector'ındaki **Add Moulding...** ile süpürgelik, sandalye bandı, korniş ya da kuşak
  silmesi ön, arka ya da iki yüze eklenir. Silme duvar boyunca uzanır: keskin köşelerde gönyelenir, yuvarlak
  köşelerde döner, açıklıklarda (söve ve denizlik dahil) kesilir. Profil inspector'da nokta nokta düzenlenebilir
  (x duvardan dışarı, y yukarı; noktalar yuvarlatılabilir).

## Çatı

- Kapalı bir duvarın inspector'ındaki **Add Roof**, araç çubuğundaki Roof ya da `GameObject > Basic Builder > Roof`.
- Türler: **Flat** (her plan şekli), **Shed** (tek eğim), **Gable** (beşik, uçlarda beşik duvarları),
  **Hip** (kırma). Gable ve Hip bütün köşeleri dik olan planlarda çalışır (dikdörtgen, L, T, U...); Shed dikdörtgen ister.
  Uymayan planda düz çatı yapılır ve uyarı çıkar.
- **Çatı duvarını takip eder:** duvar taşınınca, şekli ya da kalınlığı değişince çatı da değişir. Inspector'daki
  **Follows Wall** boşaltılırsa çatı elle düzenlenir; eski bir çatı **Follow The Wall Under It** ile duvarına bağlanır.
- Eğim (derece), saçak taşması, kalınlık ve "Ridge Across" (mahyayı kısa kenara çevirir) ayarlanır. Çatı,
  duvarların üstüne oturur. İçeride eğimli çatının alt yüzü duvarın iç üst kenarından başlar.
- **Ceiling:** duvarların üstüne düz bir tavan ekler; üstü çatı arası olur.
- **Çatı penceresi:** çatının inspector'ındaki **Add Roof Window** ya da çatıya sağ tık. Pencere taşındığı yerde eğime
  oturur, deliğini kendisi açar; tek bir eğime sığmalıdır.
- **Ayrıntılar:** **Gutters** (oluk ve iniş boruları), **Ridge Tiles** (mahya kiremidi), düz çatıda **Parapet**.
- **Güneş:** **Add Solar Panels** (güneş paneli) ya da **Add Water Heater** (kollektör ve sıcak su tankı). Eğimin üstüne
  yatar; düz çatıda eğik bir ayağın üstünde durur.
- **Baca:** **Add Chimney** ya da çatıya sağ tık. Eğimin üstünde durur ve mahyayı her zaman aşar. **Down Into The House**
  bacayı evin içine indirir.
- Duvar takip etmeyen eğimli çatının tutamaçları dikdörtgeni korur: köşe sürüklenince karşı köşe sabit kalır, kenar ortası o kenarı
  dik olarak taşır. Plan dikdörtgen olmaktan çıkmışsa inspector'daki **Make The Outline A Rectangle** düzeltir.
  Düz çatının köşeleri serbestçe sürüklenir ve yuvarlatılabilir.
- Malzemeler: çatı yüzü, alt yüz, saçak/kenar ve beşik duvarları.

## Bake

- **Hızlı bake:** `Tools > Basic Builder > Bake Selection` / `Bake Building` ya da inspector'daki Bake düğmesi.
  Mesh olduğu gibi kalır, Basic Builder ayarları silinir. Pencere ve kapı modelleri yerinde kalır.
- **Geri alma ve yedek:** Bake'ten önce binanın yedeği **History**'ye kaydedilir. Sahnede kaydedilmemiş değişiklikler
  varsa işlemden önce sahneyi kaydetme seçeneği sunulur. Açık Unity oturumunda Ctrl+Z, mesh'ler birleştirilmiş olsa da
  Bake'i tek adımda geri alır. Geri alma adımı artık yoksa binanın yedeğini **History**'den geri yükleyin.
- **Bake penceresi:** `Tools > Basic Builder > Bake...`
  - **Merge:** **Separate** parçaları ayrı objeler olarak tutar. **By Material**, **By Level** ve **By Room** mesh'leri
    sırasıyla materyale, kata veya odaya göre birleştirir. Mesh birleştirme collider'ları birleştirmez.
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
- Döşeme üstleri X/Z düzleminde planar eşlenir. Böylece komşu döşemeler aynı hizada birleşir; kenarlar da üstten devam eder.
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
- Gable ve Hip çatılar bütün köşeleri dik olan plan, Shed çatı dikdörtgen plan ister.
- Boolean Cutter: örülen kesiğin silueti merkezinden yıldız biçimli olmalıdır (kutu, silindir, çokgen). Boolean
  kesikte kesilen düz yüz yeniden quad'larla dolar ama eğri kenarlara yakın uzun üçgenler kalabilir. Zemin
  delikleri dışbükey (convex) planlı zeminlerde halka + ızgara quad'larıyla, diğerlerinde üçgenleme ile dolar.
- Silmelerin profili bir duvar boyunca sabittir; birleşen iki duvarın silmeleri kendi duvarlarının uç kesimine göre
  biter.

## Kurulum

`Window > Package Manager > + > Install package from git URL...`

```
https://github.com/klardac/BasicBuilder.git?path=/Assets/BasicBuilder
```

Unity 6 gerektirir (6000.3 ile test edildi). Built-in, URP ve HDRP ile çalışır; yalnızca mesh üretir.
