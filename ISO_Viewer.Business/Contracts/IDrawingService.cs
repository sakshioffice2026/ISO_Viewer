using ISO_Viewer.Model.DTOs;

namespace ISO_Viewer.Business.Contracts
{
    public interface IDrawingService
    {
        Task<List<DrawingDto>> GetAllAsync();
        Task<DrawingDto?> GetByDwgNumberAsync(string dwgNumber);
        Task<DrawingDto?> RegisterDxfAsync(string relativePath, string physicalPath);
    }
}