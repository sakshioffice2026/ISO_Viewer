namespace ISO_Viewer.Database.Entities
{
    public class Drawing
    {
        public int Id { get; set; }
        public string DwgNumber { get; set; } = string.Empty;
        public string? Title { get; set; }
        public string? DxfPath { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
    }
}