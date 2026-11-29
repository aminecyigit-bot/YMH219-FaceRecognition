using OpenCvSharp;

namespace YMH219_FaceRecognition.Models
{
    public class FaceDetectionResult
    {
        public Rect BoundingBox { get; set; }
        public string Label { get; set; } = "Bilinmeyen";
        public double RawDistance { get; set; }
        public double ConfidencePercent { get; set; }
        public bool IsRecognized { get; set; }

        public string DisplaySummary => IsRecognized
            ? $"{Label} (%{ConfidencePercent:F1})"
            : $"Bilinmeyen Yüz (Mesafe: {RawDistance:F1})";
    }
}