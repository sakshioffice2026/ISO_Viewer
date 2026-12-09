namespace ISO_Viewer.Model.ViewModel
{
    public class ViewerViewModel
    {
        public System.Collections.Generic.List<string> ModelUrls { get; set; } = new();
        public int TotalGroups { get; set; }
        public int TotalDrawings { get; set; }
    }
}