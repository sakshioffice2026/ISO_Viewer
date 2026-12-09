

using ISO_Viewer.Model.DTOs;

namespace ISO_Viewer.Business.Contracts
{
    public interface ILookupService
    {
        Task<List<LineGroupDto>> GetAllGroupsAsync();
        Task<LineGroupDto?> GetGroupByNameAsync(string groupName);
        Task<int> SyncGroupsAsync(IEnumerable<string> groupNames);
        Task<int> RunMatchingAsync();
    }
}