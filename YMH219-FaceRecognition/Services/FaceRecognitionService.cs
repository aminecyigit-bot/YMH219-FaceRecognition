using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCvSharp;
using OpenCvSharp.Face;
using YMH219_FaceRecognition.Models;

namespace YMH219_FaceRecognition.Services
{
    public class FaceRecognitionService : IDisposable
    {
        private CascadeClassifier? _faceCascade;
        private LBPHFaceRecognizer? _recognizer;

        private readonly string _cascadePath;
        private readonly string _datasetDir;
        private readonly string _detectedFacesDir;

        private readonly Dictionary<int, string> _labelToName = new();
        private readonly Dictionary<string, int> _nameToLabel = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<FaceTrainingSample> _samples = new();

        public bool IsCascadeLoaded => _faceCascade != null && !_faceCascade.Empty();
        public bool IsModelTrained { get; private set; }
        public int DistinctPersonCount => _nameToLabel.Count;
        public int TotalSampleCount => _samples.Count;
        public string DetectedFacesDirectory => _detectedFacesDir;

        public double RecognitionThreshold { get; set; } = 85.0;

        public FaceRecognitionService()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _cascadePath = Path.Combine(baseDir, "Models", "haarcascade_frontalface_default.xml");
            _datasetDir = Path.Combine(baseDir, "TrainingDataset");
            _detectedFacesDir = Path.Combine(baseDir, "DetectedFaces");

            Directory.CreateDirectory(_datasetDir);
            Directory.CreateDirectory(_detectedFacesDir);
        }

        public (bool Success, string Message) InitializeCascade()
        {
            try
            {
                if (!File.Exists(_cascadePath))
                {
                    return (false, $"Haar Cascade model dosyası bulunamadı:\n{_cascadePath}");
                }

                _faceCascade?.Dispose();
                _faceCascade = new CascadeClassifier(_cascadePath);

                if (_faceCascade.Empty())
                {
                    return (false, "Haar Cascade XML dosyası bozuk veya yüklenemedi.");
                }

                return (true, "Haar Cascade yüz algılama modeli başarıyla yüklendi.");
            }
            catch (Exception ex)
            {
                return (false, $"Model yükleme hatası: {ex.Message}");
            }
        }

        public (bool Success, string Message) LoadDatasetAndTrain()
        {
            _samples.Clear();
            _labelToName.Clear();
            _nameToLabel.Clear();
            IsModelTrained = false;
            _recognizer?.Dispose();
            _recognizer = null;

            if (!Directory.Exists(_datasetDir))
                return (true, "Yerel eğitim veri seti klasörü hazır (henüz örnek eklenmedi).");

            var personDirs = Directory.GetDirectories(_datasetDir);
            int nextId = 1;

            foreach (var dir in personDirs)
            {
                string personName = Path.GetFileName(dir);
                var imageFiles = Directory.GetFiles(dir, "*.png")
                    .Concat(Directory.GetFiles(dir, "*.jpg"))
                    .ToList();

                if (imageFiles.Count == 0) continue;

                _nameToLabel[personName] = nextId;
                _labelToName[nextId] = personName;

                foreach (var imgPath in imageFiles)
                {
                    _samples.Add(new FaceTrainingSample
                    {
                        LabelId = nextId,
                        PersonName = personName,
                        ImagePath = imgPath,
                        AddedAt = File.GetCreationTime(imgPath)
                    });
                }

                nextId++;
            }

            if (_samples.Count > 0)
            {
                return TrainModel();
            }

            return (true, "Eğitim veri seti boş. En az 2 gönüllü kişi örneği ekleyerek modeli eğitebilirsiniz.");
        }

        public (bool Success, string Message) AddTrainingSample(Mat frame, string personName)
        {
            if (!IsCascadeLoaded)
                return (false, "Yüz algılama modeli yüklü değil.");

            if (string.IsNullOrWhiteSpace(personName))
                return (false, "Lütfen kişi adı/etiketi girin.");

            string cleanName = string.Join("_", personName.Trim().Split(Path.GetInvalidFileNameChars()));
            var faces = DetectRawFaces(frame);

            if (faces.Length == 0)
                return (false, "Görüntüde yeterli büyüklükte bir yüz algılanamadı. Lütfen daha net bir yüz fotoğrafı kullanın.");

            // En büyük yüz bölgesini seç
            Rect primaryFace = faces.OrderByDescending(r => r.Width * r.Height).First();

            using Mat gray = new();
            Cv2.CvtColor(frame, gray, ColorConversionCodes.BGR2GRAY);
            Cv2.EqualizeHist(gray, gray);

            using Mat croppedFace = new(gray, primaryFace);
            using Mat resizedFace = new();
            Cv2.Resize(croppedFace, resizedFace, new OpenCvSharp.Size(150, 150));

            string personFolder = Path.Combine(_datasetDir, cleanName);
            Directory.CreateDirectory(personFolder);

            string fileName = $"{cleanName}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
            string fullPath = Path.Combine(personFolder, fileName);
            Cv2.ImWrite(fullPath, resizedFace);

            return LoadDatasetAndTrain();
        }

