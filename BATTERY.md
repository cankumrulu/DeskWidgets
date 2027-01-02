# Çevre birimi pilleri

Genel → Cihazlar ve pil üzerinden tarama, adlandırma, görünürlük, üst çubuk seçimi ve uyarı eşiği yönetilir. 0 uyarıyı kapatır. Üst çubuk seçimi mevcut Pil alanını kullanır. Aygıt güncel bir değer vermiyorsa bilgisayar piline dönülür. Cihazlar ve pil ekranında son görülen eski kayıt ayrı gösterilir. Yeniden tara önbelleği atlar.

Denetim merkezi ve zamanlanmış okuma ortak sonucu kullanır. Normal önbellek 90 saniye, üst çubuk seçiminin güncellemesi 2 dakika, arka plan uyarı kontrolü 5 dakikadır. Ek bir sürekli çalışan işlem yoktur. Pil geçmişi yalnızca bu oturumda en fazla 64 aygıt ve aygıt başına 96 örnekle tutulur. En az 30 dakika ve 5 puan düşüş varsa doğrusal tahmin yapılır. Şarj, seviye artışı veya 25 dakikadan uzun boşluk tahmini sıfırlar. Tahmin bir garanti değildir.

Tanılamada yalnızca USB üretici ve ürün kodları, HID sayfası, kullanım kodu ve rapor boyları vardır. Tanılama metni pencereden seçilebilir. Otomatik paylaşılmaz. Yeni model için metinle birlikte ürünün tam modelini, bağlantı türünü ve üretici uygulamasında görünen değeri belirtin.

## Doğrulama matrisi

Gerçek donanımda doğrulanan iki okuma Razer Viper V3 HyperSpeed (1532/00B8) ve BlackShark V2 HS 2.4 (1532/0565). Fare uyandırıldığında yeniden ölçüm alındı. Aşağıdaki diğer okuyucular deneysel olup marka genelinde uyumluluk anlamına gelmez.

| Aile | Okuma kapsamı ve sınırlamalar |
| --- | --- |
| Windows, standart HID ve Bluetooth LE | Windows pil özelliği, HID Battery Strength ve doluluk, bağlı ve eşleştirilmiş cihazda okunabilir GATT Battery Level |
| Logitech | 20 bayt HID++ 2.0, 1–6 alıcı yuvası, 1004, 1000, 1001 ve 1F20. Gerilim dönüşümü yaklaşık. Centurion 51 raporu, 0003 köprüsü ve 0104 özelliği |
| SteelSeries | Arctis Nova 5, 5X ve belirli 7 ailesi. Eski alıcıların kademeleri yaklaşık gösterilir |
| HyperX | Cloud II Wireless HP 03F0/0696 ve 018B |
| Corsair | Virtuoso XT ve SE için FF42 sayfası. iCUE gerektirmeyen sorgu |
| Sony | DualSense, Edge ve DualShock 4 tam USB/BT giriş raporları, yaklaşık seviye. Gelişmiş moda geçiş zorlanmaz |
| XInput | Kablosuz kollar için dört kademe, yüzde yok |
| 8BitDo ve Flydigi | DInput 6000, 6001, 6012 genişletilmiş raporları ve Flydigi 2501, 2502, 2401 alıcıları |
| ATK, VXE, Pulsar, Kysona | 373B veya 3554, FF02/0002 ve 17 baytlık ortak protokol. Aynı marka içindeki diğer protokoller kapsam dışı |
| Glorious | Belirli Model O ve D alıcıları, 65 bayt özellik raporu |
| ASUS ROG, MSI, Redragon | Bazı Azoth, Falchion, Strix, Gladius, Chakram, VERSA 300 Elite, GM31 ve 320F/226F alıcıları |
| JBL, Jabra | Belirli Quantum USB alıcıları ve seçili Link alıcıları |
| Galaxy Buds | İsteğe bağlı RFCOMM durum mesajları. Bağlantı başka uygulamadaysa sonuç gelmeyebilir |
| AirPods | İsteğe bağlı BLE reklamı, bağlı cihaz adresi birebir eşleşirse. Gizli veya rastgele adresle eşleşme garanti edilmez. Kutu yalnızca bildirilirse görünür |
| Rampage ve diğer modeller | Windows veya standart HID/GATT bildirimi varsa. Özel protokol doğrulanmadı |

Kulaklık ayrıntıları varsayılan olarak kapalıdır. Başka cihazların yakındaki reklamları isim benzerliğiyle eşleştirilmez. Şarj bilgisi yalnızca desteklenen raporlarda mevcuttur. Aynı adla raporlanan aynı model cihazlar bazı bağlantılarda birleşebilir. Pil seviyesi bilinmiyorsa boş değer üretilemez.

## Teknik kaynaklar

Üçüncü taraf uygulama veya sürücü pakete eklenmedi. Aşağıdaki sürümlerdeki protokol alanları ve model tabloları karşılaştırıldı.

- [PeripheralBatteryMonitor](https://github.com/o0Zz/PeripheralBatteryMonitor/tree/ec8903a64347a0fb89f9fbe9c7b2bc2498b882ef/src/PeripheralBatteryMonitor.Core/Providers)
- [TaskbarLogiBattery](https://github.com/batuhanbecel/TaskbarLogiBattery/tree/f3883064aa8e4254efc3c8605b20ee9e66420940/src)
- [HeadsetControl](https://github.com/Sapd/HeadsetControl/tree/8607b295be4866fd8b7c1dc2993a82a1eef2d780/lib/devices)
- [Wireless Device Battery Monitor](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/tree/c46ba83205b33097d26b7e22fb43f7fad679c5ec/src/drivers)

Test uygulamasında parametresiz protokol örnekleri, --peripheral-check ile yerel ölçüm ve --peripheral-ui ile kaydetmeyen pencere kontrolü çalışır.
