using ISO_Viewer.Database.Entities;

namespace ISO_Viewer.Repository.Contracts
{
    public interface ILineGroupRepository
    {
        Task<List<LineGroup>> GetAllAsync();
        Task<LineGroup?> GetByIdAsync(int id);
        Task<LineGroup?> GetByNameAsync(string groupName);
        Task AddAsync(LineGroup lineGroup);
        Task<int> CountAsync();
    }
}