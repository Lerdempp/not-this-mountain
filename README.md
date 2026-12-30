# Bu Dağda Yok

1-4 kişilik, birinci şahıs, komik co-op kazı oyunu. Oyunun tamamı ve yapılacaklar listesi `PLAN.md`'de, çalışma kuralları `CLAUDE.md`'dedir.

## Kurulum

1. Git ve Unity Hub'ı kur.
2. Unity Hub'dan **6000.7.0f1** sürümünü kur. Sürüm aynı olmalı, yoksa proje dosyaları değişir.
3. `git clone https://github.com/Lerdempp/not-this-mountain.git`
4. Unity Hub'da **Add** ile klonlanan klasörü ekle ve aç. İlk açılış birkaç dakika sürer.
5. **Play**'e bas; oyun sahnesi (`Assets/Game/Kazma.unity`) kendiliğinden açılır.

## Tuşlar

WASD yürü, Shift koş, Boşluk zıpla, sol tık kaz, E boşalt / al / sat, Q kovayı koy, 1-3 alet, R sıfırla, F1 ölçümler.

## Birlikte çalışma

- İşe başlamadan `git pull` yap.
- Her iş için ayrı dal aç: `git switch -c isim/yapilan-is`. Bitince GitHub'da pull request ile `main`'e al.
- Aynı sahneyi ya da aynı ScriptableObject dosyasını aynı anda iki kişi değiştirmesin; çakışmayı elle çözmek zordur.
- Unity'de eklenen her dosyanın `.meta` dosyasını da commit et.
- Dosya taşıma ve ad değiştirmeyi Unity içinden yap.
- Aynı anda tek aşama yapılır. Kimin hangi maddeyi aldığını baştan konuşun.

## Kayıt

Oyun dakikada bir ve çıkışta kendiliğinden kaydeder: `%USERPROFILE%\AppData\LocalLow\BuDagdaYok\Bu Dagda Yok\kayit.bdy` (önceki hâli `.yedek`). `R` ve `V` her şeyi sıfırlar; sıfırlamadan önceki hâl `kayit.bdy.sifirlama-oncesi` dosyasında kalır. Geri almak için oyunu kapatıp onu `kayit.bdy` adıyla kopyala.
