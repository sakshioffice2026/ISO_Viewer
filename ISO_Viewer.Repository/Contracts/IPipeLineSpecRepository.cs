using ISO_Viewer.Database.Entities;

namespace ISO_Viewer.Repository.Contracts
{
    public interface IPipeLineSpecRepository
    {
        Task<List<PipeLineSpec>> GetAllAsync();
        Task AddRangeAsync(IEnumerable<PipeLineSpec> specs);
        Task DeleteAllAsync();
        Task<int> CountAsync();
    }
}