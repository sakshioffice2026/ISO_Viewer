namespace ISO_Viewer.Database.Entities
{
    public class GroupOverride
    {
        public int Id { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public string DwgNumber { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}