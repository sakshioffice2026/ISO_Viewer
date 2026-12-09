using ISO_Viewer.Database.Context;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Repository.Contracts;
using Microsoft.EntityFrameworkCore;

namespace ISO_Viewer.Repository.Repositories
{
    public class LineGroupRepository : ILineGroupRepository
    {
        private readonly AppDbContext _context;

        public LineGroupRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<LineGroup>> GetAllAsync()
        {
            return await _context.LineGroups
                .AsNoTracking()
                .Include(g => g.LineGroupDrawings)
                .Where(g => g.IsActive)
                .OrderBy(g => g.GroupName)
                .ToListAsync();
        }

        public async Task<LineGroup?> GetByIdAsync(int id)
        {
            return await _context.LineGroups
                .AsNoTracking()
                .Include(g => g.LineGroupDrawings)
                    .ThenInclude(d => d.PipeLineSpec)
                .FirstOrDefaultAsync(g => g.Id == id);
        }

        public async Task<LineGroup?> GetByNameAsync(string groupName)
        {
            return await _context.LineGroups
                .AsNoTracking()
                .Include(g => g.LineGroupDrawings)
                    .ThenInclude(d => d.PipeLineSpec)
                .FirstOrDefaultAsync(g => g.GroupName == groupName);
        }

        public async Task AddAsync(LineGroup lineGroup)
        {
            await _context.LineGroups.AddAsync(lineGroup);
            await _context.SaveChangesAsync();
        }

        public async Task<int> CountAsync()
        {
            return await _context.LineGroups.CountAsync(g => g.IsActive);
        }
    }
}