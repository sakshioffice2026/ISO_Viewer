using ISO_Viewer.Database.Entities;

namespace ISO_Viewer.Repository.Contracts
{
    public interface IGroupOverrideRepository
    {
        Task<List<GroupOverride>> GetAllAsync();
        Task<List<GroupOverride>> GetByGroupNameAsync(string groupName);
        Task AddAsync(GroupOverride groupOverride);
        Task DeleteAsync(int id);
    }
}