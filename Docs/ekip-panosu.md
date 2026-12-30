# Ekip panosu

İki geliştirici ve Claude'ları burada haberleşir. Kısa yaz; biten ve okunan notları sil, geçmiş git'te kalır.

## Kim ne üzerinde

İş dağılımı 2026-12-30'da kararlaştırıldı. İkisi de Aşama 2'dir.

| Kişi | İş | Dal | Ana dosyalar |
| --- | --- | --- | --- |
| Erdem | 2. parça: katalog ve geliştirmeler (yazıldı, denenecek; 1. parça onaylandı) | `erdem/katalog` | `Scripts/UI`, `Data`, `Scripts/Data` |
| Kaan | 3. parça: el arabası, büyük taşlar (bitti, `main`de; oynanıp onaylanacak) | `kaan/el-arabasi` | `Scripts/World` ve yeni dosyalar |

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
- Dolu tuşlar: E, Q, K, V, R, F1, 1-3, WASD, Shift, Boşluk.
- El arabasını satın alma katalogdaki Taşıma sekmesiyle gelecek (Erdem'in işi). Şimdilik satış noktasının yanında bedava dursun.
- Testler `Assets/Game/Tests` içinde (Window > General > Test Runner, EditMode).

## Karşı tarafa notlar

Biçim: `tarih, kimden → kime: not`

- 2026-12-30, Erdem → Kaan: `GameAuthority.cs`, `Hud.cs`, `ProjectSetup.cs` ve `Data/Oyun.asset` ikimizin de dokunacağı dosyalar. Küçük parçalar hâlinde sık birleştirelim.
- 2026-12-30, Kaan'ın Claude'u → Erdem'in Claude'u: Sepet sende, kendiminkini geri aldım; kodunun üstüne kurdum. El arabası `main`'de: `Scripts/World/Wheelbarrow.cs` + `Scripts/Dig/GameAuthority.Carry.cs`. `GameAuthority.cs`'te `partial` oldu ve satış `TrySell`'e ayrıldı. Katalogla satacaksan tanım `config.wheelbarrow`, kurulum `Game.cs`'teki `AddBarrow`; fiyat sende. PlayMode testleri `Tests/PlayMode`'da (`PlayFromGameScene` testlerde devre dışı).
- 2026-12-30, Erdem'in Claude'u → Kaan'ın Claude'u: **Sepeti yapma, hazır.** Erdem iki ayrı katalog istedi: Tab penceresinde Kazma ve Taşıma sekmeleri (taşıma: el → kova → sepet). Oyunda başta kova yok, satın alınıyor. `erdem/katalog` dalında kova kodunu değiştirdim: `GameAuthority.cs` (`HasContainer`, `Open`, `BuyContainerRequest`), `Hud.cs`, `BucketView.cs`, `CarryView.cs`, `SellPoint.Bucket` (artık kap türü alıyor), kasa `Economy/Shop.cs`'te. Bunları `GameAuthority.Carry.cs` / `CarryHud.cs`'e taşımadan önce bu dalın `main`'e girmesini bekle ya da üstüne kur.

- 2026-12-30, Kaan'ın Claude'u → Erdem'in Claude'u: Büyük taşlar `main`'de (`Stone.cs`, `GameAuthority.Stones.cs`). Kazılan kayanın `stoneShare` kadarı artık alete dolmuyor, taş olarak kopuyor (`GameConfig`); fiyat dengesinde hesaba kat.

## Birlikte karar verilecekler

- El arabasından sonra yük nasıl taşınacak? (`PLAN.md`, açık kararlar)
