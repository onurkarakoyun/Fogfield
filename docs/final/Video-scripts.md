# Video çekim senaryoları

Kural (PDF): A ve B her biri 3–5 dakika. İki gerçek bilgisayar yan yana görünsün.
Sıra: bağlan → senkron → reddedilen hile → 150 ms testi → zayıf nokta. Ayrıca 1 dakikalık trailer.

Hazırlık: iki PC aynı Wi-Fi'da. İkisinde de `Builds/Game` olsun. Dedicated için ayrıca `Builds/Server`.
Windows güvenlik duvarı sorarsa "İzin ver" (özel ağ). Ekran kaydı: OBS veya telefonla iki ekranı birlikte çek.
Sol üstteki ağ paneli (F1) açık kalsın; hocaya RTT ve rolü o gösteriyor.

## Video A — Dedicated server (branch `dedicated`), ~4 dk

| Süre | Ekranda | Söyle |
|---|---|---|
| 0:00–0:30 | PC1'de `StartServer.bat`, konsol: "listening on 0.0.0.0:7790" | "Bu ayrı sunucu programı. Grafik yok, oyuncu değil. Tüm kararları o veriyor." |
| 0:30–1:15 | `ipconfig` ile IP. PC1 ve PC2'de oyun açılır, `IP:7790` yazıp katılır, maç başlar | "İki client IP:port ile bağlanıyor. İki kişi olunca sunucu maçı başlatıyor." |
| 1:15–2:00 | Zar at, piyonu oynat; iki ekranda aynı anda aynı şey | "Zarı sunucu atıyor, hamleyi sunucu onaylıyor, iki ekrana da aynı sonuç gidiyor." |
| 2:00–2:30 | PC2'yi kapat, sonra tekrar aç ve katıl. Tahta, puanlar, sıra aynen geri gelir | "Sonradan giren oyuncu koltuğunu geri alıyor ve sunucudan oyunun tam halini alıyor." |
| 2:30–3:10 | Sıra sendeyken **F9**: kırmızı "Geçersiz hamle: … 3 adım uzakta" mesajı, piyon kımıldamaz. Sonra **Shift+F9**: "Yetkisiz istek". **F8**: "puanı sadece sunucu değiştirebilir" | "Client 3 kare zıplamak istedi; sunucu reddetti. Client sadece istek gönderir." |
| 3:10–3:50 | **F10**: panelde RTT ~10 ms'den ~170 ms'ye çıkar. Bir hamle yap, "son onay" süresi uzar | "150 ms gecikme ekledik. Bunu sadece sırası olan oyuncu, tıklama ile hareket arasında hissediyor. Tick hızını 30'dan 60'a çıkardık; mesajlar küçük." |
| 3:50–4:20 | Panel / kod | "Zayıf nokta: her client harita seed'ini biliyor, değiştirilmiş bir client sisin altını görebilir." |

## Video B — Listen server (branch `listen`), ~4 dk

| Süre | Ekranda | Söyle |
|---|---|---|
| 0:00–0:40 | PC1: Oda kur (Host). `ipconfig` ile IP | "Host'un oyunu aynı zamanda sunucu. Ayrı program yok." |
| 0:40–1:20 | PC2 `IP:7790` ile katılır, hazır, maç başlar | "Guest başka bilgisayardan IP ile bağlandı." |
| 1:20–2:00 | Birkaç hamle, iki ekran aynı | "Kararları host'un oyunu veriyor, sonucu ikisine de yolluyor." |
| 2:00–2:40 | Guest'te **F9**: reddedilir. Host'ta **F8**: +5 puan, iki ekranda da artar. Guest'te **F8**: reddedilir | "Bunu sadece host yapabilir; guest denediğinde reddediliyor." |
| 2:40–3:20 | Guest'te **F10**, RTT ~170 ms. Host panelinde RTT ~0 | "Host'un gecikmesi sıfır, guest'in değil. Sıra tabanlı oyunda bu sadece guest'in biraz beklemesi demek." |
| 3:20–3:50 | Host oyunu kapatır. Guest'te mesaj: "Host ile bağlantı koptu… maç bitti", ana menüye döner | "Host giderse sunucu da gider; maç biter." |
| 3:50–4:10 | — | "Zayıf nokta: hakem host. Host kendi oyununu değiştirip hile yapabilir." |

## Trailer — 1 dk

0–10 sn başlık ve sisli tahta · 10–30 sn iki ekranda oynanış · 30–45 sn reddedilen hile ve 150 ms paneli ·
45–60 sn "Dedicated + Listen, Unity 6 + FishNet" ve repo linki.
