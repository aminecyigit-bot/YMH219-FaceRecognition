using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using YMH219_FaceRecognition.Models;
using YMH219_FaceRecognition.Services;

namespace YMH219_FaceRecognition
{
    public partial class Form1 : Form
    {
        private readonly FaceRecognitionService _faceService = new();
        private readonly ToolTip _toolTip = new();

        private VideoCapture? _capture;
        private System.Windows.Forms.Timer _cameraTimer = null!;
        private Mat? _currentRawFrame;
        private bool _isCameraRunning = false;

        // Sol Panel Kontrolleri
        private PictureBox picViewport = null!;
        private Button btnCamStart = null!;
        private Button btnCamStop = null!;
        private Button btnLoadImage = null!;
        private CheckBox chkAutoSaveFaces = null!;
        private Button btnOpenDetectedFolder = null!;

        // Sağ Panel Kontrolleri
        private TextBox txtPersonName = null!;
        private Button btnCaptureSample = null!;
        private Button btnUploadSample = null!;
        private Button btnClearDataset = null!;
        private ListBox lstDatasetStats = null!;
        private ListBox lstDetections = null!;
        private Label lblModelStatus = null!;
        private Label lblStatus = null!;

        // Renk Paleti
        private readonly Color _clrBg = Color.FromArgb(238, 242, 247);
        private readonly Color _clrCard = Color.White;
        private readonly Color _clrPrimary = Color.FromArgb(37, 99, 235);
        private readonly Color _clrSuccess = Color.FromArgb(16, 148, 92);
        private readonly Color _clrDanger = Color.FromArgb(220, 38, 38);
        private readonly Color _clrPurple = Color.FromArgb(109, 40, 217);
        private readonly Color _clrTextDark = Color.FromArgb(30, 41, 59);
        private readonly Color _clrTextMuted = Color.FromArgb(100, 116, 139);

        public Form1()
        {
            InitializeComponent();
            SetupCustomUI();
            BindEvents();
            InitializeEngine();
        }

        private void SetupCustomUI()
        {
            this.Text = "YMH219 — OpenCV Yüz Algılama ve Tanıma Stüdyosu";
            this.Size = new System.Drawing.Size(1160, 760);
            this.MinimumSize = new System.Drawing.Size(1000, 660);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = _clrBg;
            this.Font = new Font("Segoe UI", 9.5F);

            _toolTip.AutoPopDelay = 5000;
            _toolTip.InitialDelay = 300;

            _cameraTimer = new System.Windows.Forms.Timer
            {
                Interval = 33 // ~30 FPS
            };

            // Alt Durum Çubuğu
            Panel pnlStatus = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                BackColor = Color.FromArgb(226, 232, 240),
                Padding = new Padding(16, 8, 16, 8)
            };

            lblStatus = new Label
            {
                Text = "● Hazır",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = _clrPrimary
            };
            pnlStatus.Controls.Add(lblStatus);

