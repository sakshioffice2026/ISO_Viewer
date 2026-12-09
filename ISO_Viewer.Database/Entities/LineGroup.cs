namespace ISO_Viewer.Database.Entities
{
    public class LineGroup
    {
        public int Id { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }

        public ICollection<LineGroupDrawing> LineGroupDrawings { get; set; } = new List<LineGroupDrawing>();
    }
}