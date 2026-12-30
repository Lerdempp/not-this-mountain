# Bu Dağda Yok: oyun planı

Dec 30, 2026 · @Erdem

## Oyun özeti

Bu Dağda Yok, 1-4 kişilik komik bir co-op kazı oyunudur. Oyuncular, pinti bir patronun kayıp kolyesini bulmak için dünyanın en heybetli dağlarını kaşıktan başlayarak yok eder.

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
| Rushmore | 150 m | El, kaşık, kürek | El, kova, el arabası | Temel döngü | Yuvarlanan dev taş parçaları |
| Fuji | 250 m | Kazma, balyoz | Kamyonet | İşçiler | Lav |
| Ağrı | 400 m | Matkap, dinamit | Kamyon | Patlatma, nadir maden ve eserler | Buz ve çığ |
| Everest | 600 m | Ekskavatör, lazer | Konveyör, teleferik | Otomasyon | Oksijen |

### Kazma ve kayan kum

- Aletin vurduğu yerde aletin şeklinde boşluk açılır: kürekte büyük, kaşıkta minicik.
- Çukurun kenarı malzemenin durabileceğinden dikse üstteki malzeme boşluğa akar, eğim oturunca durur.
- Kum hemen kayar. Toprak biraz dayanır, sonra çöker. Kaya sağlam durur, altı boşalırsa parça halinde kopar. Kar birikir ve çığ olur.
- Sadece kazılan bölge hesaplanır. Akış hissini toz ve parçacıklar tamamlar.

### Taşıma ve para

- Kazılan malzeme satış noktasına taşınır ve orada paraya döner. Kum ucuz, taş orta, maden pahalıdır.
- Para ortak kasada toplanır, aletler kişiseldir.
- Kum kovada doluluk miktarıdır, yalnızca büyük taşlar gerçek fizik objesidir.
- Büyük parçaları iki kişi taşır. Devrilen yük saçılır ama kaybolmaz.

### Heybet

- Oyun kamyonetin arkasında, sisin içinde başlar. Sis açılır, dağ ekrana sığmaz, sonra oyuncuya bir kaşık verilir.
- Dağın dibinde küçük ağaçlar, kulübe ve kamyon; zirvede bulut ve kuşlar ölçeği gösterir.
- Yok etme sayacı “%0,000001” gibi acımasız bir değerle başlar.
- Açılan delik satış noktasından görünür.
- Biten dağın yerinde düz bir ova kalır, ufukta sıradaki dağ belirir.

### Co-op ve komedi

- Düşen, çarpılan ya da patlayan oyuncu bez bebek gibi yuvarlanır.
- Sesli sohbet mesafeye bağlıdır, uzaklaşan arkadaşın sesi de uzaklaşır.
- Aletler arkadaşa da işler: kürek uçurur, el arabası taşır, satış noktası 3 liraya satar.
- Kuma gömülen oyuncu konuşabilir ama kıpırdayamaz, arkadaşı kazıp çıkarır.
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

Bitiş testi: 30 metrelik tepede 10 dakika kazmak keyifli ve akıcı.

- [ ] Unity projesini 3D URP ile kur, Git’e bağla
- [ ] Birinci şahıs yürüme, zıplama ve bakış
- [ ] 30 metrelik, içi dolu voxel test tepesi
- [ ] Vurulan yerde boşluk açan kazma
- [ ] El, kaşık ve kürek: farklı boyut, şekil ve hız
- [ ] Dik kenarlardan boşluğa kayan kum
- [ ] Kaymayan kaya ve kayan kum olarak iki malzeme
- [ ] Vuruş sesi, toz ve hafif kamera sarsıntısı
- [ ] Yok etme yüzdesi sayacı
- [ ] Performans ölçümü ve voxel boyutu kararı

### Aşama 2: Taşıma, satış ve geliştirme

Bitiş testi: Oyuncu elden küreğe ve el arabasına kadar 20 dakika sıkılmadan ilerliyor.

- [ ] Elde malzeme taşıma
- [ ] Doluluk göstergeli kova
- [ ] Fizikli el arabası
- [ ] Yerden alınan ve bırakılan büyük taşlar
- [ ] Satış noktası ve malzeme fiyatları
- [ ] Ortak kasa
- [ ] Şirket kataloğu ve gökten düşen kutu
- [ ] Kayıt ve yükleme: arazi, para, aletler

### Aşama 3: Co-op

Bitiş testi: 4 oyuncu farklı bilgisayarlardan aynı çukuru görüyor ve 30 dakika kopmadan oynuyor.

- [ ] Oda kurma ve kodla katılma
- [ ] Oyuncuların, aletlerin ve taşların senkronu
- [ ] Kazmanın ve kum kaymasının senkronu
- [ ] Sonradan katılana arazinin son halini gönderme
- [ ] Ortak kasa ve kişisel alet senkronu
- [ ] Mesafeye bağlı sesli sohbet
- [ ] Kişi sayısına göre zorluk

### Aşama 4: Rushmore’un tamamı

Bitiş testi: Oyunu bilmeyen biri dağı 1-2 saatte bitiriyor ve ikinci dağı merak ediyor.

- [ ] 150 metrelik Rushmore ve uydurma suratlar
- [ ] Sisli kamyonet girişi
- [ ] Ölçek objeleri, bulut, rüzgâr ve yankı
- [ ] Altı oyulunca kopan kaya parçaları
- [ ] Ara hedefler: ilk burun, ilk yüz, dağın yarılması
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

- [ ] Everest: ekskavatör, lazer, konveyör, teleferik, oksijen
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
| Voxel boyutu ne olsun? | Aşama 1’de ölçerek seç. Küçük voxel kaşık izini güzelleştirir ama belleği doldurur. | Aşama 1 sonu |
| Dağ ne zaman bitmiş sayılsın? | %95’te kalan kısım büyük bir çöküşle insin. Son kırıntıları aramak sıkıcı olur. | Aşama 4 |
| Yeni dağda aletler sıfırlansın mı? | Evet, ama terfi bonusu kalsın. | Aşama 4 |
| Beşinci dağ olsun mu? | Kilimanjaro, Ağrı ile Everest arasına girebilir. Dört dağ bitmeden ekleme. | Aşama 5 |
| Finalde son yıkım hedefi ne olsun? | Patronun dev altın heykeli ya da şirket binası. | Aşama 6 |

## Promptlar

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