        /// <summary>
        /// Seçili kişi etiketini yeniden adlandırır ve modeli günceller.
        /// </summary>
        public (bool Success, string Message) RenamePerson(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName))
                return (false, "Eski ve yeni kişi etiketi boş olamaz.");

            string cleanNewName = string.Join("_", newName.Trim().Split(Path.GetInvalidFileNameChars()));
            if (oldName.Equals(cleanNewName, StringComparison.OrdinalIgnoreCase))
                return (false, "Yeni etiket mevcut etiketle aynı.");

            string oldDir = Path.Combine(_datasetDir, oldName);
            string newDir = Path.Combine(_datasetDir, cleanNewName);

            if (!Directory.Exists(oldDir))
                return (false, $"'{oldName}' klasörü bulunamadı.");

            try
            {
                if (Directory.Exists(newDir))
                {
                    // Hedef etiket zaten varsa dosyaları onun içine birleştir
                    foreach (var file in Directory.GetFiles(oldDir))
                    {
                        string destFile = Path.Combine(newDir, $"{cleanNewName}_{Guid.NewGuid():N}.png");
                        File.Move(file, destFile);
                    }
                    Directory.Delete(oldDir, true);
                }
                else
                {
                    Directory.Move(oldDir, newDir);
                }

                var trainRes = LoadDatasetAndTrain();
                return (true, $"'{oldName}' etiketi '{cleanNewName}' olarak güncellendi. {trainRes.Message}");
            }
            catch (Exception ex)
            {
                return (false, $"Etiket değiştirme hatası: {ex.Message}");
            }
        }

        /// <summary>
        /// Seçili tek bir kişi sınıfını ve tüm örneklerini siler, modeli yeniden eğitir.
        /// </summary>
        public (bool Success, string Message) DeletePerson(string personName)
        {
            if (string.IsNullOrWhiteSpace(personName))
                return (false, "Silinecek kişi seçilmedi.");

            string personDir = Path.Combine(_datasetDir, personName);
            try
            {
                if (Directory.Exists(personDir))
                {
                    Directory.Delete(personDir, true);
                }

                var trainRes = LoadDatasetAndTrain();
                return (true, $"'{personName}' kişisi eğitim kümesinden silindi. {trainRes.Message}");
            }
            catch (Exception ex)
            {
                return (false, $"Kişi silme hatası: {ex.Message}");
            }
        }

        public (bool Success, string Message) TrainModel()
        {
            if (_samples.Count == 0)
            {
                IsModelTrained = false;
                _recognizer?.Dispose();
                _recognizer = null;
                return (false, "Eğitim için en az 1 örnek gereklidir.");
            }

            try
            {
                List<Mat> images = new();
                List<int> labels = new();

                foreach (var sample in _samples)
                {
                    if (!File.Exists(sample.ImagePath)) continue;

                    Mat img = Cv2.ImRead(sample.ImagePath, ImreadModes.Grayscale);
                    if (img.Empty()) continue;

                    Cv2.Resize(img, img, new OpenCvSharp.Size(150, 150));
                    images.Add(img);
                    labels.Add(sample.LabelId);
                }

                if (images.Count == 0)
                    return (false, "Geçerli eğitim görüntüsü okunamadı.");

                _recognizer?.Dispose();
                _recognizer = LBPHFaceRecognizer.Create(radius: 1, neighbors: 8, gridX: 8, gridY: 8, threshold: RecognitionThreshold);
                _recognizer.Train(images, labels);

                foreach (var img in images) img.Dispose();

                IsModelTrained = true;
                string statusNote = DistinctPersonCount < 2
                    ? $"1 kişi ({TotalSampleCount} örnek) kayıtlı — Tanıma için 2. kişiyi ekleyin."
                    : $"Aktif Model: {DistinctPersonCount} farklı kişi ({TotalSampleCount} örnek) eğitildi.";

                return (true, statusNote);
            }
            catch (Exception ex)
            {
                IsModelTrained = false;
                return (false, $"LBPH model eğitim hatası: {ex.Message}");
            }
        }

        public List<FaceDetectionResult> DetectAndRecognize(Mat frame, bool saveCroppedFaces = false)
        {
            var results = new List<FaceDetectionResult>();
            if (!IsCascadeLoaded || frame.Empty()) return results;

            Rect[] faces = DetectRawFaces(frame);
            if (faces.Length == 0) return results;

            using Mat gray = new();
            Cv2.CvtColor(frame, gray, ColorConversionCodes.BGR2GRAY);
            Cv2.EqualizeHist(gray, gray);

            // Çizgi kalınlığını görüntü çözünürlüğüne göre orantılı ayarla (yüksek çözünürlükte ince kalmaması için)
            int thickness = Math.Max(2, Math.Min(frame.Width, frame.Height) / 220);
            double fontScale = Math.Max(0.65, Math.Min(frame.Width, frame.Height) / 700.0);

            foreach (var rect in faces)
            {
                var item = new FaceDetectionResult { BoundingBox = rect };

                using Mat faceRoi = new(gray, rect);
                using Mat resizedRoi = new();
                Cv2.Resize(faceRoi, resizedRoi, new OpenCvSharp.Size(150, 150));

                if (IsModelTrained && _recognizer != null)
                {
                    _recognizer.Predict(resizedRoi, out int predictedLabel, out double confidenceDistance);
                    item.RawDistance = confidenceDistance;

                    // LBPH mesafesini dengeli yüzdeye dönüştür (0 mesafe ~ %98, eşik sınırı ~ %50)
                    double rawPercent = (1.0 - (confidenceDistance / 140.0)) * 100.0;
                    item.ConfidencePercent = Math.Max(10.0, Math.Min(98.5, rawPercent));

                    if (predictedLabel != -1 && confidenceDistance <= RecognitionThreshold &&
                        _labelToName.TryGetValue(predictedLabel, out string? personName))
                    {
                        item.IsRecognized = true;
                        item.Label = personName;
                    }
                    else
                    {
                        item.IsRecognized = false;
                        item.Label = "Bilinmeyen";
                    }
                }
                else
                {
                    item.IsRecognized = false;
                    item.Label = "Algılanan Yüz";
                    item.ConfidencePercent = 0;
                }

                if (saveCroppedFaces)
                {
                    using Mat colorFace = new(frame, rect);
                    string safeLabel = item.IsRecognized ? item.Label : "Yuz";
                    string outPath = Path.Combine(_detectedFacesDir, $"{safeLabel}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
                    Cv2.ImWrite(outPath, colorFace);
                }

                Scalar boxColor = item.IsRecognized
                    ? new Scalar(34, 197, 94)
                    : new Scalar(37, 99, 235);

                Cv2.Rectangle(frame, rect, boxColor, thickness);

                string bannerText = item.IsRecognized
                    ? $"{item.Label} (%{item.ConfidencePercent:F1})"
                    : item.Label;

                int bannerHeight = (int)(34 * fontScale);
                int labelY = Math.Max(bannerHeight + 4, rect.Y - 6);
                int bannerWidth = Math.Max(rect.Width, (int)(bannerText.Length * 14 * fontScale));

                Cv2.Rectangle(frame,
                    new OpenCvSharp.Point(rect.X, labelY - bannerHeight),
                    new OpenCvSharp.Point(rect.X + bannerWidth, labelY + 4),
                    boxColor, Cv2.FILLED);

                Cv2.PutText(frame, bannerText,
                    new OpenCvSharp.Point(rect.X + 6, labelY - 6),
                    HersheyFonts.HersheySimplex, fontScale, Scalar.White, thickness);

                results.Add(item);
            }

            return results;
        }

        private Rect[] DetectRawFaces(Mat frame)
        {
            if (_faceCascade == null || _faceCascade.Empty())
                return Array.Empty<Rect>();

            using Mat gray = new();
            Cv2.CvtColor(frame, gray, ColorConversionCodes.BGR2GRAY);
            Cv2.EqualizeHist(gray, gray);

            // Ceket düğmesi gibi küçük desenlerin yanlışlıkla yüz sanılmasını önlemek için
            // minimum yüz boyutunu görüntü kısa kenarının %16'sı olarak dinamik belirle
            int minDim = Math.Max(70, Math.Min(frame.Width, frame.Height) / 6);

            return _faceCascade.DetectMultiScale(
                image: gray,
                scaleFactor: 1.15,
                minNeighbors: 7,
                flags: HaarDetectionTypes.ScaleImage,
                minSize: new OpenCvSharp.Size(minDim, minDim));
        }

        public Dictionary<string, int> GetPersonStatistics()
        {
            return _samples
                .GroupBy(s => s.PersonName)
                .ToDictionary(g => g.Key, g => g.Count());
        }

        public void ClearDataset()
        {
            _samples.Clear();
            _labelToName.Clear();
            _nameToLabel.Clear();
            IsModelTrained = false;
            _recognizer?.Dispose();
            _recognizer = null;

            if (Directory.Exists(_datasetDir))
            {
                foreach (var dir in Directory.GetDirectories(_datasetDir))
                {
                    try { Directory.Delete(dir, true); } catch { }
                }
            }
        }

        public void Dispose()
        {
            _faceCascade?.Dispose();
            _recognizer?.Dispose();
        }
    }
}