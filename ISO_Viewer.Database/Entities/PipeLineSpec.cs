namespace ISO_Viewer.Database.Entities
{
    public class PipeLineSpec
    {
        public int Id { get; set; }
        public string? Media { get; set; }
        public string? Unit { get; set; }
        public string? Flange { get; set; }
        public string? EndFlange { get; set; }
        public string? EndLine { get; set; }
        public string? Nd { get; set; }
        public string DwgNumber { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}