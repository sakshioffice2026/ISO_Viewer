namespace ISO_Viewer.Model.DTOs
{
    public class DrawingDto
    {
        public string DwgNumber { get; set; } = string.Empty;
        public string? Title { get; set; }
        public string? DxfPath { get; set; }
        public string? Media { get; set; }
        public string? Unit { get; set; }
        public string? Flange { get; set; }
        public string? EndFlange { get; set; }
        public string? EndLine { get; set; }
        public string? Nd { get; set; }
        public string MatchType { get; set; } = string.Empty;

        public bool HasDxf => !string.IsNullOrEmpty(DxfPath);
    }
}