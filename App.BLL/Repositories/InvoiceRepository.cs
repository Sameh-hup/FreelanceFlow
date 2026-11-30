using App.BLL.Interfaces;
using App.DAL.Data;
using App.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace App.BLL.Repositories;

public class InvoiceRepository : Repository<Invoice>, IInvoiceRepository
{
    public InvoiceRepository(AppDbContext context) : base(context)
    {
    }

    public async Task<List<Invoice>> GetInvoicesByFreelancerIdAsync(string freelancerId, string? search = null)
    {
        var query = _context.Invoices
            .AsNoTracking()
            .Include(i => i.Project)
                .ThenInclude(p => p.Client)
            .Include(i => i.Payments)
            .Where(i => i.Project.Client.UserID == freelancerId && !i.Project.Client.IsDeleted);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(i => i.Project.Name.Contains(search) || i.Project.Client.CompanyName.Contains(search));

        return await query.ToListAsync();
    }

    public async Task<Invoice?> GetInvoiceWithPaymentsAsync(int invoiceId)
    {
        return await _context.Invoices
            .Include(i => i.Project)
                .ThenInclude(p => p.Client)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.ID == invoiceId);
    }

    public async Task<List<Invoice>> GetInvoicesByClientIdAsync(int clientId)
    {
        return await _context.Invoices
            .AsNoTracking()
            .Include(i => i.Project)
            .Include(i => i.Payments)
            .Where(i => i.Project.ClientID == clientId && !i.Project.Client.IsDeleted)
            .ToListAsync();
    }

    public async Task<Invoice?> GetInvoiceForClientAsync(int invoiceId, int clientId)
    {
        return await _context.Invoices
            .AsNoTracking()
            .Include(i => i.Project)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.ID == invoiceId && i.Project.ClientID == clientId && !i.Project.Client.IsDeleted);
    }
}
