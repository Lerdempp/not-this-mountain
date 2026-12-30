# Bu Dağda Yok: oyun planı

Dec 30, 2026 · @Erdem

## Oyun özeti

Bu Dağda Yok, 1-4 kişilik komik bir co-op kazı oyunudur. Oyuncular, pinti bir patronun kayıp kolyesini bulmak için dünyanın en heybetli dağlarını elle başlayarak yok eder. İlk alet, patronun kısa süre sonra verdiği kaşıktır.

| Konu | Karar |
| --- | --- |
| Ad | Bu Dağda Yok (İngilizce öneri: Not This Mountain) |
| Tür | 3D, birinci şahıs, incremental, co-op |
| Oyuncu | 1-4 kişi, tek başına da oynanır |
| Motor | Unity |
| Ana döngü | Kaz, taşı, sat, geliştir |
| İmza özellik | Serbest kazma ve boşluğa kayan kum |
| Ton | Dağ ciddi ve heybetli, oyuncular komik ve kaotik |

## Tasarım

### Dağlar

Her dağ yeni bir özellik açar ve kendi sorununu getirir. Yükseklikler ilk tahmindir, testle ayarlanır.

| Dağ | Oyundaki yükseklik | Kazma aletleri | Taşıma | Yeni özellik | Dağın sorunu |
| --- | --- | --- | --- | --- | --- |
| Rushmore | 150 m | El, kaşık, kürek, çelik kürek, dev kürek, roketli kürek, Kıyamet Küreği | El, kova, el arabası | Temel döngü | Kazarken bulunan yuvarlanan dev taşlar |
| Fuji | 250 m | Kazma, balyoz | Kamyonet | İşçiler | Lav |
| Ağrı | 400 m | Matkap, dinamit | Kamyon | Patlatma, nadir maden ve eserler | Buz ve çığ |
| Everest | 600 m | Ekskavatör, lazer | Konveyör, teleferik | Otomasyon | Oksijen ve çığ |

### Rushmore aletleri

Hız, kumda kişi başı m³/sn değeridir (geliştirmesiz → tam geliştirilmiş). Bunlar 4 kişilik oyun için başlangıç değerleridir, testle ayarlanır.

| Alet | Hız (m³/sn) | Hedef kullanım süresi | Ustalık özelliği |
| --- | --- | --- | --- |
| El | 0,01 → 0,03 | 3 dk | İki elle kazma |
| Kaşık | 0,05 → 0,2 | 10 dk | Çift kaşık |
| Kürek | 0,4 → 2,5 | 17 dk | Basılı tutunca durmadan kazma |
| Çelik kürek | 4 → 18 | 20 dk | Zıplayıp yere saplama |
| Dev kürek | 25 → 100 | 20 dk | Savurunca kumu ve oyuncuları fırlatma |
| Roketli kürek | 120 → 300 | 25 dk | Atılıp tünel açma |
| Kıyamet Küreği | 320 → 500 | 25 dk | Şarjlı dev darbe |

- Dağ 150 m kalır ve oyuncuların aletleriyle kazılır. Süreyi alet hızları tutturur.
- Rushmore'un hedef süresi 2-3 saattir. Alet süreleri toplamı 2 saattir, yürüme ve taşıma payı üstüne gelir.
- Rushmore'un çoğu kum ve toprak, küçük kısmı kayadır. Oran Aşama 1 ölçümlerinden sonra belirlenir.
- Oyuncu sayısı azsa alet gücü 4 / oyuncu sayısı ile çarpılır.
- Taşıma kapasitesi Aşama 2'de kazma hızıyla birlikte büyür. Sıra: el, kova, büyük sepet, el arabası.
- Her aletin bir taşıma sınırı vardır. Kazılan malzeme aletin üstünde birikir, dolunca kazma durur; oyuncu kovaya gidip boşaltır.
- Kova yere konabilir. Boşaltılınca dolar; satışa kova taşınır.
- İki ayrı ilerleme kolu ve iki ayrı satın alma sekmesi vardır: kazma (el, kaşık, kürek) ve taşıma (el, kova, sepet). İkisi Tab kataloğunda ayrı sekmelerdir.
- Oyuna yalnızca elle başlanır; kova da satın alınır. Kap takımın ortağıdır.

### Alet geliştirmeleri

Her aletin 3 geliştirmesi vardır, her biri 5 seviyedir:

- **Genişlik:** çukuru büyütür.
- **Hız:** vuruş aralığını kısaltır.
- **Güç:** sert malzemedeki yavaşlamayı azaltır.

Kurallar:

