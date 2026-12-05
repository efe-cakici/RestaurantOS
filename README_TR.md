
<h1 align="center">RestaurantOS</h1>

<p align="center">
  <strong>Restoran Yönetimi ve Simülasyon Sistemi</strong>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Version-1.0.0-C99A60">
  <img src="https://img.shields.io/badge/C%23-WPF-512BD4">
  <img src="https://img.shields.io/badge/.NET-10-512BD4">
  <img src="https://img.shields.io/badge/Database-SQLite-003B57">
  <img src="https://img.shields.io/badge/Platform-Windows_x64-0078D4">
</p>

<p align="center">
  <a href="README.md">English</a> |
  <strong>Türkçe</strong>
</p>

<p align="center">
  <img src="docs/screenshots/floorplan.png" width="100%" alt="RestaurantOS interaktif restoran görünümü">
</p>

<p align="center">
  <a href="https://github.com/efe-cakici/RestaurantOS/releases/tag/v1.0.0">
    <strong>RestaurantOS v1.0.0 İndir</strong>
  </a>
</p>

---

## Proje Hakkında

RestaurantOS, C#, WPF, .NET 10 ve SQLite teknolojileri
kullanılarak geliştirilmiş bir masaüstü restoran yönetimi
ve simülasyon uygulamasıdır.

Uygulama, interaktif 2.5D restoran ortamını sipariş
yönetimi, mutfak operasyonları, masa yaşam döngüsü
simülasyonu, menü yönetimi ve finansal analiz
sistemleriyle bir araya getirir.

Proje; masaüstü uygulama geliştirme, ilişkisel veritabanı
yönetimi, yazılım mimarisi, simülasyon mantığı ve
kullanıcı arayüzü tasarımı konularındaki yetkinlikleri
sergilemek amacıyla geliştirilmiştir.

## Temel Özellikler

- 13 masadan oluşan interaktif, iki katlı restoran.
- Dinamik müşteri, garson ve temizlik görevlisi animasyonları.
- Dört farklı masa durumu: Available, Preparing,
  Occupied ve Cleaning.
- Masa başına dört müşteriye kadar sipariş yönetimi.
- Dört farklı kategoride toplam 72 menü ürünü.
- Sıralı mutfak hazırlığı ve sipariş kuyruğu yönetimi.
- Normal (1x) ve hızlı (10x) hazırlık modları.
- Otomatik servis ve masa yaşam döngüsü yönetimi.
- Aktif ve yedek menü ürünlerinin yönetimi.
- Gelir, sipariş ve müşteri istatistikleri.
- Kalıcı yerel veri depolama.
- Veritabanı yedekleme, geri yükleme ve simülasyon sıfırlama.
- Tamamen çevrimdışı çalışan masaüstü uygulaması.

## Uygulama Görselleri

<table>
  <tr>
    <td width="50%" align="center">
      <strong>Sipariş Oluşturma</strong><br>
      <img src="docs/screenshots/new-order.png" width="100%">
    </td>
    <td width="50%" align="center">
      <strong>Mutfak Yönetimi</strong><br>
      <img src="docs/screenshots/kitchen.png" width="100%">
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <strong>Menü Yönetimi</strong><br>
      <img src="docs/screenshots/menu-management.png" width="100%">
    </td>
    <td width="50%" align="center">
      <strong>İstatistik ve Analiz</strong><br>
      <img src="docs/screenshots/analytics.png" width="100%">
    </td>
  </tr>
</table>

## Uygulama Modülleri

| Modül | Açıklama |
|---|---|
| New Order | Masa seçimi, müşteri yapılandırması ve kişi bazlı ürün seçimi |
| Floor Plan | İnteraktif restoran görünümü ve canlı masa durumu takibi |
| Kitchen | Hazırlık ilerlemesi, bekleyen siparişler ve servise hazır siparişler |
| Menu Management | Kategori bazlı aktif ve yedek ürün yönetimi |
| Analytics | Gelir grafikleri, sipariş ve müşteri istatistikleri, en çok satılan ürünler |
| Settings | Uygulama tercihleri, veritabanı yedekleme, geri yükleme ve sıfırlama |

## Kullanılan Teknolojiler

| Teknoloji | Kullanım Amacı |
|---|---|
| C# | Uygulama mantığı ve simülasyon sistemleri |
| WPF | Windows masaüstü uygulama altyapısı |
| XAML | Arayüz tasarımı ve veri bağlama |
| .NET 10 | Uygulama çalışma zamanı |
| SQLite | Gömülü ilişkisel veritabanı |
| Microsoft.Data.Sqlite | Veritabanı bağlantısı |
| Visual Studio Code | Geliştirme ortamı |

## Sistem Mimarisi