            // Ana 2 Sütunlu Yerleşim (%62 Sol Görüntü Alanı, %38 Sağ Eğitim ve Sonuç Paneli)
            TableLayoutPanel mainGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(12)
            };
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            mainGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            // ==================== SOL PANEL (KAMERA / GÖRÜNTÜ EKRANI) ====================
            Panel pnlLeft = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _clrCard,
                Margin = new Padding(0, 0, 6, 0),
                Padding = new Padding(14)
            };

            Label lblLeftTitle = new Label
            {
                Text = "📷 Kamera ve Görüntü Analiz Ekranı",
                Dock = DockStyle.Top,
                Height = 34,
                Font = new Font("Segoe UI", 12.5F, FontStyle.Bold),
                ForeColor = _clrTextDark
            };

            // Alt Kontrol Çubuğu
            FlowLayoutPanel flpMediaControls = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 8, 0, 0)
            };

            btnCamStart = CreateActionButton("🎥 Kamerayı Başlat", 148, _clrSuccess, Color.White,
                "Bilgisayar kamerasını açar ve gerçek zamanlı yüz algılama/tanıma başlatır");

            btnCamStop = CreateActionButton("⏹ Durdur", 104, _clrDanger, Color.White,
                "Aktif kamera akışını durdurur");

            btnLoadImage = CreateActionButton("🖼️ Görüntü Seç", 132, _clrPrimary, Color.White,
                "Bilgisayardan bir fotoğraf (.jpg, .png, .bmp) seçip yüz analizi yapar");

            btnOpenDetectedFolder = CreateActionButton("📂 Yüz Klasörü", 126, Color.FromArgb(71, 85, 105), Color.White,
                "Algılanıp kaydedilen yüzlerin bulunduğu 'DetectedFaces' klasörünü açar");

            chkAutoSaveFaces = new CheckBox
            {
                Text = "Algılanan yüzleri kaydet",
                AutoSize = true,
                Margin = new Padding(8, 10, 0, 0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = _clrTextDark
            };
            _toolTip.SetToolTip(chkAutoSaveFaces, "İşaretliyken algılanan yüzleri kırpıp DetectedFaces klasörüne kaydeder");

            flpMediaControls.Controls.AddRange(new Control[]
            {
                btnCamStart, btnCamStop, btnLoadImage, btnOpenDetectedFolder, chkAutoSaveFaces
            });

            // Görüntü Alanı (PictureBox)
            Panel pnlPictureWrapper = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(2)
            };

            picViewport = new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(15, 23, 42),
                SizeMode = PictureBoxSizeMode.Zoom
            };
            pnlPictureWrapper.Controls.Add(picViewport);

            pnlLeft.Controls.Add(pnlPictureWrapper);
            pnlLeft.Controls.Add(flpMediaControls);
            pnlLeft.Controls.Add(lblLeftTitle);

            // ==================== SAĞ PANEL (EĞİTİM VE TANIMA SONUÇLARI) ====================
            Panel pnlRight = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = _clrCard,
                Margin = new Padding(6, 0, 0, 0),
                Padding = new Padding(14)
            };

            // 1) Üst Bölüm: Yerel Örnek Ekleme (Basit Eğitim Ekranı)
            Panel pnlTrainSection = new Panel
            {
                Dock = DockStyle.Top,
                Height = 255
            };

            Label lblTrainTitle = new Label
            {
                Text = "🧠 Yerel Yüz Veri Seti ve Eğitim",
                Dock = DockStyle.Top,
                Height = 32,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = _clrTextDark
            };

            lblModelStatus = new Label
            {
                Text = "Model durumu kontrol ediliyor...",
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = _clrTextDark,
                Padding = new Padding(8, 4, 8, 4),
                Font = new Font("Segoe UI", 8.75F, FontStyle.Bold)
            };

            Panel pnlNameRow = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 6, 0, 4) };
            Label lblPerson = new Label
            {
                Text = "Kişi Etiketi:",
                Dock = DockStyle.Left,
                Width = 82,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = _clrTextDark
            };
            txtPersonName = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 10F),
                PlaceholderText = "Örn: Amine, Gonullu_1..."
            };
            pnlNameRow.Controls.Add(txtPersonName);
            pnlNameRow.Controls.Add(lblPerson);

            FlowLayoutPanel flpTrainButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 4)
            };

            btnCaptureSample = CreateActionButton("📸 Kameradan Ekle", 142, _clrPurple, Color.White,
                "Ekrandaki mevcut kareden yüzü kırpar ve girilen kişi etiketiyle eğitim setine ekler");

            btnUploadSample = CreateActionButton("📁 Dosyadan Ekle", 136, _clrPrimary, Color.White,
                "Seçilen fotoğraftan yüzü algılayıp girilen kişi etiketiyle eğitim setine ekler");

            btnClearDataset = CreateActionButton("🗑 Sıfırla", 82, Color.FromArgb(100, 116, 139), Color.White,
                "Tüm yerel eğitim örneklerini temizler");

            flpTrainButtons.Controls.AddRange(new Control[] { btnCaptureSample, btnUploadSample, btnClearDataset });

            Label lblDatasetHeader = new Label
            {
                Text = "Kayıtlı Kişiler (Silmek için kişiye çift tıklayın):",
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = _clrTextMuted
            };

            lstDatasetStats = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5F),
                BackColor = Color.FromArgb(248, 250, 252)
            };

            pnlTrainSection.Controls.Add(lstDatasetStats);
            pnlTrainSection.Controls.Add(lblDatasetHeader);
            pnlTrainSection.Controls.Add(flpTrainButtons);
            pnlTrainSection.Controls.Add(pnlNameRow);
            pnlTrainSection.Controls.Add(lblModelStatus);
            pnlTrainSection.Controls.Add(lblTrainTitle);

            // 2) Alt Bölüm: Anlık Algılama ve Güven Skoru Sonuçları
            Panel pnlResultsSection = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 10, 0, 0)
            };

            Label lblResultsTitle = new Label
            {
                Text = "🎯 Algılanan Yüzler ve Güven Skoru",
                Dock = DockStyle.Top,
                Height = 30,
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                ForeColor = _clrTextDark
            };

            lstDetections = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 46,
                BackColor = Color.FromArgb(248, 250, 252)
            };
            lstDetections.DrawItem += LstDetections_DrawItem;

            pnlResultsSection.Controls.Add(lstDetections);
            pnlResultsSection.Controls.Add(lblResultsTitle);

            pnlRight.Controls.Add(pnlResultsSection);
            pnlRight.Controls.Add(pnlTrainSection);

            mainGrid.Controls.Add(pnlLeft, 0, 0);
            mainGrid.Controls.Add(pnlRight, 1, 0);

            this.Controls.Add(mainGrid);
            this.Controls.Add(pnlStatus);

            UpdateCameraButtonStates(false);
        }

        private Button CreateActionButton(string text, int width, Color backColor, Color foreColor, string tooltipText)
        {
            var btn = new Button
            {
                Text = text,
                Size = new System.Drawing.Size(width, 36),
                Margin = new Padding(0, 0, 6, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor,
                ForeColor = foreColor,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                FlatAppearance = { BorderSize = 0 }
            };
            _toolTip.SetToolTip(btn, tooltipText);
            return btn;
        }

        private void UpdateCameraButtonStates(bool running)
        {
            _isCameraRunning = running;
            btnCamStart.Enabled = !running;
            btnCamStart.BackColor = running ? Color.FromArgb(185, 228, 202) : _clrSuccess;

            btnCamStop.Enabled = running;
            btnCamStop.BackColor = running ? _clrDanger : Color.FromArgb(244, 194, 199);
        }

        private void LstDetections_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lstDetections.Items.Count) return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush bgBrush = new SolidBrush(Color.FromArgb(248, 250, 252)))
            {
                g.FillRectangle(bgBrush, e.Bounds);
            }

            if (lstDetections.Items[e.Index] is FaceDetectionResult item)
            {
                Rectangle card = new Rectangle(e.Bounds.Left + 4, e.Bounds.Top + 3, e.Bounds.Width - 8, e.Bounds.Height - 6);
                Color badgeBg = item.IsRecognized ? Color.FromArgb(220, 252, 231) : Color.FromArgb(219, 234, 254);
                Color badgeFg = item.IsRecognized ? Color.FromArgb(21, 128, 61) : Color.FromArgb(29, 78, 216);

                using (SolidBrush cardBrush = new SolidBrush(Color.White))
                using (Pen borderPen = new Pen(Color.FromArgb(203, 213, 225)))
                {
                    g.FillRectangle(cardBrush, card);
                    g.DrawRectangle(borderPen, card);
                }

                // Güven Skoru / Durum Rozeti
                string scoreText = item.IsRecognized ? $"%{item.ConfidencePercent:F1} Güven" : "Tanınmadı";
                Font badgeFont = new Font("Segoe UI", 8.5F, FontStyle.Bold);
                SizeF sz = g.MeasureString(scoreText, badgeFont);
                Rectangle badgeRect = new Rectangle(card.Right - (int)sz.Width - 20, card.Top + 8, (int)sz.Width + 14, 22);

                using (SolidBrush bBrush = new SolidBrush(badgeBg))
                using (SolidBrush fBrush = new SolidBrush(badgeFg))
                {
                    g.FillRectangle(bBrush, badgeRect);
                    g.DrawString(scoreText, badgeFont, fBrush, badgeRect.X + 7, badgeRect.Y + 3);
                }

                // Kişi Adı ve Koordinat
                string mainText = $"{item.Label}  •  Konum: ({item.BoundingBox.X}, {item.BoundingBox.Y})";
                Rectangle textRect = new Rectangle(card.Left + 10, card.Top + 9, badgeRect.Left - card.Left - 14, 22);
                TextRenderer.DrawText(g, mainText, new Font("Segoe UI", 9.5F, FontStyle.Bold), textRect, _clrTextDark,
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private void InitializeEngine()
        {
            var cascadeResult = _faceService.InitializeCascade();
            if (!cascadeResult.Success)
            {
                lblModelStatus.Text = "⚠️ Haar Cascade XML eksik!";
                lblModelStatus.BackColor = Color.FromArgb(254, 226, 226);
                lblModelStatus.ForeColor = Color.FromArgb(185, 28, 28);
                UpdateStatus(cascadeResult.Message, false);
                MessageBox.Show(cascadeResult.Message, "Model Dosyası Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var trainResult = _faceService.LoadDatasetAndTrain();
            RefreshDatasetStats();
            lblModelStatus.Text = trainResult.Message;
            UpdateStatus(cascadeResult.Message, true);
        }

        private void BindEvents()
        {
            // Kamera Başlat
            btnCamStart.Click += (s, e) =>
            {
                try
                {
                    if (!_faceService.IsCascadeLoaded)
                    {
                        MessageBox.Show("Yüz algılama modeli yüklenemediği için kamera başlatılamıyor.", "Model Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    _capture = new VideoCapture(0, VideoCaptureAPIs.DSHOW);
                    if (!_capture.IsOpened())
                    {
                        _capture.Dispose();
                        _capture = new VideoCapture(0);
                    }

                    if (!_capture.IsOpened())
                    {
                        _capture.Dispose();
                        _capture = null;
                        string err = "Kamera cihazı bulunamadı veya başka bir uygulama tarafından kullanılıyor.";
                        UpdateStatus(err, false);
                        MessageBox.Show(err, "Kamera Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    _cameraTimer.Start();
                    UpdateCameraButtonStates(true);
                    UpdateStatus("Kamera aktif — Gerçek zamanlı yüz algılama ve tanıma çalışıyor.", true);
                }
                catch (Exception ex)
                {
                    UpdateStatus($"Kamera başlatma hatası: {ex.Message}", false);
                    MessageBox.Show($"Kamera açılırken hata oluştu:\n{ex.Message}", "Kamera Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            // Kamera Durdur
            btnCamStop.Click += (s, e) => StopCamera();

            // Kamera Kare Okuma Döngüsü
            _cameraTimer.Tick += (s, e) =>
            {
                if (_capture == null || !_capture.IsOpened()) return;

                using Mat frame = new();
                if (!_capture.Read(frame) || frame.Empty()) return;

                Cv2.Flip(frame, frame, FlipMode.Y); // Ayna görünümü
                ProcessAndDisplayFrame(frame, chkAutoSaveFaces.Checked);
            };

            // Dosyadan Görüntü Seç
            btnLoadImage.Click += (s, e) =>
            {
                if (_isCameraRunning) StopCamera();

                using OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = "Analiz Edilecek Görüntüyü Seçin",
                    Filter = "Görüntü Dosyaları (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
                };

                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        using Mat img = Cv2.ImRead(ofd.FileName, ImreadModes.Color);
                        if (img.Empty())
                        {
                            MessageBox.Show("Seçilen görüntü dosyası okunamadı.", "Dosya Hatası", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }

                        ProcessAndDisplayFrame(img, chkAutoSaveFaces.Checked);
                        UpdateStatus($"'{Path.GetFileName(ofd.FileName)}' analiz edildi.", true);
                    }
                    catch (Exception ex)
                    {
                        UpdateStatus($"Görüntü işleme hatası: {ex.Message}", false);
                        MessageBox.Show($"Görüntü işlenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            };

            // Mevcut Kareden Eğitim Örneği Ekle
            btnCaptureSample.Click += (s, e) =>
            {
                if (_currentRawFrame == null || _currentRawFrame.Empty())
                {
                    MessageBox.Show("Önce kamerayı başlatın veya bir görüntü seçin.", "Görüntü Yok", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var result = _faceService.AddTrainingSample(_currentRawFrame, txtPersonName.Text);
                HandleTrainingFeedback(result);
            };

            // Dosyadan Doğrudan Eğitim Örneği Ekle
            btnUploadSample.Click += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(txtPersonName.Text))
                {
                    MessageBox.Show("Lütfen önce sağ üstteki kutuya kişi adı/etiketi yazın.", "Etiket Eksik", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    txtPersonName.Focus();
                    return;
                }

                using OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = $"'{txtPersonName.Text.Trim()}' İçin Eğitim Fotoğrafı Seçin",
                    Filter = "Görüntü Dosyaları (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
                };

                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    using Mat img = Cv2.ImRead(ofd.FileName, ImreadModes.Color);
                    if (img.Empty())
                    {
                        MessageBox.Show("Görüntü dosyası okunamadı.", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    var result = _faceService.AddTrainingSample(img, txtPersonName.Text);
                    HandleTrainingFeedback(result);

                    if (result.Success && !_isCameraRunning)
                    {
                        ProcessAndDisplayFrame(img, false);
                    }
                }
            };

            // Kayıtlı Kişi Listesinden Seçili Kişiyi Silme (Çift Tıklama)
            lstDatasetStats.DoubleClick += (s, e) =>
            {
                if (lstDatasetStats.SelectedItem is string itemText && itemText.StartsWith("👤 "))
                {
                    string personName = itemText.Substring(3).Split("  —")[0].Trim();
                    var confirm = MessageBox.Show($"'{personName}' etiketine ait tüm eğitim örneklerini silmek istiyor musunuz?",
                        "Kişi Silme", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                    if (confirm == DialogResult.Yes && _faceService.RemovePerson(personName))
                    {
                        RefreshDatasetStats();
                        lblModelStatus.Text = _faceService.DistinctPersonCount >= 2
                            ? $"✅ Aktif Model: {_faceService.DistinctPersonCount} kişi, {_faceService.TotalSampleCount} örnek"
                            : "⚠️ Tanıma için en az 2 farklı kişi etiketi ekleyin.";

                        if (_currentRawFrame != null && !_currentRawFrame.Empty())
                            ProcessAndDisplayFrame(_currentRawFrame, false);

                        UpdateStatus($"'{personName}' veri setinden silindi.", true);
                    }
                }
            };

            // Eğitim Veri Setini Sıfırla
            btnClearDataset.Click += (s, e) =>
            {
                var confirm = MessageBox.Show("Tüm yerel yüz eğitim örneklerini silmek istediğinize emin misiniz?",
                    "Veri Seti Sıfırlama", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                if (confirm == DialogResult.Yes)
                {
                    _faceService.ClearDataset();
                    RefreshDatasetStats();
                    lblModelStatus.Text = "Veri seti temizlendi. En az 2 gönüllü kişi örneği ekleyin.";
                    lblModelStatus.BackColor = Color.FromArgb(241, 245, 249);

                    // Mevcut ekrandaki fotoğrafı yeni temiz durumla tekrar çiz
                    if (_currentRawFrame != null && !_currentRawFrame.Empty())
                    {
                        ProcessAndDisplayFrame(_currentRawFrame, false);
                    }
                    else
                    {
                        lstDetections.Items.Clear();
                    }

                    UpdateStatus("Eğitim veri seti sıfırlandı.", true);
                }
            };

            // Algılanan Yüzler Klasörünü Aç
            btnOpenDetectedFolder.Click += (s, e) =>
            {
                try
                {
                    Directory.CreateDirectory(_faceService.DetectedFacesDirectory);
                    System.Diagnostics.Process.Start("explorer.exe", _faceService.DetectedFacesDirectory);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Klasör açılamadı: {ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            this.FormClosing += (s, e) =>
            {
                StopCamera();
                _currentRawFrame?.Dispose();
                _faceService.Dispose();
            };
        }

        private void ProcessAndDisplayFrame(Mat sourceFrame, bool saveCropped)
        {
            _currentRawFrame?.Dispose();
            _currentRawFrame = sourceFrame.Clone();

            using Mat displayMat = sourceFrame.Clone();
            var detections = _faceService.DetectAndRecognize(displayMat, saveCropped);

            Bitmap bmp = BitmapConverter.ToBitmap(displayMat);
            var oldImage = picViewport.Image;
            picViewport.Image = bmp;
            oldImage?.Dispose();

            lstDetections.Items.Clear();
            foreach (var d in detections)
            {
                lstDetections.Items.Add(d);
            }

            if (!_isCameraRunning)
            {
                UpdateStatus(detections.Count > 0
                    ? $"Görüntü üzerinde {detections.Count} yüz algılandı."
                    : "Görüntüde yüz algılanamadı.", true);
            }
        }

        private void HandleTrainingFeedback((bool Success, string Message) result)
        {
            if (result.Success)
            {
                RefreshDatasetStats();
                lblModelStatus.Text = _faceService.DistinctPersonCount >= 2
                    ? $"✅ Aktif Model: {_faceService.DistinctPersonCount} kişi, {_faceService.TotalSampleCount} örnek"
                    : $"⚠️ {_faceService.DistinctPersonCount} kişi eklendi (En az 2 kişi gerekli)";

                lblModelStatus.BackColor = _faceService.DistinctPersonCount >= 2
                    ? Color.FromArgb(220, 252, 231)
                    : Color.FromArgb(254, 249, 195);

                UpdateStatus(result.Message, true);
            }
            else
            {
                UpdateStatus(result.Message, false);
                MessageBox.Show(result.Message, "Eğitim Uyarısı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RefreshDatasetStats()
        {
            lstDatasetStats.Items.Clear();
            var stats = _faceService.GetPersonStatistics();
            if (stats.Count == 0)
            {
                lstDatasetStats.Items.Add("Henüz kayıtlı kişi örneği yok.");
                return;
            }

            foreach (var kvp in stats)
            {
                lstDatasetStats.Items.Add($"👤 {kvp.Key}  —  {kvp.Value} örnek görüntü");
            }
        }

        private void StopCamera()
        {
            _cameraTimer.Stop();
            if (_capture != null)
            {
                _capture.Release();
                _capture.Dispose();
                _capture = null;
            }
            UpdateCameraButtonStates(false);
            UpdateStatus("Kamera durduruldu.", true);
        }

        private void UpdateStatus(string text, bool isSuccess)
        {
            lblStatus.Text = $"● {text}";
            lblStatus.ForeColor = isSuccess ? _clrPrimary : _clrDanger;
        }
    }
}