- Üçü de 5. seviyeye gelince aletin ustalık özelliği açılır.
- Genişlik ve Hız 5. seviyedeyken tablodaki son hıza ulaşılır.
- Her seviye gözle görülür fark yaratır, aletin görünümü de değişir.
- Geliştirmeler kişiseldir, ortak kasadan ödenir.
- Sonraki dağların aletleri de aynı sistemi kullanır.
- Tüm değerler ScriptableObject içinde durur.

### Kazma ve kayan kum

- Aletin vurduğu yerde aletin şeklinde boşluk açılır: kürekte büyük, kaşıkta minicik.
- Voxel 15 cm'dir (Aşama 1'de 10, 15 ve 25 cm ölçüldü). Küçük izler gerekirse görsel efektle gösterilir.
- Çukurun kenarı malzemenin durabileceğinden dikse üstteki malzeme boşluğa akar, eğim oturunca durur.
- Kum hemen kayar. Toprak biraz dayanır, sonra kayar. Kaya sağlam durur.
- Kayma malzemeyi korur ve yüzdeyi değiştirmez.

### Çöküş yok

- Dağın hiçbir parçası kendiliğinden yok olmaz. Yüzde sadece oyuncular, ileride de işçiler ve makineler kazdıkça artar.
- Kopan kaya parçası, tünel çökmesi ve dağın yarılması yoktur.
- Dağla bağlantısı tamamen kesilen kaya havada asılı kalmaz, aynı hacimde moloza dönüşüp aşağı dökülür. Yüzdeye sayılmaz, yine kazılması gerekir (Aşama 4; o zamana kadar kaya havada kalabilir).
- Ağrı ve Everest'te kar çığı olur. Oyuncuları sürükler, dağı eksiltmez.
- Yuvarlanan taşlar kazarken bulunan ayrı objelerdir, çöküşten oluşmaz.
- Sadece kazılan bölge hesaplanır. Akış hissini toz ve parçacıklar tamamlar.

### Taşıma ve para

- Kazılan malzeme satış noktasına taşınır ve orada paraya döner. Kum ucuz, taş orta, maden pahalıdır. Maden ilk kez Ağrı'da çıkar.
- Para ortak kasada toplanır, aletler ve geliştirmeler kişiseldir. Her oyuncu ortak kasadan kendine alet ve geliştirme alabilir. Fiyatlar Aşama 2'de belirlenir.
- Kum kovada doluluk miktarıdır, yalnızca büyük taşlar gerçek fizik objesidir.
- Büyük parçaları iki kişi taşır. Devrilen yük saçılır ama kaybolmaz.

### Heybet

- Oyun kamyonetin arkasında, sisin içinde başlar. Sis açılır, dağ ekrana sığmaz, oyuncu elle kazmaya başlar, kısa süre sonra patron ilk alet olarak bir kaşık verir.
- Dağın dibinde küçük ağaçlar, kulübe ve kamyon; zirvede bulut ve kuşlar ölçeği gösterir.
- Yok etme sayacı “%0,000001” gibi acımasız bir değerle başlar.
- Sayaç dağdan ayrılan hacmi sayar. Satış yüzdeyi etkilemez, dağın içinde yer değiştiren kum sayılmaz.
- Açılan delik satış noktasından görünür.
- Rushmore ara hedefleri: ilk burun kazıldı, ilk yüz kazıldı, dağın yarısı bitti.
- Dağ %99'da biter. Son bölümde kalan parçalar işaretlenir ki oyuncu aramasın.
- Biten dağın yerinde düz bir ova kalır, ufukta sıradaki dağ belirir.

### Co-op ve komedi

- Bir oyuncu ev sahibi olur, diğerleri kodla katılır. Ağ: Netcode for GameObjects, bağlantı Steam üzerinden.
- Kayıt ev sahibinde durur. Ayrılan oyuncunun aletleri ve geliştirmeleri saklanır, dönünce geri verilir.
- Düşen, çarpılan ya da patlayan oyuncu bez bebek gibi yuvarlanır.
- Sesli sohbet mesafeye bağlıdır, uzaklaşan arkadaşın sesi de uzaklaşır.
- Aletler arkadaşa da işler: kürek uçurur, el arabası taşır, satış noktası 3 liraya satar.
- Kuma gömülen oyuncu konuşabilir ama kıpırdayamaz, arkadaşı kazıp çıkarır.
- Şimdilik (tek kişilik, 2026-12-30 kararı): başı kuma gömülen oyuncu başlangıca döner, yalnızca elindeki kum gider. Kurtarma Aşama 4'te bunun yerini alır.
- Kaza zaman kaybettirir ama ilerlemeyi silmez. Oyuncu birkaç saniyede geri döner.
- Rushmore’daki yüzler gerçek başkanlar değil, uydurma komik suratlardır.

