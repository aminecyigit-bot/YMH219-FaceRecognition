using System;

namespace YMH219_FaceRecognition.Models
{
    public class FaceTrainingSample
    {
        public int LabelId { get; set; }
        public string PersonName { get; set; } = string.Empty;
        public string ImagePath { get; set; } = string.Empty;
        public DateTime AddedAt { get; set; } = DateTime.Now;
    }
}