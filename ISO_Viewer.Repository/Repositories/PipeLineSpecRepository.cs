using ISO_Viewer.Database.Context;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Repository.Contracts;
using Microsoft.EntityFrameworkCore;

namespace ISO_Viewer.Repository.Repositories
{
    public class PipeLineSpecRepository : IPipeLineSpecRepository
    {
        private readonly AppDbContext _context;

        public PipeLineSpecRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<PipeLineSpec>> GetAllAsync()
        {
            return await _context.PipeLineSpecs
                .AsNoTracking()
                .OrderBy(s => s.Id)
                .ToListAsync();
        }

        public async Task AddRangeAsync(IEnumerable<PipeLineSpec> specs)
        {
            await _context.PipeLineSpecs.AddRangeAsync(specs);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAllAsync()
        {
            await _context.PipeLineSpecs.ExecuteDeleteAsync();
        }

        public async Task<int> CountAsync()
        {
            return await _context.PipeLineSpecs.CountAsync();
        }
    }
}