### Hikâye

- Oyuncular patronun şirketinde çalışır. Patron telsizden konuşur ve sahaya inmez.
- Her dağın sonunda aynı cümle gelir: “Bu dağda yok.”
- Her dağdan patronun başka bir eşyası çıkar: tek çorap, takma diş, evlilik cüzdanı.
- Aletler şirket kataloğundan sipariş edilir ve gökten kutuyla düşer.
- Satışlardan “kaşık amortismanı” ve “manzara vergisi” gibi komik kesintiler yapılır.
- Her dağdan sonra terfi ve kalıcı bonus gelir: Stajyer, Kıdemli Stajyer, Baş Stajyer.
- Finalde patron ilk kez sahaya iner. Kolye başından beri boynundadır.

## Aşama aşama yapılacaklar

Bir aşama, bitiş testi geçilmeden kapanmaz. En riskli parça olan kazma en başta gelir.

### Aşama 1: Kazma prototipi

Bitiş testi:

- 30 metrelik tepede 10 dakika kazmak keyifli ve akıcı.
- Aynı noktada derin çukur açınca üstteki kum içine kayıyor.
- Seri kazarken oyun, Erdem'in bilgisayarında (hedef donanım) 60 FPS altına düşmüyor ve gözle görülür takılma yok.
- Konsolda hata yok.

Kazılan malzeme bu aşamada yok olur. Yalnızca el, kaşık ve kürek oynanır.

- [x] Unity projesini 3D URP ile kur, Git’e bağla
- [x] Birinci şahıs yürüme, koşma, zıplama ve bakış
- [x] 30 metrelik, içi dolu voxel test tepesi
- [x] Vurulan yerde boşluk açan kazma
- [x] El, kaşık ve kürek: farklı boyut, şekil ve hız
- [x] Geliştirmelere uygun ScriptableObject alet verisi
- [x] El, kaşık ve küreğin gerçek m³/sn hızını ölçme
- [x] Dik kenarlardan boşluğa kayan kum
- [x] Kaymayan kaya ve kayan kum olarak iki malzeme
- [x] Vuruş sesi, toz ve hafif kamera sarsıntısı
- [x] Yok etme yüzdesi sayacı (dağdan ayrılan hacim / başlangıç hacmi)
- [x] 10, 15 ve 25 cm voxelde FPS ve bellek karşılaştırması, voxel boyutu kararı: **15 cm**
- [x] Geçici tuşla tam geliştirilmiş Kıyamet Küreği performans testi (500 m³/sn, yaklaşık 6 m yarıçap): seri kazarken ve kum kayarken FPS ölç, akıcı değilse Erdem'e söyle

**Aşama 1 kapandı (2026-12-30):** Erdem oynayıp onayladı. Ölçüm sonuçları: `Docs/asama1-olcum.txt`.

Aşama 1'den kalanlar:

