

namespace ISO_Viewer.Database.Entities
{
    public class LineGroupDrawing
    {
        public int Id { get; set; }
        public int LineGroupId { get; set; }
        public string DwgNumber { get; set; } = string.Empty;
        public int? PipeLineSpecId { get; set; }
        public string MatchType { get; set; } = "line";
        public DateTime CreatedAt { get; set; }

        public LineGroup LineGroup { get; set; } = null!;
        public PipeLineSpec? PipeLineSpec { get; set; }
    }
}