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

        public double RecognitionThreshold { get; set; } = 82.0;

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
                    return (false, "Haar Cascade XML dosyası bozuk veya yüklenemedi.");

                return (true, "Haar Cascade yüz algılama modeli yüklendi.");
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

            if (!Directory.Exists(_datasetDir))
                return (true, "Yerel eğitim veri seti hazır (henüz örnek eklenmedi).");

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
                return TrainModel();

            return (true, "Eğitim veri seti boş. En az 2 gönüllü kişi örneği ekleyerek modeli eğitin.");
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
                return (false, "Görüntüde yüz algılanamadı. Lütfen daha aydınlık ve karşıdan bir fotoğraf deneyin.");

            Rect primaryFace = faces.OrderByDescending(r => r.Width * r.Height).First();

            using Mat gray = new();
            Cv2.CvtColor(frame, gray, ColorConversionCodes.BGR2GRAY);
            Cv2.EqualizeHist(gray, gray);

            using Mat croppedFace = new(gray, primaryFace);
            using Mat resizedFace = new();
            Cv2.Resize(croppedFace, resizedFace, new OpenCvSharp.Size(160, 160));

            string personFolder = Path.Combine(_datasetDir, cleanName);
            Directory.CreateDirectory(personFolder);

            string fileName = $"{cleanName}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
            string fullPath = Path.Combine(personFolder, fileName);
            Cv2.ImWrite(fullPath, resizedFace);

            if (!_nameToLabel.TryGetValue(cleanName, out int labelId))
            {
                labelId = _labelToName.Count == 0 ? 1 : _labelToName.Keys.Max() + 1;
                _nameToLabel[cleanName] = labelId;
                _labelToName[labelId] = cleanName;
            }

            _samples.Add(new FaceTrainingSample
            {
                LabelId = labelId,
                PersonName = cleanName,
                ImagePath = fullPath,
                AddedAt = DateTime.Now
            });

            var trainResult = TrainModel();
            if (!trainResult.Success)
                return trainResult;

            return (true, $"'{cleanName}' etiketi için yüz örneği eklendi. Kişi: {DistinctPersonCount}, Toplam Örnek: {TotalSampleCount}");
        }

        public (bool Success, string Message) TrainModel()
        {
            if (_samples.Count == 0)
            {
                _recognizer?.Dispose();
                _recognizer = null;
                IsModelTrained = false;
                return (true, "Eğitim veri seti boş.");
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

                    Cv2.Resize(img, img, new OpenCvSharp.Size(160, 160));
                    images.Add(img);
                    labels.Add(sample.LabelId);
                }

                if (images.Count == 0)
                {
                    IsModelTrained = false;
                    return (false, "Geçerli eğitim görüntüsü okunamadı.");
                }

                _recognizer?.Dispose();
                _recognizer = LBPHFaceRecognizer.Create(radius: 1, neighbors: 8, gridX: 8, gridY: 8, threshold: RecognitionThreshold);
                _recognizer.Train(images, labels);

                foreach (var img in images) img.Dispose();

                IsModelTrained = true;
                string statusNote = DistinctPersonCount < 2
                    ? $"1 kişi ({TotalSampleCount} örnek) eklendi. Tanıma için 2. kişiyi de ekleyin."
                    : $"Model {DistinctPersonCount} farklı kişi ({TotalSampleCount} örnek) ile eğitildi.";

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

            // Yazı ve çizgi kalınlığını yüksek çözünürlüklü fotoğraflara göre ölçekle
            double fontScale = Math.Max(0.65, frame.Width / 900.0);
            int thickness = Math.Max(2, (int)(frame.Width / 450.0));

            foreach (var rect in faces)
            {
                var item = new FaceDetectionResult { BoundingBox = rect };

                using Mat faceRoi = new(gray, rect);
                using Mat resizedRoi = new();
                Cv2.Resize(faceRoi, resizedRoi, new OpenCvSharp.Size(160, 160));

                if (IsModelTrained && _recognizer != null && DistinctPersonCount >= 2)
                {
                    _recognizer.Predict(resizedRoi, out int predictedLabel, out double confidenceDistance);
                    item.RawDistance = confidenceDistance;

                    // Gerçekçi güven skoru hesabı
                    double scorePercent = Math.Max(0, Math.Min(99.5, (1.0 - (confidenceDistance / 115.0)) * 100.0));
                    item.ConfidencePercent = scorePercent;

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
                else if (IsModelTrained && DistinctPersonCount == 1)
                {
                    item.IsRecognized = false;
                    item.Label = "2. Kişi Bekleniyor";
                    item.ConfidencePercent = 0;
                }
                else
                {
                    item.IsRecognized = false;
                    item.Label = "Yüz Algılandı";
                    item.ConfidencePercent = 0;
                }

                if (saveCroppedFaces)
                {
                    using Mat colorFace = new(frame, rect);
                    string safeLabel = item.IsRecognized ? item.Label : "Algilanan";
                    string outPath = Path.Combine(_detectedFacesDir, $"{safeLabel}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
                    Cv2.ImWrite(outPath, colorFace);
                }

                Scalar boxColor = item.IsRecognized
                    ? new Scalar(34, 197, 94)
                    : new Scalar(37, 99, 235);

                Cv2.Rectangle(frame, rect, boxColor, thickness + 1);

                string bannerText = item.IsRecognized
                    ? $"{item.Label} (%{item.ConfidencePercent:F1})"
                    : item.Label;

                int bannerHeight = (int)(32 * fontScale);
                int labelY = Math.Max(bannerHeight + 4, rect.Y);
                int bannerWidth = Math.Max(rect.Width, (int)(bannerText.Length * 13 * fontScale));

                Cv2.Rectangle(frame,
                    new OpenCvSharp.Point(rect.X, labelY - bannerHeight),
                    new OpenCvSharp.Point(rect.X + bannerWidth, labelY),
                    boxColor, Cv2.FILLED);

                Cv2.PutText(frame, bannerText,
                    new OpenCvSharp.Point(rect.X + 6, labelY - (int)(8 * fontScale)),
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

            // Görüntü boyutuna göre dinamik minimum yüz boyutu (kıyafet/arka plan gürültüsünü engeller)
            int minDim = Math.Max(80, Math.Min(frame.Width, frame.Height) / 6);

            return _faceCascade.DetectMultiScale(
                image: gray,
                scaleFactor: 1.1,
                minNeighbors: 4,
                flags: HaarDetectionTypes.ScaleImage,
                minSize: new OpenCvSharp.Size(minDim, minDim));
        }

        public Dictionary<string, int> GetPersonStatistics()
        {
            return _samples
                .GroupBy(s => s.PersonName)
                .ToDictionary(g => g.Key, g => g.Count());
        }

        public bool RemovePerson(string personName)
        {
            if (!_nameToLabel.ContainsKey(personName)) return false;

            string personFolder = Path.Combine(_datasetDir, personName);
            if (Directory.Exists(personFolder))
            {
                try { Directory.Delete(personFolder, true); } catch { }
            }

            LoadDatasetAndTrain();
            return true;
        }

        public void ClearDataset()
        {
            _samples.Clear();
            _labelToName.Clear();
            _nameToLabel.Clear();
            _recognizer?.Dispose();
            _recognizer = null;
            IsModelTrained = false;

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