- Kum kazıdan sonraki ilk 2 saniye yavaş akar, kayma sürerse hızlanır; dev çukurlar yaklaşık 20 saniyede durur. Durulma açısı 34°.
- Kıyamet Küreği kazarken ve sonrasındaki kaymada ara takılmalar var (15 cm'de en kötü %1'lik kareler 60 FPS'in altında). Alet oyuna girmeden (Aşama 2) giderilecek.
- 15 cm ile 150 metrelik dağ, uzak görüntü (LOD) ve bellek çalışması olmadan sığmaz (Aşama 4).

### Aşama 2: Taşıma, satış ve geliştirme

Bitiş testi: Oyuncu elden küreğe ve el arabasına kadar 20 dakika sıkılmadan ilerliyor.

- [x] Elde malzeme taşıma
- [x] Doluluk göstergeli kova
- [x] Büyük sepet (kovadan büyük, el arabasından küçük)
- [x] Fizikli el arabası
- [x] Yerden alınan ve bırakılan büyük taşlar
- [x] Satış noktası ve malzeme fiyatları
- [x] Ortak kasa
- [x] Şirket kataloğu ve gökten düşen kutu
- [x] Diğer Rushmore aletleri: çelik kürek, dev kürek, roketli kürek, Kıyamet Küreği
- [x] Alet geliştirmeleri satın alma (Genişlik, Hız, Güç) ve görünüm değişimi
- [x] Ustalık özellikleri
- [x] Kazma hızıyla birlikte büyüyen taşıma kapasitesi
- [x] Alet, geliştirme ve malzeme fiyatları
- [x] Kayıt ve yükleme: arazi, para, aletler

### Aşama 3: Co-op

Bitiş testi: 4 oyuncu farklı bilgisayarlardan aynı çukuru görüyor ve 30 dakika kopmadan oynuyor.

- [ ] Ev sahibinin oda kurması ve diğerlerinin kodla katılması
- [ ] Oyuncuların, aletlerin ve taşların senkronu
- [ ] Kazmanın ve kum kaymasının senkronu
- [ ] Sonradan katılana arazinin son halini gönderme
- [ ] Ortak kasa ve kişisel alet senkronu
- [ ] Ev sahibinde kayıt, ayrılan oyuncunun alet ve geliştirmelerini geri verme
- [ ] Mesafeye bağlı sesli sohbet
- [ ] Oyuncu sayısı azken alet gücünü artırma

### Aşama 4: Rushmore’un tamamı

Bitiş testi: Oyunu bilmeyen biri dağı 2-3 saatte bitiriyor ve ikinci dağı merak ediyor.

- [ ] 150 metrelik Rushmore ve uydurma suratlar
- [ ] Toprak malzemesi: biraz dayanır, sonra kayar
- [ ] Sisli kamyonet girişi
- [ ] Ölçek objeleri, bulut, rüzgâr ve yankı
- [ ] Bağlantısı kesilen kayanın moloza dönüşmesi
- [ ] Kazarken bulunan yuvarlanan taşlar
- [ ] Ara hedefler: ilk burun kazıldı, ilk yüz kazıldı, dağın yarısı bitti
- [ ] %99'da bitiş ve kalan parçaların işaretlenmesi
- [ ] Bez bebek fiziği ve oyuncuya işleyen aletler
- [ ] Kuma gömülme ve kurtarma
- [ ] Telsizden konuşan patron ve satış kesintileri
- [ ] Ayın elemanı ekranı
- [ ] İlk eşya, terfi ve kalıcı bonus
- [ ] Ana menü, ayarlar ve duraklatma
- [ ] Yabancı oyuncularla test

### Aşama 5: Fuji ve Ağrı

Bitiş testi: İki dağ da birbirinden farklı oynanıyor.

- [ ] Fuji: kazma, balyoz, kamyonet, işçiler, lav
- [ ] Ağrı: matkap, dinamit, kamyon, nadir maden ve eserler, buz, çığ
- [ ] Daha büyük dağlar için uzak görüntü ve bellek ayarı
- [ ] Dağlar arası geçiş ve bonus dengesi

### Aşama 6: Everest ve final

Bitiş testi: Oyun baştan sona oynanıyor.

- [ ] Everest: ekskavatör, lazer, konveyör, teleferik, oksijen, kar çığı
- [ ] Otomasyon sistemi
- [ ] Patronun sahaya inişi ve kolye finali
- [ ] Baştan sona ekonomi dengesi

### Aşama 7: Yayın

Bitiş testi: Oyun Steam’de indirilebilir durumda.

- [ ] Türkçe ve İngilizce dil desteği
- [ ] Performans ve hata temizliği
- [ ] Steam sayfası, fragman ve ekran görüntüleri
- [ ] Rushmore’un başından bir demo

## Açık kararlar

Bunların hiçbiri Aşama 1’i bekletmez.

| Karar | Öneri | Ne zaman gerekli |
| --- | --- | --- |
| Rushmore'da kum, toprak ve kaya oranı ne olsun? | Çoğu kum ve toprak; oranı ölçümlere göre seç. | Aşama 1 sonu |
| El arabasından sonra yük nasıl taşınsın? | Dev mancınık (yükü satışa fırlatır), patronun ikinci el sanayi süpürgesi (hortumla satışa basar), yağlanmış dev kaydırak, roketli el arabası treni. | Aşama 2 başı |
| Yeni dağda aletler sıfırlansın mı? | Evet, ama terfi bonusu kalsın. | Aşama 4 |
| Beşinci dağ olsun mu? | Kilimanjaro, Ağrı ile Everest arasına girebilir. Dört dağ bitmeden ekleme. | Aşama 5 |
| Finalde son yıkım hedefi ne olsun? | Patronun dev altın heykeli ya da şirket binası. | Aşama 6 |
| Steam bağlantısı kullanılsın mı? | **Karar (Kaan, 2026-12-31): evet, baştan Steam.** Deneme için 480 numarası, Steam sayfası açılınca kendi numaramız. Yerel bağlantı yalnız geliştirme ve testler için. | Verildi |
| Kayada kazma ne kadar yavaşlasın? | Süre hedefleri tutacak şekilde testle seç. | Aşama 2 |

## Promptlar

Promptlar ilk yazıldıkları halleriyle duruyor. Yukarıdaki bölümlerle farklı düştükleri yerde yukarıdaki kararlar geçerlidir.

Promptlar sırayla verilir. İlki planı projeye not ettirir, ikincisi Aşama 1’i başlatır, üçüncüsü sonraki her aşamada kullanılır.

### 1. Planı not ettir

Bu dokümanı Markdown olarak indir ve promptla birlikte ekle.

```text
Unity ile "Bu Dağda Yok" adında bir oyun yapıyoruz. 1-4 kişilik, 3D, birinci şahıs, komik bir co-op incremental kazı oyunu. Oyuncular pinti bir patronun kayıp kolyesini bulmak için dağları kaşıktan başlayarak yok ediyor. Ana döngü: kaz, taşı, sat, geliştir.

Ekteki plan oyunun tamamını anlatıyor. Bu adımda kod yazma. Şunları yap:
1. Planı proje klasörüne PLAN.md olarak kaydet. Aşamaları ve yapılacaklar listesini eksiksiz koru.
2. Şu kuralları proje talimat dosyana yaz:
   - Aynı anda tek aşama yapılır. Sonraki aşamanın özelliği eklenmez.
   - Bir iş ancak Unity'de çalıştığı görülünce PLAN.md'de işaretlenir.
   - Kod baştan co-op'a uygun kurulur: kazma, para ve satış istekleri tek bir yetkili yerden geçer.
   - Alet, malzeme ve fiyat değerleri koddan ayrı, ScriptableObject içinde durur.
   - Konsolda hata varken iş bitmiş sayılmaz.
3. Planda çelişki ya da eksik görürsen listele.

Bitince dur ve Aşama 1 için onayımı bekle.
```

### 2. Aşama 1’i başlat

```text
PLAN.md dosyasındaki Aşama 1'i yap: kazma prototipi. Amaç tek bir soruyu cevaplamak: Kazmak keyifli mi?

Kurulum:
- Unity 6, 3D URP, Input System, yerel Git.
- Birinci şahıs karakter: yürüme, koşma, zıplama, bakış.

Arazi:
- 30 metrelik, içi dolu bir tepe. Voxel yoğunluk verisi, chunk'lara bölünmüş, yüzeyi pürüzsüz mesh.
- Alet vurunca o noktada aletin şeklinde ve boyutunda boşluk açılsın. El, kaşık ve kürek belirgin şekilde farklı hissettirsin.
- Mesh ve collider sadece değişen chunk'larda yenilensin. Ağır işler Job System ve Burst ile yapılsın.

Kayan kum:
- İki malzeme olsun: kum ve kaya.
- Kumda eğim yaklaşık 34 dereceyi geçince üstteki kum aşağı aksın, oturunca dursun. Kaya kaymasın.
- Kayarken toplam kum miktarı korunsun.
- Sadece kazılan yerin çevresi hesaplansın, duran bölgeler uyusun.
- Her kum tanesi için ayrı fizik objesi yapma. Akışı parçacık ve tozla göster.

Co-op hazırlığı:
- Henüz ağ kodu yazma. Ama her kazma tek bir istekten geçsin: konum, yön, alet. İleride bu istek ağdan gönderilecek.

His:
- Vuruş sesi, toz, hafif kamera sarsıntısı.
- Ekranda yok etme yüzdesi.

Taşıma, satış, para, menü ve co-op ekleme.

Bitiş testi:
- Aynı noktada derin çukur açınca üstteki kum içine kayıyor.
- Seri kazarken oyun 60 FPS altına düşmüyor ve gözle görülür takılma yok.
- Konsolda hata yok.

Bitince nasıl test edeceğimi, ölçtüğün FPS'i ve 150 metrelik dağ için önerdiğin voxel boyutunu yaz. Sonra dur.
```

### 3. Sonraki aşamalar

Köşeli parantezleri doldur. Oynarken hissettiklerini yazmak en değerli kısımdır.

```text
PLAN.md dosyasındaki Aşama [numara]'yı yap.

Önceki aşamayı oynadım. Sevdiklerim: [...]. Sorunlar: [...]. Önce bu sorunları düzelt.

Sonra bu aşamanın listesini sırayla uygula. Başlamadan kısa planını yaz ve bana sorman gereken bir karar varsa sor. Sonraki aşamalardan özellik ekleme.

Bitince aşamanın bitiş testini uygula, PLAN.md'yi güncelle, nasıl test edeceğimi yaz ve dur.
```
