namespace ISO_Viewer.Business.Contracts
{
    public interface IModelReader
    {
        List<string> GetGroupNames(string physicalPath);
    }
}