RestaurantOS; arayüz bileşenlerini, uygulama servislerini,
veri erişimini ve simülasyon mantığını birbirinden
ayıran modüler bir yapıya sahiptir.

    RestaurantOS/
    ├── Assets/       # Görsel kaynaklar
    ├── Controls/     # Özel arayüz kontrolleri
    ├── Data/         # Veritabanı ve başlangıç verileri
    ├── Models/       # Uygulama veri modelleri
    ├── Services/     # İş mantığı ve simülasyon servisleri
    ├── ViewModels/   # Arayüz ve durum yönetimi
    ├── Views/        # Uygulama ekranları
    └── docs/         # Dokümantasyon ve ekran görüntüleri

### Veritabanı Yönetimi

- Gömülü SQLite veritabanı.
- İlişkisel veri yapıları.
- Transaction tabanlı sipariş işlemleri.
- Otomatik veritabanı oluşturma.
- Veritabanı migrasyonları ve başlangıç verileri.
- Kalıcı simülasyon durumu.
- Yedekleme ve geri yükleme işlevleri.

## Simülasyon İşleyişi

    Sipariş Oluşturma
           ↓
    Mutfak Kuyruğu
           ↓
    Sipariş Hazırlığı
           ↓
    Servise Hazır
           ↓
    Garson Teslimatı
           ↓
    Masa Kullanımda
           ↓
    Masa Temizliği
           ↓
    Masa Kullanılabilir

Simülasyon; mutfak hazırlığını, garson teslimatını ve
masa yaşam döngüsünü koordineli şekilde yönetirken
sipariş ve restoran durumunu kalıcı olarak saklar.

## Test ve Doğrulama

Proje, geliştirme sürecinde otomatik ve manuel
testlerden geçirilmiştir.

| Test Kategorisi | Sonuç |
|---|---|
| Veritabanı bütünlüğü ve hesaplamalar | 11/11 başarılı |
| Sipariş ve mutfak operasyonları | 10/10 başarılı |
| Simülasyon dayanıklılığı ve veri kalıcılığı | 8/8 başarılı |

Yayın öncesi geliştirme sürecinde toplam 29 otomatik
test grubu başarıyla tamamlanmıştır.

Dayanıklılık testleri 390 oluşturulan siparişi,
eş zamanlı masa oturumlarını, uygulamanın yeniden
başlatılmasını ve 90 simülasyon gününü kapsamaktadır.

Bu sonuçlar geliştirme aşamasındaki doğrulamaları
temsil eder ve kapsamlı üretim ortamı garantisi vermez.

## İndirme ve Kurulum

### Sistem Gereksinimleri

- Desteklenen 64 bit Windows 10 veya Windows 11.
- Intel veya AMD x64 işlemci.
- Normal kullanım için ayrıca .NET SDK, SQL Server
  veya SQLite kurulumu gerekmez.

### Kurulum

1. Releases bölümünü açın.
2. RestaurantOS_v1.0.0_win-x64.zip dosyasını indirin.
3. ZIP arşivindeki tüm dosyaları ayıklayın.
4. RestaurantOS.exe dosyasına çift tıklayın.

RestaurantOS.exe ve Application klasörünü aynı
dizinde tutun.

Tam ekran modunu değiştirmek için F11 tuşuna basın.

Uygulamayı çalıştırmak için internet bağlantısı gerekmez.

### Yerel Veriler

Uygulama verileri otomatik olarak aşağıdaki
konumda saklanır:

`%LOCALAPPDATA%\RestaurantOS\`

Yeni Windows kullanıcıları sıfırdan bir
simülasyon ile başlar.

## Proje Durumu

**Sürüm:** 1.0.0

**Platform:** Windows x64

RestaurantOS eğitim ve portföy amaçlı bir projedir.
Gerçek bir ödeme veya satış noktası sistemi olarak
kullanılmak üzere tasarlanmamıştır.

Ekran görüntülerindeki veriler simülasyon verileridir.
Uygulamada yapay zekâ ile üretilen görsel varlıklar
kullanılmıştır.

## Lisans

RestaurantOS, özel Kişisel Kullanım ve Kaynak Kodu
İnceleme Lisansı kapsamında dağıtılmaktadır.

Kişisel, ticari olmayan kullanım ve kaynak kodu
incelemesine lisans koşulları kapsamında izin verilir.

Ayrıntılar için [LICENSE.txt](LICENSE.txt) dosyasına bakınız.

Üçüncü taraf bileşenler kendi lisanslarına tabidir.

---

<p align="center">
  <strong>RestaurantOS</strong><br>
  Masaüstü Uygulama Geliştirme · Veritabanı Yönetimi · Simülasyon
</p>
