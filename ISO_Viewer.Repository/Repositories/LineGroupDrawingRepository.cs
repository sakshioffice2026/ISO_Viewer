using ISO_Viewer.Database.Context;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Repository.Contracts;
using Microsoft.EntityFrameworkCore;

namespace ISO_Viewer.Repository.Repositories
{
    public class LineGroupDrawingRepository : ILineGroupDrawingRepository
    {
        private readonly AppDbContext _context;

        public LineGroupDrawingRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<LineGroupDrawing>> GetByLineGroupIdAsync(int lineGroupId)
        {
            return await _context.LineGroupDrawings
                .AsNoTracking()
                .Include(l => l.PipeLineSpec)
                .Where(l => l.LineGroupId == lineGroupId)
                .ToListAsync();
        }

        public async Task AddRangeAsync(IEnumerable<LineGroupDrawing> links)
        {
            await _context.LineGroupDrawings.AddRangeAsync(links);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAllAsync()
        {
            await _context.LineGroupDrawings.ExecuteDeleteAsync();
        }

        public async Task<int> CountAsync()
        {
            return await _context.LineGroupDrawings.CountAsync();
        }
    }
}