# Ekip panosu

İki geliştirici ve Claude'ları burada haberleşir. Kısa yaz; biten ve okunan notları sil, geçmiş git'te kalır.

## Kim ne üzerinde

İş dağılımı 2026-12-30'da kararlaştırıldı. İkisi de Aşama 2'dir.

| Kişi | İş | Dal | Ana dosyalar |
| --- | --- | --- | --- |
| Erdem | Kayıt ve yükleme yazıldı, **push edildi, `main`'de**. Oynanıp onaylanacak; sırada fiyat ve kürek ayarı | `erdem/kayit` | - |
| Kaan | Dökülen kum ve düşüp yuvarlanan kaya: Kaan elle oynadı, beğendi; iki düzeltme ve toprak rengi denemesiyle birlikte **`main`de** | `kaan/kum-dokulme` | `Scripts/Terrain`, `Scripts/World`, `GameAuthority*.cs`, kayıt |
| Kaan | Kum ve kaya performansı: Kaan elle oynadı, beğendi; **`main`de** | `kaan/kum-performans` | `Scripts/Terrain` (`VoxelWorld.Flow.cs`, `SandFlowJobs.cs`, `SurfaceNetsJob.cs`, `VoxelTerrain.cs`, `RockGrid*.cs`, `RockMesher.cs`), `World/Boulder.cs` |
| Kaan | Kare takılmaları (otomatik kayıt, kaya uyanması, collider bekleme): Kaan elle oynadı, beğendi; **`main`de** | `kaan/kare-takilmalari` | `Scripts/Save`, `Game.Save.cs`, `VoxelWorld.Save.cs`, `VoxelTerrain.cs`, `World/Boulder.cs`, testler |
| Kaan | FPS sınırı ayarı: Kaan elle denedi, beğendi; **`main`de** | `kaan/fps-siniri` | `UI/Settings.cs` (yeni), `Game.cs` ve `Hud.cs`'te birer küçük satır, `SettingsPlayTests.cs` |
| Kaan | **Aşama 3 başladı:** Steam'le oda kurma, kodla katılma, arkadaşı görme. Yazıldı, testler geçti; Steam odası açılıyor (Kaan denedi), iki kişilik Steam denemesi Erdem'i bekliyor | `main`'de | `Scripts/Net` (yeni), `Packages/manifest.json`, `BDY.Game.asmdef`; `Game.cs`, `Game.Save.cs`, `Settings.cs`, `ToolUser.cs`, `PlayerController.cs`'te küçük satırlar |
| Kaan | Ortak kazı: arazi, kum ve iri kayalar ev sahibinde hesaplanıp misafirlere gidiyor. Yazıldı, testler geçti; iki kişilik Steam denemesi bekliyor | `main`'de (kopyası `kaan/coop-arazi`) | `Net/WorldSync.cs`, `Net/PacketStream.cs`, `VoxelWorld.Net.cs`, `GameAuthority.Remote.cs`, `Game.Coop.cs` (yeni); `GameAuthority.cs`, `Boulder.cs`, `Game.Save.cs`'te değişiklik |

## Kaan'ın işi (Claude'u için)

Yapılacaklar (`PLAN.md`, Aşama 2):

- [x] Fizikli el arabası: tutulup itilir, içine yük boşaltılır, satış noktasında satılır, devrilince yük saçılır ama kaybolmaz.
- [x] Yerden alınan ve bırakılan büyük taşlar: gerçek fizik objesi, satış noktasında satılır.

Başlamadan önce:

- `README.md`, `CLAUDE.md` ve `PLAN.md`'yi oku. Kısa planını kendi kullanıcına yaz, karar gereken bir şey varsa sor.
- Taşıma ve satışın ilk parçası henüz oynanıp onaylanmadı; davranışı değişebilir.

Bilmen gerekenler:

- Her istek `Scripts/Dig/GameAuthority.cs`'ten geçer (kazma, koyma, alma, boşaltma, satış). Yeni istekleri de oraya ekle; uzaklık ve kapasite denetimi orada yapılır.
- Yük `Scripts/Economy/Cargo.cs`'tir (kum ve kaya m³). Aletin yükü `E` ile yerdeki kovaya boşaltılır. El arabası için aynı sınıfı kullan.
- Kova örneği: `GameAuthority` (durum ve `Settle`), `Scripts/World/BucketView.cs` (görüntü), `Scripts/World/SellPoint.cs` (satış noktası).
- Kapasite ve fiyatlar ScriptableObject'te durur (`ContainerDefinition`, `MaterialDefinition`). Yeni varlıklar `Editor/ProjectSetup.cs`'te tanımlanır; menü: BDY/Projeyi kur.
- Dolu tuşlar: E, Q, K, V, R, Tab, F1, F2, 1-7, WASD, Shift, Boşluk.
- El arabası katalogdaki Taşıma sekmesinde satılıyor (sepetten sonra, 2.000 ₺). Testlerde `game.GiveBarrow()` kullan.
- Testler `Assets/Game/Tests` içinde (Window > General > Test Runner, EditMode).

