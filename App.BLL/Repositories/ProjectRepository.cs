using App.BLL.Interfaces;
using App.DAL.Data;
using App.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace App.BLL.Repositories;

public class ProjectRepository : Repository<Project>, IProjectRepository
{
    public ProjectRepository(AppDbContext context) : base(context)
    {
    }

    public async Task<List<Project>> GetProjectsByFreelancerIdAsync(string freelancerId, string? search = null)
    {
        var query = _dbSet
            .AsNoTracking()
            .AsSplitQuery()
            .Include(p => p.Client)
            .Include(p => p.Milestones)
                .ThenInclude(m => m.Tasks)
            .Include(p => p.Invoices)
            .Where(p => p.Client.UserID == freelancerId && !p.Client.IsDeleted);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(p => p.Name.Contains(search));

        return await query.ToListAsync();
    }

    public async Task<Project?> GetProjectDetailsAsync(int projectId, string freelancerId)
    {
        return await _dbSet
            .AsSplitQuery()
            .Include(p => p.Client)
            .Include(p => p.Milestones.OrderBy(m => m.SortOrder))
                .ThenInclude(m => m.Tasks.OrderBy(t => t.SortOrder))
            .Include(p => p.Invoices)
            .FirstOrDefaultAsync(p => p.ID == projectId && p.Client.UserID == freelancerId && !p.Client.IsDeleted);
    }

    public async Task<List<Project>> GetProjectsByClientIdAsync(int clientId)
    {
        return await _dbSet
            .AsNoTracking()
            .AsSplitQuery()
            .Include(p => p.Client)
            .Include(p => p.Milestones.OrderBy(m => m.SortOrder))
                .ThenInclude(m => m.Tasks.OrderBy(t => t.SortOrder))
            .Include(p => p.Invoices)
            .Where(p => p.ClientID == clientId && !p.Client.IsDeleted)
            .ToListAsync();
    }

    public async Task<Project?> GetProjectForClientAsync(int projectId, int clientId)
    {
        return await _dbSet
            .AsNoTracking()
            .AsSplitQuery()
            .Include(p => p.Client)
            .Include(p => p.Milestones.OrderBy(m => m.SortOrder))
                .ThenInclude(m => m.Tasks.OrderBy(t => t.SortOrder))
            .Include(p => p.Invoices)
            .FirstOrDefaultAsync(p => p.ID == projectId && p.ClientID == clientId && !p.Client.IsDeleted);
    }
}
