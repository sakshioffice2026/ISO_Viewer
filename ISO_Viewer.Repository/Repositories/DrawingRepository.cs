using ISO_Viewer.Database.Context;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Repository.Contracts;
using Microsoft.EntityFrameworkCore;

namespace ISO_Viewer.Repository.Repositories
{
    public class DrawingRepository : IDrawingRepository
    {
        private readonly AppDbContext _context;

        public DrawingRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<Drawing>> GetAllAsync()
        {
            return await _context.Drawings
                .AsNoTracking()
                .Where(d => d.IsActive)
                .OrderBy(d => d.DwgNumber)
                .ToListAsync();
        }

        public async Task<Drawing?> GetByDwgNumberAsync(string dwgNumber)
        {
            return await _context.Drawings
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.DwgNumber == dwgNumber);
        }

        public async Task<List<Drawing>> GetByDwgNumbersAsync(IEnumerable<string> dwgNumbers)
        {
            var list = dwgNumbers.ToList();
            return await _context.Drawings
                .AsNoTracking()
                .Where(d => list.Contains(d.DwgNumber))
                .ToListAsync();
        }

        public async Task AddAsync(Drawing drawing)
        {
            await _context.Drawings.AddAsync(drawing);
            await _context.SaveChangesAsync();
            _context.Entry(drawing).State = EntityState.Detached;
        }

        public async Task UpdateAsync(Drawing drawing)
        {
            var tracked = _context.ChangeTracker.Entries<Drawing>()
                .FirstOrDefault(e => e.Entity.Id == drawing.Id && !ReferenceEquals(e.Entity, drawing));

            if (tracked != null)
                tracked.State = EntityState.Detached;

            _context.Drawings.Update(drawing);
            await _context.SaveChangesAsync();
            _context.Entry(drawing).State = EntityState.Detached;
        }

        public async Task<int> CountAsync()
        {
            return await _context.Drawings.CountAsync(d => d.IsActive);
        }
    }
}