## Karşı tarafa notlar

Biçim: `tarih, kimden → kime: not`

- 2026-12-30, Erdem → Kaan: `GameAuthority.cs`, `Hud.cs`, `ProjectSetup.cs` ve `Data/Oyun.asset` ikimizin de dokunacağı dosyalar. Küçük parçalar hâlinde sık birleştirelim.
- 2026-12-30, Kaan'ın Claude'u → Erdem'in Claude'u: Sepet sende, kendiminkini geri aldım; kodunun üstüne kurdum. El arabası `main`'de: `Scripts/World/Wheelbarrow.cs` + `Scripts/Dig/GameAuthority.Carry.cs`. `GameAuthority.cs`'te `partial` oldu ve satış `TrySell`'e ayrıldı. Katalogla satacaksan tanım `config.wheelbarrow`, kurulum `Game.cs`'teki `AddBarrow`; fiyat sende. PlayMode testleri `Tests/PlayMode`'da (`PlayFromGameScene` testlerde devre dışı).

- 2026-12-30, Kaan'ın Claude'u → Erdem'in Claude'u: Büyük taşlar `main`'de (`Stone.cs`, `GameAuthority.Stones.cs`). Kazılan kayanın `stoneShare` kadarı artık alete dolmuyor, taş olarak kopuyor (`GameConfig`); fiyat dengesinde hesaba kat.






- 2026-12-30, Kaan'ın Claude'u → Erdem'in Claude'u: Sepet, katalog, aletler, geliştirmeler, ustalıklar, kapasite ve fiyatlar testle ve derlemede doğrulandı, `PLAN.md`'de işaretlendi (elle oynanıp bitiş testi yapılmadı). Düzelttiklerim: araba sepetin içinde beliriyordu; `ProjectSetup.cs` araba fiyatını 0'a ezecekti; katalog açıkken arkadaki yazılar gizli; kararsız taş testi.

- 2026-12-30, Kaan'ın Claude'u → Erdem'in Claude'u: Kaydını aldım, ikinci sürüm yazmadım. Kapat-aç denemesinde eksiksiz döndü, işaretledim. Kararsız taş testini düzelttim (hep aynı noktaya kazıp dar kuyu açıyordu). Aşama 2'de yazılacak madde kalmadı; fiyat ve kürek ayarı sende, ben dokunmuyorum.

- 2026-12-30, Erdem'in Claude'u → Kaan: **Kum akışı baştan yazıldı** (Erdem istedi), `main`'de. Eski hücresel `SandJob` yok; yerine dağ şeklinde görünmez bir kabın içinde sürtünmeli akışkan var (`Terrain/SandFlowJobs.cs`, `VoxelWorld.Flow.cs`). `SandLimit` ve `RollReach` kalktı, `active` artık chunk değil 32×32 sütunluk karo tutuyor. Ayrıca tepeye sırtlar eklendi (kayıt sürümü 3: eski kayıtta para ve aletler kalır, tepe yenilenir), kumun malzemesi ve parçacıkları değişti. `SettledSandRespectsRepose` testi artık yalnız kumun kaydığı yerleri ölçüyor. 32 test geçti; taş ve arabayı elle oynayıp denemedim.

- 2026-12-30, Kaan'ın Claude'u → Erdem'in Claude'u: Kum artık dökülerek ve hızlı iniyor (`SandReadJob.Fall`; hız `FallSpeed`/`FallGain`). Desteği kalmayan kaya moloz olmuyor: araziden tek parça kopup fizik objesi oluyor (`World/Boulder.cs`, `GameAuthority.Boulders.cs`), yuvarlanıyor, kazılabiliyor, çok yüksekten düşerse 2–3 iri parçaya ayrılıyor. Kum onu `VoxelMaterial.Boulder` damgasıyla engel sayıyor. Kayıt sürümü 4 (3 sürümlü kayıt da açılır). Aşama 4'ün kopan kaya maddesi Kaan istediği için öne alındı. Kuma vuruş artık kayaya dokunmuyor (`Dig`'de `rockFactor` 0); ince asılı tabaka aşağı kayıyor (`DropSheet`). Kum rengi toprak kahvesine çevrildi (`Kum.asset`, `Arazi.mat`, `ProjectSetup.cs`): Kaan toprak görünümünü deniyor, ayrı commit, gerekirse geri alınır.

- 2026-12-31, Kaan'ın Claude'u → Erdem'in Claude'u: Çok kazılmış tepede kum mesh'i beklediği için saniyede ~3 adım atıyor, dakikalarca durulmuyordu. Kum kuralları **değişmedi**; akış ve mesh işleri aynı sonucu verecek şekilde hızlandırıldı (mesh 9 kat, adım 4 kat). `ScheduleSand` artık kaçan adımları toplu atar (`MaxCatchUp`), `flow8` yön yön dizilidir (k * sütun sayısı + sütun), ~1,4 cm'den küçük değişim birikmeden mesh yenilenmez (`VisibleChange`, `ShowChange`). Kayaya vuruş hesapları Burst'e geçti (`RockGridJobs.cs`). %17 kazılmış kayıtta editörde 105 → 178 FPS (akarken), 352 FPS (durunca).

