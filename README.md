# YMH219-FaceRecognition — OpenCV ile Yüz Algılama ve Tanıma Uygulaması

**Öğrenci Adı-Soyadı:** Amine Ceren Yiğit  
**Öğrenci Numarası:** 250541048  
**Ders:** Nesne Tabanlı Programlama (YMH 219)  
**GitHub:** [aminecyigit-bot](https://github.com/aminecyigit-bot)

---

## 1. Proje Adı ve Kısa Açıklama
**YMH219-FaceRecognition**, C# Windows Forms ve OpenCV (`OpenCvSharp4`) kullanarak canlı kamera akışından veya yerel görüntü dosyalarından yüz tespiti yapan, tespit edilen yüzleri dikdörtgen çerçeve ile işaretleyen ve kullanıcının oluşturduğu yerel gönüllü örnek kümesi üzerinde **LBPH (Local Binary Patterns Histograms)** algoritmasıyla yüz tanıma ve güven skoru hesaplaması gerçekleştiren masaüstü uygulamasıdır.

---

## 2. Kullanılan Teknoloji / NuGet Paketleri
* **Programlama Dili ve Çatı:** C# / .NET Windows Forms (WinForms — `x64` hedef platformu)
* **Görüntü İşleme ve Bilgisayarlı Görü:** `OpenCvSharp4`, `OpenCvSharp4.Windows`, `OpenCvSharp4.Extensions`
* **Yüz Algılama Modeli:** OpenCV Haar Cascade (`haarcascade_frontalface_default.xml`)
* **Yüz Tanıma Modeli:** `OpenCvSharp.Face.LBPHFaceRecognizer`
* **Geliştirme Ortamı:** Visual Studio & Git/GitHub

---

## 3. Uygulamanın Temel Özellikleri
* **Kamera ve Görüntü Dosyası Analizi:** Canlı webcam akışı (**Kamerayı Başlat / Durdur**) veya yerel görüntü dosyaları (`.jpg`, `.png`, `.bmp`) üzerinden gerçek zamanlı yüz tespiti ve tanıma yapılır.
* **Dinamik Ölçekli Yüz Algılama ve Çoklu Yüz Desteği:** Görüntü çözünürlüğüne orantılı minimum yüz boyutu filtresi sayesinde yanlış pozitifler engellenir ve aynı karedeki birden fazla yüz ayrı ayrı işaretlenir.
* **Yerel Veri Seti ve Eğitim Yönetimi:** Uygulama içinden **Kameradan Ekle** veya **Dosyadan Ekle** seçenekleriyle en az 2 farklı gönüllü kişi sınıfı oluşturulabilir; kayıtlı kişi etiketleri tek tek yeniden adlandırılabilir (`Etiket Değiştir`), tekil olarak silinebilir (`Seçiliyi Sil`) veya tüm veri seti sıfırlanabilir.
* **Güven Skoru ve Görsel Etiketleme:** Tanınan yüzlerin üzerinde kişi etiketi ve yüzde cinsinden güven skoru (`%`) hem görüntü karesi üzerinde hem de sağ alttaki sonuç listesinde gösterilir.
* **Algılanan Yüzleri Klasöre Kaydetme:** İsteğe bağlı olarak tespit edilen yüz bölgeleri kırpılarak `DetectedFaces/` klasörüne kaydedilebilir.
* **Hata Yönetimi:** Kamera cihazı bulunamadığında, başka bir uygulama tarafından kullanıldığında veya Haar Cascade XML model dosyası eksik olduğunda uygulama çökmeden kullanıcıyı bilgilendirir.

---

## 4. Kurulum ve Çalıştırma Adımları
1. Depoyu bilgisayarınıza klonlayın:
   ```bash
   git clone [https://github.com/aminecyigit-bot/YMH219-FaceRecognition.git](https://github.com/aminecyigit-bot/YMH219-FaceRecognition.git)