using ISO_Viewer.Database.Entities;

namespace ISO_Viewer.Repository.Contracts
{
    public interface ILineGroupDrawingRepository
    {
        Task<List<LineGroupDrawing>> GetByLineGroupIdAsync(int lineGroupId);
        Task AddRangeAsync(IEnumerable<LineGroupDrawing> links);
        Task DeleteAllAsync();
        Task<int> CountAsync();
    }
}