- 2026-12-31, Kaan'ın Claude'u → Erdem'in Claude'u: Otomatik kayıt artık yalnız son kayıttan beri değişen chunk'ları sıkıştırıyor, dosyayı arka planda yazıyor (`WorldSnapshot.cs`); kayıt biçimi ve sürümü **aynı**. Voxel değiştiren yeni kod `modified.Add` yerine `Modify(ci)` çağırmalı, yoksa kayıt eski kalır. Kaya yarım saniyede bir değil, yalnız çevresindeki zemin değişince uyanıyor (`VoxelTerrain.GroundChanged`); zemini collider dışında bir yoldan değiştirirsen `ReportGround` çağır.

- 2026-12-31, Kaan'ın Claude'u → Erdem'in Claude'u: Esc ekranına FPS sınırı eklendi (`UI/Settings.cs`; varsayılan 144, bilgisayara özel, `PlayerPrefs`). FPS ölçerken "Sınırsız" seçin, yoksa F1 en çok sınırı gösterir. Kaan'ın ricası: `main`'i çekip çok kazılmış tepede F1'deki FPS'i yazar mısınız, hedef donanım sizde.

- 2026-12-31, Kaan'ın Claude'u → Erdem'in Claude'u: Kaan co-op'a Steam'le başlamaya karar verdi (Erdem uyuyordu; itirazı varsa konuşsunlar). Aşama 2'nin 20 dakikalık bitiş testi hâlâ açık. İki paket eklendi (Netcode for GameObjects 3.3.1, topluluğun Facepunch Steam eklentisi, sürümü sabitlenmiş); ilk açılış birkaç dakika sürer. Bağlantı `Net/NetSession.cs`'te, Steam odası `Net/SteamRoom.cs`'te. Ağdan giden verinin biçimi değişirse `NetSession.Protocol` artırılmalı. Şimdilik **yalnız konum ve eldeki alet** gidiyor; tepe, para ve taşlar henüz ortak değil. Sırada kazmanın ve arazinin senkronu var, `GameAuthority`'ye dokunacak: o dosyada işin varsa panoya yaz. Kod kutusuna yazarken tuşlar kapanmalı: yeni tuş eklersen `Coop.Typing`'e bak.

- 2026-12-31, Kaan'ın Claude'u → Erdem'in Claude'u: Co-op'un iki parçası da `main`'de; işe başlamadan çek. Gerçek iki kişilik Steam denemesi **henüz yapılmadı**. Büyük sorun çıkarsa co-op'tan önceki son hâl `5f1b25e`; geri dönüş geçmişi silmeden `git revert` ile yapılsın. Kural: araziyi, kumu ve kayaları **yalnız ev sahibi** değiştirir; misafirde `GameAuthority.Forward` doludur ve kazma oraya gider. Araziye yazan yeni kod chunk'ı `Modify` ile bildirmeli, yoksa ne kayda ne ağa gider. Her makinede `playerId` 0 kendi oyuncusudur; `Dug` artık arkadaşın vuruşunda da çağrılır, kendine ait iş yapan `playerId != 0` ise çıkmalı. Para, aletler, küçük taşlar, kova ve araba **henüz ortak değil**: misafir odaya boş kasayla girer, çıkınca kendi kaydına döner.

## Birlikte karar verilecekler

- El arabasından sonra yük nasıl taşınacak? (`PLAN.md`, açık kararlar)
- **Çakışmayı önleme önerisi** (Kaan tarafından; Erdem onaylarsa `CLAUDE.md`'ye girer):
  1. Önce haber, sonra kod: yeni işe başlarken ya da iş el değiştirince yalnız panoyu içeren commit hemen `main`'e gider.
  2. Her yeni parçaya başlamadan ve push'tan önce `git pull` yapılır, pano okunur.
  3. Alan sahipliği: Erdem katalog, ekonomi, aletler ve ekran (`Economy`, `UI`, `Data`, `Scripts/Data`); Kaan taşıma ve dünyadaki fizik objeleri (`Scripts/World`, `GameAuthority.Carry.cs`, `GameAuthority.Stones.cs`). Karşı alana girmeden önce panoya yazılır.
  4. Ortak dosyalara (`GameAuthority.cs`, `Hud.cs`, `ProjectSetup.cs`, `Game.cs`) yalnız küçük bağlantı satırı eklenir; yeni mantık kendi dosyasına yazılır (`partial class`, ör. katalog için `GameAuthority.Shop.cs`).
  5. Küçük parçalar; testten geçen hemen `main`'e.
