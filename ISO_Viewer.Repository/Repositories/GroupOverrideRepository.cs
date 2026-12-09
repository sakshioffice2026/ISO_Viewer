using ISO_Viewer.Database.Context;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Repository.Contracts;
using Microsoft.EntityFrameworkCore;

namespace ISO_Viewer.Repository.Repositories
{
    public class GroupOverrideRepository : IGroupOverrideRepository
    {
        private readonly AppDbContext _context;

        public GroupOverrideRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<GroupOverride>> GetAllAsync()
        {
            return await _context.GroupOverrides
                .AsNoTracking()
                .OrderBy(o => o.GroupName)
                .ToListAsync();
        }

        public async Task<List<GroupOverride>> GetByGroupNameAsync(string groupName)
        {
            return await _context.GroupOverrides
                .AsNoTracking()
                .Where(o => o.GroupName == groupName)
                .ToListAsync();
        }

        public async Task AddAsync(GroupOverride groupOverride)
        {
            await _context.GroupOverrides.AddAsync(groupOverride);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            await _context.GroupOverrides.Where(o => o.Id == id).ExecuteDeleteAsync();
        }
    }
}