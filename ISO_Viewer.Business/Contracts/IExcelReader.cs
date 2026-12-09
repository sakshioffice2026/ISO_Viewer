namespace ISO_Viewer.Business.Contracts
{
    public interface IExcelReader
    {
        Task<int> ImportAsync(string physicalPath);
    }
}