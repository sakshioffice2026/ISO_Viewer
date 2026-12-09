namespace ISO_Viewer.Model.DTOs
{
    public class LineGroupDto
    {
        public int Id { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public int DrawingCount { get; set; }
        public List<DrawingDto> Drawings { get; set; } = new List<DrawingDto>();
    }
}