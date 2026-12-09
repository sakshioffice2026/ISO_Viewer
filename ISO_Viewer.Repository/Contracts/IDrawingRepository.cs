using ISO_Viewer.Database.Entities;

namespace ISO_Viewer.Repository.Contracts
{
    public interface IDrawingRepository
    {
        Task<List<Drawing>> GetAllAsync();
        Task<Drawing?> GetByDwgNumberAsync(string dwgNumber);
        Task<List<Drawing>> GetByDwgNumbersAsync(IEnumerable<string> dwgNumbers);
        Task AddAsync(Drawing drawing);
        Task UpdateAsync(Drawing drawing);
        Task<int> CountAsync();
    }
}